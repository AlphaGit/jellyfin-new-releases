# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## 0.6.1 — 2026-12-12

### Changed

- **A tidier filter bar.** The Artist filter is now an autocomplete: type to see matching artists
  and pick one. The Type and State lists and the date fields are styled for the dark theme, and the
  date picker icon is visible. Release cards and year headings now share the filter bar's width.
  Artist names in the Unfollowed artists tab are easier to read.

## 0.6.0 — 2026-12-11

### Added

- **Listen links on every release.** A release now shows one link for each free-streaming service
  where it can be heard, such as Bandcamp, Deezer, Spotify, SoundCloud and YouTube, in that order.
  The links come from MusicBrainz's "free streaming" links and from a release's Deezer page, so a
  release only Deezer lists has one too. Links to paid services are not shown. The first refresh after
  the upgrade fills in MusicBrainz's links as it reaches each artist; Deezer's are there at once.

### Changed

- **A quieter link row.** The row of source links is now one row: the Listen links, then one small
  MusicBrainz link. The separate Deezer link is gone, because Deezer is a Listen link.

## 0.5.3 — 2026-12-10

### Fixed

- **0.5.2 listed extra artists.** Jellyfin sometimes gives several unrelated artists the MusicBrainz
  id of a collaboration, and 0.5.2 listed each of them as an artist of its own (for example "Epica"
  next to "Epica & Therion"). It also listed an artist twice when Jellyfin holds two artists with the
  same name. An artist is now found by its name first, and the MusicBrainz id is used only when no
  name fits. When several Jellyfin artists fit, the one with the lowest id is used. The next refresh
  removes the extra artists.

## 0.5.2 — 2026-12-10

### Fixed

- **0.5.1 could give an artist a new internal key** when Jellyfin knew it under a slightly different
  name and had a MusicBrainz id for it. The artist then lost its Want it, Ignore and Unfollow decisions
  at the next refresh. The key no longer changes: the scan only adds the Jellyfin id. If you installed
  0.5.1 and ran a refresh, restore your database backup taken before the install. If you did not run a
  refresh, nothing is lost.

## 0.5.1 — 2026-12-10

### Fixed

- **Artists whose name differs slightly between your albums and Jellyfin.** An artist such as
  "Alex Ubago" (Jellyfin: "Álex Ubago") or "blink-182" (Jellyfin uses a different hyphen) was stored
  without its Jellyfin id. Its name on the page linked nowhere, and Unfollow acted on a different
  artist. The scan now finds the right Jellyfin artist, and the next refresh corrects artists stored
  earlier without changing their releases, decisions or Unfollow. When Jellyfin holds two artists
  with the same name, both are listed.
- Unfollow and Follow now name the artist by the plugin's own artist id, so two artists can no longer
  be confused. The routes are `POST Artists/{artistId}/Unfollow` and `.../Follow`, and each artist in
  the list response carries `artistId`.

## 0.5.0 — 2026-11-15

### Added

- **Unfollow.** Next to each artist name there is now a small Unfollow button, apart from the
  Release buttons. Unfollowing an artist hides their Releases from the list for every user, and
  the daily refresh stops reading the sources for them. It is meant for artists that are in your
  library only because they collaborate with one you follow, or that you do not want to track.
  Releases you already marked Have it, Want it or Ignore stay where they are. The new Unfollowed
  artists tab lists them with a Follow button, and Follow brings the artist back. On the
  administrator page, Unfollowed artists shows their count and Clear unfollowed artists follows
  every artist again. Purge release data and Clear Archive leave unfollowed artists alone.

### Changed

- New routes: `POST Artists/{id}/Unfollow`, `POST Artists/{id}/Follow`, `GET Artists/Unfollowed`
  and `POST Admin/ClearUnfollowedArtists`. Each Release in the list response carries
  `artistUnfollowed`, and the administrator status carries `unfollowedArtists`.
- Upgrading runs one database migration that adds a table and changes no existing row.

## 0.4.0 — 2026-11-10

### Added

- **Want it.** A release can now be marked Want it, next to Ignore and Have it. It moves to a new
  Want it tab, a shopping list shared by every user. From there you can mark it Have it (you
  bought it), Ignore (you decided against it) or Restore it to the list. In the Archive, Restore
  and Want it are offered. A Want it release that your library gains leaves the tab by itself.
  Purge release data and Clear Archive leave Want it decisions in place.

### Changed

- The list endpoint accepts `wanted=true` for the Want it list, and `POST Releases/{id}/WantIt`
  records the decision. Asking for `archived=true` and `wanted=true` together answers 400.
- Upgrading runs one database migration that keeps every existing Ignore and Have it decision.
  A downgrade to an older version is not supported after it.

## 0.3.1 — 2026-10-11

### Changed

- **The Unmatched artists table is easier to read.** Reason lists each source's matching steps as
  bullets, one step per line, so the column stays narrow and How to fix gets most of the width.
  A line separates the rows, and every cell starts at the top of its row.

## 0.3.0 — 2026-10-10

### Changed

- **The Unmatched artists table explains each failure.** The columns are now Artist, Reason and
  How to fix. Reason shows each enabled source's matching steps, each marked passed (✓), failed
  (✗) or not reached (–), with the scores that decided it. How to fix gives one fix for each
  source that failed, for the step that failed, and then says whether the artist is still
  tracked through another source. The fix for a Deezer failure no longer tells you to set the
  MusicBrainz artist ID, which Deezer does not use. After the next refresh, a fix also lists the
  candidates the search found, with their MusicBrainz IDs ready to copy.
- **A disabled source no longer lists its artists.** An artist that only a disabled source failed
  leaves the table. The stored result returns when you enable the source again.
- **The administrator status response changed.** Each `unmatched` entry has `reasons` in place of
  `sources` and `hint`. A script that reads `hint` stops finding it.
- **Ownership counts every artist credited on a release.** A release is owned when its album is in
  the library under any library artist credited on it, not only under the artist it was found for.
  An album by an artist the release does not credit is never compared, even with the same title.

### Fixed

- **Placeholder artists no longer flood the refresh.** An artist tagged with a MusicBrainz
  special-purpose artist, such as Various Artists or [unknown], or matched to Deezer's Various
  Artists, gets no catalogue request at any source and no releases. The Unmatched artists table
  lists it with the step Placeholder and a fix for a real artist tagged by mistake.
- **Joint artists refresh.** An artist that Jellyfin stores with several MusicBrainz IDs, such as
  "Seven Lions + Kill the Noise", no longer fails every run with a malformed request. Its list
  holds only the releases credited to all of its members.
- **A busy source gets time before a retry.** A "retry after 0 seconds" answer no longer replaces
  the plugin's own backoff, and that backoff is now 1, 4 and 16 seconds (was 0.2, 0.8 and 3.2), so
  fewer artists fail while MusicBrainz is busy.
- **A run interrupted by a restart is closed.** When the plugin starts, a run left open is
  recorded as Interrupted, so the administrator page no longer shows "(running)" when nothing
  runs. A database created before this version keeps such a run open and logs one warning.

## 0.2.1 — 2026-10-10

### Fixed

- **A caller authenticated by API key gets a clean `401`.** The release list, the artist list and
  the Ignore, Have it and Restore actions need a signed-in user. Called with an API key, they
  answered `400` and wrote an error to the server log; they now refuse the request as
  unauthenticated and log nothing. Signed-in users see no change.

## 0.2.0 — 2026-10-04

### Upgrading from 0.1.x — once

- **Remove the copy left under the old name.** The plugin was published as "Jellyfin New
  Releases" and is now "New Releases". Jellyfin replaces an older copy only when the names match,
  so after this update the server's plugin directory holds a folder named
  `Jellyfin New Releases_<version>` beside the new `New Releases_0.2.0.0`. Stop the server, delete
  the `Jellyfin New Releases_<version>` folder and nothing else, and start it again. No later
  upgrade needs this.
- **Replace the repository address.** The catalogue is no longer served from GitHub Pages. In
  Dashboard → Plugins → Repositories, replace the old `github.io` address with
  `https://raw.githubusercontent.com/AlphaGit/jellyfin-new-releases/main/repo/manifest.json`.
  A server left on the old address does not see 0.2.0 or any later version.

### Changed

- **The Artist filter is a text field with suggestions.** Type part of a library artist's name
  and pick from the browser's own suggestions. The filter applies only to a name that matches a
  library artist; clearing the field, or Clear, removes it. It stays operable by keyboard.
- **"Ignore", "Have it" and "Restore" share one button style.** "Ignore" and "Have it" have the
  same width and line up on each card.
- **The source link is readable in the dark theme.** Its text has a contrast of at least 4.5:1
  against the card, and it still reads as a link.

### Added

- **Each release card shows the record's cover.** The cover comes from Deezer, then from the
  Cover Art Archive when Deezer has none, and a neutral placeholder of the same size shows when
  neither loads. Covers load only as cards come into view, directly from those image hosts; the
  plugin server does not fetch, store or proxy them.

## 0.1.1 — 2026-09-20

### Fixed

- **Both embedded pages were unusable on Jellyfin 12 and now work.** The plugin never stated how
  its own JSON responses should be named, so it inherited the host's default; on Jellyfin 12 that
  default writes PascalCase, which neither page could read. The New Releases view showed "No data
  yet" with releases stored, and every value on the administrator page showed a dash. Each endpoint
  now declares its naming with `[Produces(JsonDefaults.CamelCaseMediaType)]`, so a later change to
  the host's default cannot silently blank the pages again.

### Changed

- Routes renamed to the convention Jellyfin uses for its own endpoints: PascalCase segments,
  multi-word segments concatenated, and no `api` segment. `Plugins/NewReleases/api/admin/run-now`
  becomes `Plugins/NewReleases/Admin/RunNow`, and so on for every route;
  `Plugins/NewReleases/UserView` is unchanged. The prefix now has one authoritative source, and
  `docs/http-surface.md` records the convention. **No installed client is affected**: only the
  plugin's own pages call these paths.

## 0.1.0 — 2026-09-20

### Added

- Track New Releases: a daily Refresh matches library artists at MusicBrainz and Deezer, merges
  both sources into one release per artist and normalized title, and decides ownership by track
  list against the best-overlapping Official edition.
- New Releases view (Plugin Pages): Missing, Incomplete and Upcoming releases grouped by year with
  artist, type, date, state and source links; filters by artist, type, state and date range;
  keyboard operable with announced actions.
- Ignore / Have it / Restore decisions shared server-wide, kept in an Archive that survives
  Purge release data.
- Admin page: sources, release types, "released since" cutoff, User-Agent contact, source health,
  run status, unmatched artists with fix-it links, Run now, Purge release data, Clear Archive.
- Per-user library access on the list and the Archive.
- Per-source request rate, daily budget and cooldown; identifying User-Agent.
- A published plugin repository at
  `https://raw.githubusercontent.com/AlphaGit/jellyfin-new-releases/main/repo/manifest.json`,
  kept current by the release workflow, so the plugin can be installed from the Jellyfin catalogue
  rather than sideloaded.

### Removed

- Support for Jellyfin 10.11.x. One package is published, declaring Jellyfin 12 as the server
  version it supports, so no older server is offered a build it cannot load.

### Changed

- **The plugin now runs on Jellyfin 12, and only on Jellyfin 12.** It targets `net10.0` and pins
  `Jellyfin.Controller`, `Jellyfin.Model`, `Jellyfin.Data` and `Jellyfin.Database.Implementations`
  to `12.0.0`. Nothing a user sees behaves differently.
- The New Releases page entry is registered through Plugin Pages' own registration interface at
  server start and withdrawn at shutdown, instead of by writing into that plugin's configuration
  file. Plugin Pages 3.0.0.0 is the minimum for the menu entry; without it, or with an older
  build, the plugin still loads and the admin page, API and refresh all still work.
- The New Releases page now states when the releases were last checked, not when a refresh last
  ran: "Releases last checked <relative time> ago." A refresh that reaches no source no longer
  makes the data look fresh, and the age keeps growing until a source actually answers.
- The empty state now follows whether any release is stored, so it appears again after
  Purge release data even though refresh runs are still on record.
- The admin page shows the data age beside the last run, so the two can be seen to diverge.
