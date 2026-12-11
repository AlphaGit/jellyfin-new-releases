# Feature Specification: Fix library artists stored with an empty Jellyfin id

**Feature Branch**: `012-fix-empty-artist-id`

**Created**: 2026-12-10

**Status**: Draft

**Input**: User description: "Some library artists are stored with an empty Jellyfin id. The artist
link on the page goes nowhere for them, and anything that looks an artist up by Jellyfin id cannot
tell them apart. Find the right Jellyfin artist for these artists. Existing stored artists must get a
correct id on the next refresh without losing releases, decisions or the unfollow state."

## Context

For each artist on an album, the library scan looks for the matching Jellyfin artist by comparing
names exactly (case aside). Jellyfin often stores the artist under a slightly different name than
the album tag, so the comparison finds nothing. Two real examples on the user's server:

- The albums say "Alex Ubago"; the Jellyfin artist is "Álex Ubago" (an accent).
- The albums say "blink-182" and "Static-X"; the Jellyfin artists use a different hyphen character
  that looks the same.

When nothing matches, the plugin stores the artist with an all-zero id. On the user's server 20 of
the library artists are in this state. The effects are:

- **The artist name on the page links nowhere.** The link opens the Jellyfin page of the all-zero id.
- **Artists cannot be told apart by Jellyfin id.** The all-zero id is shared. This already made
  Unfollow act on the wrong artist (fixed separately by naming the artist by its stored id).
- **The Artist filter cannot select these artists.** The filter works by Jellyfin id.

This feature makes the scan find the right Jellyfin artist in these cases. All 20 affected artists
on the user's server have a Jellyfin artist; none lacks one. Jellyfin creates an artist for every album
artist it has scanned, and the plugin only reads what Jellyfin has scanned, so an album artist without
a Jellyfin artist is not a case this feature plans for.

## Clarifications

### Session 2026-12-10

- Q: How is an artist with no Jellyfin artist handled? → A: It is not a case. Every library artist has
  a Jellyfin artist, because the plugin reads only what Jellyfin has scanned. An artist deleted from
  Jellyfin leaves the library scan and its stored row is removed. Jellyfin ids are unique across artist
  items, so a stored id never points at another artist. No no-id state, storage change or page rule is
  added.
- Q: Two Jellyfin artists fit one album artist (the server has two "Trans-Siberian Orchestra" items with
  the same MusicBrainz id). Which one is used? → A: Both. They are two separate library artists. The
  lowest-id item keeps the artist key the album artist already has; each other item gets that key plus
  its own Jellyfin id. Both show the same albums, so each lists the same Releases and is queried
  separately, and Unfollow and decisions act on each one on its own.
- Q: How are names compared? → A: In two passes. First the plugin's existing name normalizer (case,
  accents, `&` as "and", other punctuation dropped). Only for an album artist that pass leaves
  unmatched, a second pass compares letters and digits only. On the user's server the first pass fixes
  17 of the 20 artists; the second fixes the other 3 (`Laur & Team Grimoire`, `Mantis & Rekoil`,
  `J.Rabbit`). The artist key rules do not change.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - The artist link works for every artist (Priority: P1)

A user clicks the artist name next to a Release of "Alex Ubago". Jellyfin opens the page of the
artist "Álex Ubago", the same as for any other artist.

**Why this priority**: This is the visible defect. It affects 20 artists on the user's server.

**Independent Test**: Scan a library where the album artist is "Alex Ubago" and the Jellyfin artist
is "Álex Ubago". Confirm that the stored artist has the id of the Jellyfin artist.

**Acceptance Scenarios**:

1. **Given** an album artist whose name differs from the Jellyfin artist only by accents, **When**
   the library is scanned, **Then** the library artist gets the id of that Jellyfin artist.
2. **Given** an album artist whose name differs from the Jellyfin artist only by punctuation
   (look-alike hyphens, apostrophes, dots), **When** the library is scanned, **Then** the library
   artist gets the id of that Jellyfin artist.
3. **Given** an album artist and a Jellyfin artist that carry the same MusicBrainz artist id but
   different names, and no Jellyfin artist fits the name, **When** the library is scanned, **Then**
   the library artist gets the id of that Jellyfin artist.
4. **Given** two different Jellyfin artists that both fit a name, **When** the library is scanned,
   **Then** both are kept as separate library artists, as FR-003 says.

---

### User Story 2 - Existing artists heal on the next refresh (Priority: P1)

The user installs the fixed version. After the next Refresh, the 20 artists that had the empty id
have the correct id. Nothing else about them changes: their Releases, their Have it, Want it and
Ignore decisions, and their Unfollow state are as before.

**Why this priority**: The user already has the damaged rows. A fix that only helps new scans
leaves them broken until the artist is removed and added again, which loses decisions.

**Independent Test**: Start with a stored artist that has the empty id, plus a Release, a decision
and an Unfollow. Run the scan with a Jellyfin artist that now matches. Confirm the id is set and
the Release, the decision and the Unfollow are unchanged.

**Acceptance Scenarios**:

1. **Given** a stored artist with the empty id and a matching Jellyfin artist, **When** Refresh
   runs, **Then** the stored artist has that Jellyfin id.
2. **Given** such an artist with stored Releases, decisions and an Unfollow, **When** Refresh runs,
   **Then** all of them remain, and the artist keeps the same identity in the plugin.
3. **Given** an artist that was already correct, **When** Refresh runs, **Then** nothing about it
   changes.

---

### Edge Cases

- **Several album artist spellings for one artist.** The scan already merges entries that share a
  key. The id of the merged artist must be the matched Jellyfin id, not the first entry's empty one.
- **Jellyfin artist exists, the album artist has no MusicBrainz id.** Name matching alone decides.
- **MusicBrainz id conflicts with the name match.** The name fit wins. Several unrelated Jellyfin
  artists can share one collaboration's id, so the id alone cannot name the artist.
- **The artist key and MusicBrainz id stored for an artist keep the rule they had before this feature**
  (the exact-name item's id, else the albums' id, else the name). Finding a Jellyfin artist by a
  looser name sets only the Jellyfin id.
- **The artist key must not change.** It is derived from the MusicBrainz id, else the normalized
  name, and decisions and Unfollow hang off it. This feature never rewrites it.
- **Names that normalize to nothing.** An artist name made only of punctuation matches by exact
  name or MusicBrainz id only.
- **The lowest-id item is deleted from Jellyfin.** The remaining item becomes the lowest and takes the
  original key. The row that had the added key is removed with its decisions. This is accepted.
- **Two library artists fit one Jellyfin artist.** For example "t.A.T.u" and "t.A.T.u." both fit the
  Jellyfin artist "t.A.T.u_". Both point to it, and neither is dropped.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The library scan MUST match an album artist to a Jellyfin artist when their names
  differ only by case, accents, or punctuation. It MUST compare names with the existing name
  normalizer first, and only for an album artist that finds no match, compare again using letters and
  digits only.
- **FR-002**: When no Jellyfin artist fits the album artist by name, and the album artist carries a
  MusicBrainz artist id that a Jellyfin artist also carries, the scan MUST match them whatever their
  names are. When several Jellyfin artists carry that id, the scan MUST use the one with the lowest
  Jellyfin id and MUST NOT split. An id match never overrides a name fit: Jellyfin can give
  unrelated artists the id of a collaboration (54 such artists on the user's server).
- **FR-003**: When more than one Jellyfin artist fits an album artist by name, the scan MUST keep every one of them as its own library artist. The one with the
  lowest Jellyfin id keeps the artist key the album artist already has. Each other one gets that key
  followed by its own Jellyfin id. A key, once given, is the same on every later scan.
- **FR-004**: After a Refresh, every stored artist MUST have the id of its matching Jellyfin artist,
  including artists that were stored earlier with the all-zero id.
- **FR-005**: Correcting an artist's Jellyfin id MUST NOT change its artist key, and MUST NOT remove
  or alter its Releases, decisions or Unfollow state.

### Key Entities

- **Library artist**: an artist of the user's library, identified in the plugin by its artist key,
  with an optional Jellyfin id.
- **Jellyfin artist**: the artist item Jellyfin keeps for a name, which the page links to.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: After one Refresh on the user's server, none of the 20 affected artists has the
  all-zero id, and at least the accent and hyphen cases (Alex Ubago, blink-182, Static-X) link to
  their Jellyfin page.
- **SC-002**: On the user's server, no artist is stored with the all-zero id after the first Refresh.
- **SC-003**: The count of Releases, decisions and unfollowed artists is identical before and after
  the first Refresh with the fix.
- **SC-004**: A user can open the Jellyfin page of any artist shown on the page that has one, in one
  click.

## Assumptions

- Matching ignores case, accents and punctuation. It does not use fuzzy distance, so "Mago de Oz"
  never matches a different name. The looser second pass is used only to find the Jellyfin artist, never
  to build an artist key.
- The artist key rules of earlier specs stay as they are.
- The first Refresh after the upgrade corrects stored artists; no separate repair step or admin
  action is added.
