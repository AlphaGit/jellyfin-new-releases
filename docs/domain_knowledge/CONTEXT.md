# Jellyfin New Releases — Domain Context

Canonical vocabulary for the New Releases plugin: what each concept means, where its boundary
is, and the exact label it carries in the user interface, the admin page, and code. Specs,
plans, UI strings, and identifiers use these terms verbatim.

## Canonical terms

| Term | Meaning | Where it appears | _Avoid_ |
| --- | --- | --- | --- |
| **New Releases** | The plugin and its user-facing page: releases by library artists that the library does not contain, read as "new to your library". | Plugin name, side-menu entry, page title, repository, roadmap board. | Release Radar, Missing Releases |
| **Source** | An external release database the plugin reads: MusicBrainz, Deezer. | Admin "Sources" section; per-row source links. | catalogue, provider, adapter (in UI) |
| **Catalogue** | An artist's whole body of releases as known to the sources. Not a system, not a UI word. | Prose only. | — |
| **Library artist** | An artist credited as album artist of at least one album in a Jellyfin music library. Featured-credit-only artists are not library artists. | Admin counts ("Library artists"). | — |
| **Followed artist** | A library artist the plugin tracks: the default for every library artist. Refresh queries the sources for it and its undecided Releases reach the list. Also called tracked. | Not shown as a word; it is the absence of an Unfollow. | — |
| **Unfollowed artist** | A library artist with an Unfollow decision: server-wide, kept while the artist is out of the library. Refresh skips it fully (no source request, no ownership check) and the list hides its undecided Releases. Its Have it, Want it and Ignore decisions are untouched. | Tab "Unfollowed artists"; admin line "Unfollowed artists". | ignored artist, muted artist, untracked artist |
| **Unfollow** | User action: stop tracking this artist. No confirmation. Applies to every user. | Small button next to the artist name on every Release row, apart from the Release buttons. | Ignore (that is a Release action), mute, stop tracking |
| **Follow** | User action: undo an Unfollow. The artist's stored Releases with no decision show in the list again at once; new Releases come with the next Refresh. | Button "Follow" in the Unfollowed artists tab, and in place of "Unfollow" on the rows of an unfollowed artist. | Restore (that undoes a Release decision), unmute |
| **Unmatched** | A library artist for which no source identity could be established with confidence. Fixed in Jellyfin by setting the MusicBrainz artist ID, never in the plugin. | Admin "Unmatched artists" section. | unresolved, not found |
| **Release** | A musical work as a whole (an album or EP). MusicBrainz "release group", Deezer "album". All editions belong to one Release. | Row title in the list. | album (as the generic word), release group |
| **Edition** | One concrete version of a Release (a pressing, a deluxe or regional variant). Carries the track list used by the ownership check. MusicBrainz "release". Only Official editions count; Promotion, Bootleg, and Pseudo-release editions are ignored. | Incomplete rows: "compared with <edition> from <source>". | version, pressing, release (MusicBrainz sense) |
| **Listen link** | An address where a Release can be heard for free, on one service. At most one per service, from MusicBrainz's "free streaming" links or the Release's Deezer page, shown in the order Bandcamp, Deezer, Spotify, SoundCloud, YouTube, then other services by host name. Paid streaming links are not Listen links. | Links named for their service in the row's link area, before the small MusicBrainz link. Code: `ListenLinks`, `listen_links`. | stream link, source link |
| **Source entry** | One source's record of a Release: source identifier, source page link, last complete refresh that returned it. A Release exists while it has at least one Source entry. | Never as a word in UI; rendered as the row's source links. Code: `SourceEntry`. | listing, reference, sighting |
| **Release type** | The kind of Release: Album, EP, Single, Compilation, Live, Remix, Soundtrack. Albums and EPs are on by default. Mapping and inclusion rules: [release-types.md](release-types.md). | Admin type checkboxes; "Type" filter values; row badge. | record type, primary type, secondary type (in UI) |
| **Missing** | State: the library has no album for this Release. | State badge; "State" filter value. | absent, wanted |
| **Incomplete** | State: the library has an album for this Release but not every track of the best-matching Edition. The missing track titles are shown. | State badge; "State" filter value. | partial |
| **Upcoming** | State: the Release is dated after today. Shown in its own group above the newest year. | State badge; "State" filter value; group heading. | announced, pre-release |
| **Undated** | Group of Releases for which no source gives any date. Always the last group. Year-only Releases are not Undated; they sit in their year after fully dated ones. | Group heading "Undated". | unknown date, no date |
| **In library** | State: the library has every track of the best-matching Edition, or a user said Have it. Not listed. | Explanatory text only (e.g. in the Archive). | owned (in UI), have |
| **Owned** | Internal name for the automatic check's positive result. | Code and plan only, never UI. | — |
| **Ignore** | User action: this Release is not wanted. Moves it to the Archive for every user. | Row button "Ignore". | dismiss, hide, not interested |
| **Have it** | User action: this Release counts as In library regardless of the automatic check. Moves it to the Archive for every user. | Row button "Have it". | mark as owned, already own |
| **Want it** | User action: this Release is wanted but not yet in the library. Moves it to the Want-it list for every user. A Want-it Release the library later gains leaves the Want-it list by itself. | Row button "Want it"; tab "Want it". | wishlist, bookmark, favourite |
| **Want-it list** | The set of Releases with a Want it decision: a shopping list. Shared server-wide, filtered by the viewer's library access, grouped and filtered like the list. Not part of the Archive. From it, a user can Have it, Ignore, or Restore. | Tab "Want it" on the New Releases page. | wishlist, shopping list (in UI), cart |
| **Archive** | The set of Releases with an Ignore or Have-it decision. Shared server-wide, browsable, filtered by the viewer's library access. | Tab or link "Archive" on the New Releases page. | hidden, hidden list, ignored list, dismissed |
| **Restore** | User action: undo a decision (Ignore, Have it or Want it); the Release returns to the list. | Button "Restore" in the Archive and in the Want-it list. | undo, unhide, unarchive |
| **Refresh** | The plugin's scheduled task: enumerate library artists, query sources, recompute ownership. Runs daily by default; interval edited in Jellyfin's Scheduled Tasks. | Jellyfin task "Refresh new releases", category "New Releases"; admin status ("Last refresh", "Next refresh"). | scan, sync, update |
| **Run now** | Admin action: start a Refresh immediately. | Admin button "Run now". | scan now, sync now, fetch |
| **Purge release data** | Admin action: delete all stored Releases, Source entries, and ownership results. Leaves the Archive intact. | Admin button "Purge release data". | purge, clear cache, reset |
| **Clear unfollowed artists** | Admin action: delete every Unfollow decision, including those of artists not in the library now. Leaves Releases, Want-it decisions and the Archive intact. | Admin button "Clear unfollowed artists". | reset artists |
| **Clear Archive** | Admin action: delete all Ignore and Have-it decisions. Leaves release data and Want-it decisions intact. | Admin button "Clear Archive". | clear user decisions, reset decisions |
| **Released since** | Optional admin cutoff: only Releases dated on or after this day are considered. Default unrestricted. | Admin date field "Released since". | lookback, window, since date |
| **Complete / Partial / Failed** | Outcome of one source fetch for one artist within a Refresh. Only a Complete fetch may remove a Source entry. | Admin run status. | success/error (as the only words) |

## Domain boundaries

- The plugin reads the Jellyfin library and never writes to it. Artist identity belongs to
  Jellyfin; an Unmatched artist is corrected there.
- Name-based artist matching is conservative: a source's candidate is accepted only when it is
  unambiguous (MusicBrainz score ≥ 85 with no runner-up within 5 points) or corroborated by the
  library (Deezer: exact normalized name and a release title matching an album the library
  already holds). Otherwise the artist is Unmatched at that source.
- Ownership is judged per Release, by comparing the library album's tracks with the
  best-matching Edition's track list, using exact equality of normalized titles (see
  [title-normalization.md](title-normalization.md)). A user's Have it or Ignore decision overrides the
  automatic result and survives later refreshes and purges.
- The list, the Want-it list and the Archive are one shared, server-wide set; a Release is in at
  most one of them. What each viewer sees is filtered by the Jellyfin music libraries that viewer
  may access.
- A Want it decision is kept while the library has the Release (it is then in none of the three)
  and applies again if the library loses it. Have it and Ignore do not reopen this way.
- An Unfollow is an artist-level decision, separate from the three Release decisions. It is
  server-wide, stored by artist key so it survives Purge release data, Clear Archive and the
  artist leaving the library (it applies again on return), and it never changes a Release
  decision. A Release stored under a followed artist is not affected when it credits an
  unfollowed one.
- A Release leaves the list only when the library has it, its artist stops being a library
  artist, or no Source entry remains. Source entries are removed only by a Complete fetch that
  omits them.

## UI conventions

- All UI text is English only; there is no translation layer. Labels use the canonical term
  verbatim, in sentence case as in the Jellyfin web client ("Purge release data", "Run now").
  Proper terms keep their capital: "Archive", "Have it".
- The list is grouped by year, newest first, with "Upcoming" above and "Undated" below.
- Filter values and badges use the state and type names exactly: Missing, Incomplete,
  Upcoming; Album, EP, Single, Compilation, Live, Remix, Soundtrack, Bootleg.
- Fixed sentences: empty state "No data yet. New Releases is waiting for its first refresh.";
  stale data "Releases last checked <relative time> ago." (relative time, never a raw timestamp).
- Code identifiers are the PascalCase form of the term: `LibraryArtist`, `SourceEntry`,
  `ReleaseState.Incomplete`, `HaveIt`, `WantIt`, `Archive`, `UnfollowedArtist`.

## Related documents

- [ADR-0001 Ownership is decided per Release by track list](adr/0001-ownership-per-release-by-track-list.md)
- [ADR-0002 v1 sources are MusicBrainz and Deezer](adr/0002-sources-musicbrainz-and-deezer.md)
- [Release types](release-types.md) — how source types map to ours, inclusion rule, displayed badge.
- [Title normalization](title-normalization.md) — the deterministic transformation behind every title comparison.
- [Feature spec: Track New Releases](../../specs/001-track-new-releases/spec.md) — the feature this vocabulary was settled for.
- [Feature spec: Want it list](../../specs/010-want-it-list/spec.md) — adds Want it, the Want-it list, and Restore from it.
- [Feature spec: Unfollow artist](../../specs/011-unfollow-artist/spec.md) — adds Unfollow, Follow, the Unfollowed artists tab, and Clear unfollowed artists.
