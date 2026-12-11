# Research: Listen links on release cards

## R1. Where the links come from

- **Decision**: add `url-rels` to the existing artist release browse:
  `release?artist=…&status=official&inc=release-groups+artist-credits+url-rels`.
- **Rationale**: checked against the live API. It returns each release's `relations[]` with
  `target-type: "url"`, `type`, and `url.resource`. The request count is unchanged (SC-004); the
  response is about 60% larger (51 KB to 83 KB for 34 releases). The plugin reads track lists only for
  Releases that match a library album, so the per-Release edition request cannot carry the links for
  the Missing Releases the cards show.
- **Alternatives**: a request per release group (about 39,000 Missing groups at 1 per second, many
  days, over the daily budget); release-group lookup (`release-group/{id}?inc=url-rels` holds
  group-level relations, almost never streaming).

## R2. Which relations count

- **Decision**: a relation counts when `target-type` is `url` and `type` is exactly
  `free streaming`, and `url.resource` is an absolute `http` or `https` address. Per release group,
  the addresses of all its releases on the page are unioned. Paid `streaming` is ignored.
- **Rationale**: spec FR-001, FR-003. Sample of 80 Releases: 55 had a free-streaming link; paid
  streaming and purchase links were also present and stay out.
- **Alternatives**: match by host name list (misses unknown services).

## R3. Storing and merging across pages

- **Decision**: `source_entry.listen_links TEXT NOT NULL DEFAULT '[]'`, a JSON array of address
  strings, on every entry (R5 fills it for Deezer). `UpsertFromSourceAsync` unions the stored array with the
  new one when the entry's `last_seen_run_id` equals the current run, and replaces it otherwise.
- **Rationale**: a release group's releases can span two pages of the browse, and the upsert runs once
  per page. Replace-on-first-sight-in-a-run makes a removed link disappear on the next Refresh (FR-006);
  union-within-a-run keeps links from the other page.
- **Known ceiling**: a Refresh that stops on the daily budget and resumes the next day replaces on the
  first page after the resume, so a group split across that boundary shows only the second page's
  links until the next full pass. Rare and self-healing.
- **Alternatives**: a `listen_link` table (a join for a list of strings); fixing at read time from all
  entries (no place to keep them).

## R4. Service naming and order

- **Decision**: `ListenLinks.Build(mbUrls, deezerEntryUrl)` returns `ListenLink(Service, Url)` items.
  The service comes from the host with a leading `www.` removed: `*.bandcamp.com` Bandcamp,
  `deezer.com` Deezer, `*.spotify.com` Spotify, `soundcloud.com` SoundCloud, `*.youtube.com` and
  `youtu.be` YouTube; any other host is its own service, named by the host. Order: Bandcamp, Deezer,
  Spotify, SoundCloud, YouTube, then other hosts ordinally. One link per service: the Deezer entry's
  address wins for Deezer, otherwise the ordinally smallest address.
- **Rationale**: spec FR-002 and the 2026-12-11 clarifications. A fixed table is the whole rule.
- **Alternatives**: a configuration list (a value that never changes, Principle VI).

## R5. Deezer entries migrate into the same structure

- **Decision**: migration 006 runs
  `UPDATE source_entry SET listen_links = json_array(url) WHERE source = 'deezer' AND (url LIKE 'https://%' OR url LIKE 'http://%')`
  after adding the column. `DeezerSource` sets `ListenUrls` to its `link` when that is an `http` or
  `https` address, so later Refreshes write the same value. The read side then treats every entry the
  same way: it passes the `musicbrainz` entries' addresses and the `deezer` entries' addresses to
  `Build`, and the Deezer entry's address wins for the Deezer service.
- **Rationale**: a Deezer-only Release has a Listen link as soon as the plugin upgrades, with no
  Refresh. Checked on a copy of the live database: 23,101 Deezer entries all get a link, none has a
  non-http address, and 40,279 MusicBrainz entries stay `[]` until the next Refresh adds theirs.
- **Alternatives**: derive the Deezer link from `url` at read time (no migration of Deezer data, but
  two code paths and a Deezer special case in the controller).

## R6. The page

- **Decision**: render `item.listen` as links, then `item.sources` filtered to `musicbrainz` as one
  small link. Each Listen link carries `aria-label="Listen to <title> on <service>"` and the existing
  `target="_blank" rel="noopener"`.
- **Rationale**: spec FR-004, FR-005. The stylesheet tests of spec 007 (A13–A18) bind any rule that
  reaches a link inside `.nr-links`: colour at least 4.5:1 on the card, the underline kept, no
  `opacity` or `filter`, no background. "Less prominent" is therefore a smaller size and a neutral
  colour that still passes 4.5:1, not a dimmed link. The existing rules keep covering the new links by
  staying under `.nr-links a`; the new small-link rule is added to the same tests.
- **Alternatives**: pills with borders and no underline (breaks A14); opacity for the small link
  (breaks A17).

## R7. Version

- **Decision**: no version change in this plan. The release step bumps the minor version, because a
  migration and a response field are added.
