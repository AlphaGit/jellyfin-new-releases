---
description: "Task list for 013-listen-links"
---

# Tasks: Listen links on release cards

**Input**: Design documents from `/specs/013-listen-links/`

**Prerequisites**: [plan.md](./plan.md), [spec.md](./spec.md), [research.md](./research.md),
[data-model.md](./data-model.md), [contracts/](./contracts/), [quickstart.md](./quickstart.md)

**Tests**: Included. The suite is the gate (constitution III). No live network call. Fixtures are
recorded MusicBrainz responses, scrubbed of keys and personal data.

**Organization**: a short foundational phase (storage, records, the link builder) blocks both
stories. US1 puts the links on the card; US2 restyles the row. The last phase releases the version,
deploys it, and runs a Refresh on the real server.

## Format: `[ID] [P?] [Story] Description`

## Commands

```bash
PATH=/opt/homebrew/opt/dotnet/bin:$PATH dotnet test --configuration Release --filter "FullyQualifiedName~{Class}"
PATH=/opt/homebrew/opt/dotnet/bin:$PATH dotnet build --configuration Release && dotnet test
node --test tests/web/
```

## Phase 1: Foundational (blocks both stories)

**Purpose**: the column, the records and the pure link builder.

- [X] T001 Create `src/Jellyfin.Plugin.NewReleases/Storage/Migrations/006_listen_links.sql` with
  `ALTER TABLE source_entry ADD COLUMN listen_links TEXT NOT NULL DEFAULT '[]';` followed by
  `UPDATE source_entry SET listen_links = json_array(url) WHERE source = 'deezer' AND (url LIKE 'https://%' OR url LIKE 'http://%');`
  and a header comment naming spec 013 (data-model.md). The csproj already embeds `Migrations/*.sql`.
- [X] T002 In `tests/Jellyfin.Plugin.NewReleases.Tests/Storage/DatabaseTests.cs` move `LatestSchema`
  from 5 to 6 and add a case that builds a version-5 database with one `deezer` entry (http address),
  one `deezer` entry (non-http address) and one `musicbrainz` entry, runs the migrations, and asserts:
  every row is kept, the http Deezer entry's `listen_links` is `["<its url>"]`, the non-http Deezer
  entry and the MusicBrainz entry stay `[]`, and version 6 is recorded.
- [X] T003 [P] In `src/Jellyfin.Plugin.NewReleases/Model/SourceRecords.cs` add
  `IReadOnlyList<string> ListenUrls { get; init; } = [];` to `CatalogueItem`, and in
  `src/Jellyfin.Plugin.NewReleases/Model/StoredRecords.cs` add the same optional `ListenUrls` (default
  `[]`) to `SourceLink`, so no existing constructor call changes.
- [X] T004 [P] Create `tests/Jellyfin.Plugin.NewReleases.Tests/Matching/ListenLinksTests.cs` for
  `ListenLinks.Build(IEnumerable<string> musicBrainzUrls, IEnumerable<string> deezerUrls)`: service
  names from hosts (`artist.bandcamp.com`, `www.deezer.com`, `open.spotify.com`, `soundcloud.com`,
  `music.youtube.com`, `youtu.be`); an unknown host named by the host without `www.`; order Bandcamp,
  Deezer, Spotify, SoundCloud, YouTube, then other hosts ordinally; one link per service; the Deezer
  address wins over a MusicBrainz Deezer address; the ordinally smallest address wins otherwise;
  `javascript:`, `ftp:` and relative addresses are dropped; empty input gives `[]`.
- [X] T005 Create `src/Jellyfin.Plugin.NewReleases/Matching/ListenLinks.cs`: a static class with
  `record ListenLink(string Service, string Url)` and `Build` as described in research R4, so T004
  passes. Keep it pure: no I/O, no state.

**Checkpoint**: `dotnet test --filter "FullyQualifiedName~ListenLinks|FullyQualifiedName~DatabaseTests"` is green.

---

## Phase 2: User Story 1 - Listen to a new release from its card (P1)

**Goal**: every card shows one Listen link per free-streaming service, from MusicBrainz and from the
Deezer entry.

**Independent Test**: refresh against recorded MusicBrainz and Deezer data and read `listen` from the
release list; a MusicBrainz free-streaming link, a paid-only release, a no-link release and a
Deezer-only release each give the right array (quickstart.md).

### Tests for User Story 1

- [X] T006 [P] [US1] Add `tests/fixtures/musicbrainz/releases_listen_links.json`: one browse page whose
  releases carry `relations` with `free streaming` (Spotify, Bandcamp, a Deezer address, a
  `javascript:` address), `streaming` (paid), `purchase for download` and `discogs` entries; two
  releases of one release group; one release group with no relations. Scrub ids to fixture values and
  note it in `tests/fixtures/README.md`.
- [X] T007 [P] [US1] In `tests/Jellyfin.Plugin.NewReleases.Tests/Sources/MusicBrainzSourceTests.cs`
  change the two asserted request URLs to carry `inc=release-groups+artist-credits+url-rels`, and add
  cases on T006: only `free streaming` http/https addresses reach `ListenUrls`; paid, purchase and
  database links are ignored; two releases of one group on one page union into one item; a group with
  no relations has `[]`.
- [X] T008 [P] [US1] In `tests/Jellyfin.Plugin.NewReleases.Tests/Sources/DeezerSourceTests.cs` add: a
  catalogue item carries its `link` as `ListenUrls`, and `[]` when the link is empty or not http(s).
- [X] T009 [P] [US1] In `tests/Jellyfin.Plugin.NewReleases.Tests/Storage/ReleaseRepositoryTests.cs`
  add: links written on first sight; two upserts in the same run union; an upsert in the next run
  replaces (a removed link disappears); an entry pruned with its release takes its links; `ListAsync`
  returns each entry's `ListenUrls` on its `SourceLink`.
- [X] T010 [P] [US1] In `tests/Jellyfin.Plugin.NewReleases.Tests/Api/ReleasesControllerTests.cs` and
  `.../Api/ResponseNamingTests.cs` add: `listen` is present and camelCase; a release with MusicBrainz
  and Deezer entries shows one Deezer link (the Deezer entry's); a Deezer-only release shows its Deezer
  link; a release with no links gives `[]`; `sources` and `covers` are unchanged.
- [X] T011 [P] [US1] In `tests/web/render.test.js` (fixtures in `tests/web/fixtures.js`) add: a card
  renders one link per `listen` item, in order, each with the service as its text, the address as its
  `href`, `target="_blank" rel="noopener"` and an `aria-label` of `Listen to <title> on <service>`;
  a card with `listen: []` renders no Listen link and no empty element for it.

### Implementation for User Story 1

- [X] T012 [US1] In `src/Jellyfin.Plugin.NewReleases/Sources/MusicBrainzSource.cs` add `+url-rels` to
  the `FetchCataloguePageAsync` URL; read each release's `relations` (`target-type` `url`, `type` `free
  streaming`, `url.resource` an absolute http/https address); union the addresses per release group on
  the page and set `ListenUrls` on the item (research R1, R2). Makes T007 pass.
- [X] T013 [P] [US1] In `src/Jellyfin.Plugin.NewReleases/Sources/DeezerSource.cs` set `ListenUrls` to
  the album's `link` when it is an absolute http/https address, else `[]`. Makes T008 pass.
- [X] T014 [US1] In `src/Jellyfin.Plugin.NewReleases/Storage/ReleaseRepository.cs` write
  `listen_links` in `UpsertFromSourceAsync`: union with the stored array when the entry's
  `last_seen_run_id` equals `@runId`, replace otherwise (research R3); add
  `'listenLinks', json(s.listen_links)` to the `sources` JSON of `ListAsync` and read it into
  `SourceLink.ListenUrls` (`JsonWeb` already camel-cases). Makes T009 pass.
- [X] T015 [US1] In `src/Jellyfin.Plugin.NewReleases/Api/Dtos.cs` add `ListenLinkDto(string Service,
  string Url)` and `IReadOnlyList<ListenLinkDto> Listen` to `ReleaseDto`; in
  `src/Jellyfin.Plugin.NewReleases/Api/ReleasesController.cs` fill it with
  `ListenLinks.Build(<musicbrainz entries' ListenUrls>, <deezer entries' ListenUrls>)`. Leave `Sources`
  and `Covers` as they are. Makes T010 pass. Depends on T003, T005, T014.
- [X] T016 [US1] In `src/Jellyfin.Plugin.NewReleases/Web/user-view.html` render `item.listen` in the
  `.nr-links` div of `row()`, before the sources, as described in T011 (use the existing `esc`).
  Keep rendering the MusicBrainz source link for now. Makes T011 pass. Depends on T015.

**Checkpoint**: `dotnet build --configuration Release && dotnet test` and `node --test tests/web/` are
green. A Refresh against fixtures shows Listen links; a Deezer-only card has its Deezer link.

---

## Phase 3: User Story 2 - A lighter source display on the card (P2)

**Goal**: one row; Listen links first; one small MusicBrainz link, only when MusicBrainz lists the
release; no Deezer source link.

**Independent Test**: render cards for a both-sources release, a Deezer-only release, and a
MusicBrainz-only release without Listen links, and read the row (spec User Story 2).

### Tests for User Story 2

- [X] T017 [P] [US2] In `tests/web/render.test.js` add: a release with a `musicbrainz` source renders
  exactly one small MusicBrainz link after the Listen links; a Deezer-only release renders its Deezer
  Listen link and no small link; a MusicBrainz-only release with `listen: []` renders the small link
  alone; no card renders a link whose text is a Deezer source.
- [X] T018 [P] [US2] In `tests/web/styles.test.js` add the rule for the small link to the expected
  stylesheet table (`#nr-user-view .nr-links a.nr-source`: smaller `font-size`, neutral `color`), and
  extend `reachesSourceLink` / `LINK_ATTRIBUTES` handling so that rule is covered by A13, A14, A16,
  A17 and A18 (contrast at least 4.5:1 on the card, underline kept, no `opacity` or `filter`, no
  background). Add one test: the small link's computed size is smaller than the Listen links'.

### Implementation for User Story 2

- [X] T019 [US2] In `src/Jellyfin.Plugin.NewReleases/Web/user-view.html` render the source links
  after the Listen links as one small link: only the `musicbrainz` source, class `nr-source`; drop the
  Deezer source link. Add the `.nr-links a.nr-source` rule (smaller `font-size`, a neutral colour that
  keeps 4.5:1 against the card) and a separator between the two groups. Do not dim, remove the
  underline, or add a background (research R6). Makes T017 and T018 pass. Depends on T016.

**Checkpoint**: `node --test tests/web/` green; the preview mock-up and the page agree on order and
weight.

---

## Phase 4: Polish and release

**Purpose**: documents, the version, deploy, and the first Refresh on the real server.

- [X] T020 [P] Update `docs/domain_knowledge/CONTEXT.md` with the term **Listen link** and where it
  shows, and `README.md` (what a card shows; the Refresh fills Listen links as it reaches each artist).
  Run `tests/Jellyfin.Plugin.NewReleases.Tests/Packaging/DocumentationTests.cs` and fix what it flags.
- [X] T021 [P] Confirm `HttpSurfaceTests` and `ResponseNamingTests`
  pass with the new field and that no route changed.
- [X] T022 Run the full gate: `dotnet build --configuration Release` with zero warnings, `dotnet test`,
  `node --test tests/web/`. Fix every failure before going on.
- [X] T023 (files prepared; commit waits for the user) Prepare the release as the previous releases did (see commits `d415472` and `ddc6f48`): bump
  to `0.6.0` (minor: a migration and a response field) in `build.yaml`, add a `CHANGELOG.md` entry, and
  update the version counts in `tests/Jellyfin.Plugin.NewReleases.Tests/Packaging/` and
  `repo/manifest.json` only in the commit that publishes the package. Commit to `main` with a
  Conventional Commit. Do not push until asked (project rule).
- [X] T024 After the user asks for the push: push `main`, watch the CI run to green
  (`gh run watch`), tag `v0.6.0`, and watch the package workflow publish the release.
- [X] T025 **Deploy (the user's own pass)**: install `0.6.0` on the Jellyfin server from the plugin
  repository and restart Jellyfin. Check the plugin is listed as active and that the migration ran:
  `SELECT max(version) FROM schema_version;` is `6` and
  `SELECT count(*) FROM source_entry WHERE source='deezer' AND listen_links <> '[]';` equals the number
  of Deezer entries (23,101 on the 2026-12-11 copy).
- [ ] T026 **Refresh scan (the user's own pass, after T025)**: run the New Releases scheduled task
  from Jellyfin's Scheduled Tasks and let it finish, then check on the server database:
  - `SELECT count(*) FROM source_entry WHERE source='musicbrainz' AND listen_links <> '[]';` is greater
    than 0 and keeps growing across Refreshes until every followed artist has been reached.
  - `SELECT calls_today FROM source_state WHERE source='musicbrainz';` shows no more MusicBrainz
    requests per artist than the run before the upgrade (spec SC-004).
  - Open the New Releases view: cards show Listen links in the order Bandcamp, Deezer, Spotify,
    SoundCloud, YouTube, with one small MusicBrainz link, and a Deezer-only card shows its Deezer link.
  - At least 75% of 2025-or-later Releases that have a MusicBrainz free-streaming link show a Listen
    link (SC-001).

  A defect found here becomes its own spec; it does not widen this one.

---

## Dependencies and order

- T001 → T002. T003 and T004 are independent of them. T005 needs T004.
- US1 needs the whole of Phase 1. Inside US1: tests T006–T011 first and in parallel; then T012 and
  T013 in parallel; T014 needs T001 and T003; T015 needs T005 and T014; T016 needs T015.
- US2 needs T016. T017 and T018 run in parallel; T019 needs both.
- T020 and T021 run in parallel after US2. T022 needs everything before it. T023 → T024 → T025 → T026,
  in order; T024 waits for the user.

## Parallel example

```text
After Phase 1:  T006, T007, T008, T009, T010, T011        (all tests, different files)
Then:           T012, T013                                (different source files)
```

## Implementation strategy

1. **MVP is Phase 1 plus US1**: Listen links appear on cards, with the old source links still shown.
   Stop and run the gate (T022 subset) before US2.
2. **US2** changes only the page and its tests.
3. **Release last**, and the real-server Refresh scan is the final step of the feature (T026).
