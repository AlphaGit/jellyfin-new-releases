# Feature Specification: Listen links on release cards

**Feature Branch**: `013-listen-links`

**Created**: 2026-12-11

**Status**: Draft

**Input**: User description: "Show free-streaming links on release cards, taken from MusicBrainz, so
the user can hear a new release before deciding to buy it. Make the source display on the card
lighter: one row that holds the listen links, with the sources kept small."

## Context

New Releases reads two sources, MusicBrainz and Deezer. A card lists one link per source, each as
prominent as the others, in a row of its own. The card has no way to hear the release.

MusicBrainz records, per release, where it can be heard. Links typed **free streaming** point to
services such as Spotify, Deezer, Bandcamp, SoundCloud and YouTube. In a random sample of 80 Missing
Releases that MusicBrainz lists, 32 of 40 from 2025 or later and 23 of 40 from all years had at
least one. Links typed **streaming** (paid services) are a different type and are not wanted here.

An earlier idea was to drop Deezer and read MusicBrainz only. A check of the live library (975
artists, 50,321 stored Releases) ruled it out. Deezer is the only source for a large share of recent
Releases:

| Missing Releases dated 2026 | Count |
|---|---|
| Only Deezer lists | 980 |
| Only MusicBrainz lists | 637 |
| Both list | 686 |

In the last 90 days, 277 of 601 were Deezer-only. Both sources stay.

## Clarifications

### Session 2026-12-11

- Q: In what order do the Listen links appear? → A: Bandcamp, Deezer, Spotify, SoundCloud, YouTube, then any other service by host name.
- Q: Drop Deezer as a source? → A: No. Deezer is the only source for about 45% of recent Missing Releases, so both sources stay.
- Q: Should Deezer's own link to a Release count as a Listen link? → A: Yes. A Release Deezer lists gets a Deezer Listen link from its Deezer entry, in the Deezer position. When MusicBrainz also lists a Deezer free-streaming link for it, the card shows one Deezer link.
- Q: Which source links stay in the small part of the link row? → A: One small "MusicBrainz" link, shown only when MusicBrainz lists the Release. Deezer has its Listen link, so it has no small link.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Listen to a new release from its card (Priority: P1)

A user opens the New Releases view and sees a Missing Release. The card has one link for each free
streaming service that carries it, such as Spotify, Deezer or Bandcamp. The links come from MusicBrainz
and from the Release's Deezer entry. The user follows one and
hears the release before deciding whether to buy it.

**Why this priority**: This is the new user-facing value.

**Independent Test**: Refresh against recorded MusicBrainz and Deezer data, open the view, and check
that a Release with a MusicBrainz free-streaming link and a Release with only a Deezer entry each
show links named for their service that open the right addresses.

**Acceptance Scenarios**:

1. **Given** a Release whose MusicBrainz data has a free-streaming link, **When** the user opens its
   card, **Then** the card shows a Listen link, named for its service, to that address.
2. **Given** a Release whose MusicBrainz data has only a paid-streaming link, **When** the user
   opens its card, **Then** the card shows no Listen link.
3. **Given** a Release whose MusicBrainz data has no streaming links, **When** the user opens its
   card, **Then** the card shows no Listen link and no empty placeholder for it.
4. **Given** a Release with free-streaming links on several services (for example Spotify, Deezer and
   Bandcamp), **When** the user opens its card, **Then** the card shows one Listen link for each
   service, in the order Bandcamp, Deezer, Spotify, SoundCloud, YouTube, then any other service by
   host name.
5. **Given** a Release with several free-streaming links to the same service, **When** the user opens
   its card, **Then** the card shows one Listen link for that service.
6. **Given** a Release that only Deezer lists, **When** the user opens its card, **Then** the card
   shows a Deezer Listen link to its Deezer entry.
7. **Given** a Release that Deezer lists and for which MusicBrainz also has a Deezer free-streaming
   link, **When** the user opens its card, **Then** the card shows one Deezer Listen link.

---

### User Story 2 - A lighter source display on the card (Priority: P2)

The card stops giving the sources a full row of equal links. One row holds the Listen links, followed
by one small MusicBrainz link that is visibly less prominent than the Listen links.

**Why this priority**: It makes room for the Listen links without making the card heavier.

**Independent Test**: Open the view for Releases with and without Listen links and check the link row
against the acceptance scenarios.

**Acceptance Scenarios**:

1. **Given** a Release that MusicBrainz lists, **When** the user looks at its link row, **Then** the
   Listen links and one small MusicBrainz link share one row, and the MusicBrainz link is visibly
   less prominent than the Listen links.
2. **Given** a Release that MusicBrainz lists and that has no Listen link, **When** the user looks at
   its link row, **Then** the row holds the small MusicBrainz link alone.
3. **Given** a Release that only Deezer lists, **When** the user looks at its link row, **Then** the
   row holds the Deezer Listen link and no small source link.
4. **Given** a Release that both sources list, **When** the user looks at its link row, **Then** the
   row shows Deezer once, as a Listen link.

---

### Edge Cases

- A Release group has several editions and only some carry a free-streaming link: the Release shows
  the links of all its Official editions, one per service.
- A free-streaming link points to a service no longer reachable: the card still shows it; the
  plugin does not check links.
- A Release gains a free-streaming link at MusicBrainz after it was first listed: the next Refresh
  adds the link to the card.
- A free-streaming link is removed at MusicBrainz: the next Refresh removes it from the card.
- A free-streaming link address is not an http or https address: the card does not show it.
- A free-streaming link points to a service the plugin has no name for: the card names it by its host
  name.
- A Release that only Deezer reports has no MusicBrainz data: its only Listen link is the Deezer one.
- A Release Deezer lists, with a Deezer address from MusicBrainz that differs from the Deezer entry's
  address: the card shows one Deezer link, the one from the Deezer entry.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The plugin MUST capture, for each Release that MusicBrainz lists, the free-streaming
  links from MusicBrainz, and MUST ignore every other link type, including paid streaming. It MUST
  also treat a Release's Deezer entry as a Deezer Listen link.
- **FR-002**: The plugin MUST keep one Listen link per service for a Release, and MUST list them in
  this order: Bandcamp, Deezer, Spotify, SoundCloud, YouTube, then any other service by host name.
  When a Release has a Deezer entry and a MusicBrainz Deezer link, the Deezer entry's address wins.
- **FR-003**: The plugin MUST accept only http and https addresses as a Listen link.
- **FR-004**: A card MUST show each Listen link named for its service, and MUST show none when the
  Release has no free-streaming link. It MUST do so in every view that lists the Release, with a
  link name that tells a screen reader the link opens the Release on that service.
- **FR-005**: A card MUST show its Listen links and, when MusicBrainz lists the Release, one small
  link to the Release's MusicBrainz page in a single row. The MusicBrainz link MUST be visibly less
  prominent than the Listen links. A card MUST NOT show a separate small Deezer source link.
- **FR-006**: Each Refresh MUST update a Release's Listen links, adding, changing or removing them to
  match MusicBrainz.
- **FR-007**: The Listen links MUST NOT add a request per Release. They MUST fit the request budget
  the plugin already keeps for MusicBrainz.
- **FR-008**: The API responses the web client reads MUST keep the documented naming and route rules,
  and MUST add the Listen links without removing a field the client still reads.
- **FR-009**: The plugin's name and identifier MUST NOT change.
- **FR-010**: The tests MUST NOT call the network. They use recorded MusicBrainz responses that
  include free-streaming, paid-streaming and no-link cases.

### Key Entities

- **Release**: unchanged in meaning. Gains zero or more Listen links.
- **Listen link**: an http or https address to a free-streaming copy of a Release on one service,
  taken from MusicBrainz or, for Deezer, from the Release's Deezer entry. A Release has at most one
  per service, and none when neither source gives one.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: At least 75% of Releases from 2025 or later that have a free-streaming link at
  MusicBrainz show a Listen link on their card. (The live sample found 80% had one.)
- **SC-002**: No card shows two Listen links for the same service.
- **SC-003**: On a card, the MusicBrainz link is visibly smaller or quieter than the Listen links, and
  Deezer appears at most once.
- **SC-004**: A full Refresh makes no more MusicBrainz requests per artist than before the change,
  within the existing daily budget.

## Assumptions

- The plugin reads track lists only for Releases that match a library album, so listed Missing
  Releases have none. The links therefore come from the artist's release list the plugin already
  pages through, which MusicBrainz can return with links included at no extra request. The plan
  confirms the request cost against the MusicBrainz rate budget.
- The daily Refresh already re-reads every followed artist's release list, so Listen links appear for
  an artist the first time the Refresh reaches it after the upgrade, within the existing daily
  request budget. A budget that runs out resumes the next day, as today.
- The card names each link by its service (Spotify, Deezer, Bandcamp, SoundCloud, YouTube; any other
  by host name).
- Covers are unchanged: they keep coming from Deezer first and the Cover Art Archive second.
- Bandcamp as a source stays out of scope, as before.
