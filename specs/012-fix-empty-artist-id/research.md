# Research: Fix library artists stored with an empty Jellyfin id

## R1. Healing stored rows

**Decision**: no repair step. `ArtistRepository.UpsertAsync` upserts on `artist_key` and sets
`jellyfin_id = excluded.jellyfin_id`, so the first scan after the upgrade rewrites the id of every
stored artist whose key is unchanged. Releases, decisions and `unfollowed_artist` are keyed by
`artist_key` or `library_artist.id`, which stay.

**Rationale**: verified on the user's server: 955 stored ids all exist in Jellyfin, and the 20 empty
rows have artist items under a slightly different name.

**Alternatives**: a one-off migration or admin repair action. Rejected: the next Refresh does it.

## R2. Matching

**Decision**: three passes in order, stopping at the first that finds any item:
`TitleNormalizer.NormalizeName` equality, then equality after keeping only letters and digits
(accents removed, lower case), then, only if both found nothing, the album artist's MusicBrainz id
(the lowest Jellyfin id of the items carrying it). The scan builds the three
indexes once per run. The artist key and the stored MusicBrainz id are taken as before this feature
(the exact-name item, else the albums); the passes decide the Jellyfin id only.

**Found on the server (0.5.1, 0.5.2)**: an id pass first split 54 unrelated items that share a
collaboration's id (for example "Epica" next to "Epica & Therion"), and taking the key from a looser
match moved stored decisions to a new key. Hence the order and the key rule above.

**Rationale**: checked against the server's 1518 artist items: the name pass fixes 17 of the 20
affected artists and the letters-and-digits pass the other 3. Doing it only as a fallback keeps a
good strict match from being overridden. The loose fold never builds a key.

**Alternatives**: one loose pass only (more false matches, no gain); fuzzy distance (rejected in the
spec).

## R3. Several fitting items

**Decision**: when several items fit, use the one with the lowest Jellyfin id. One library artist, key
unchanged.

**Rationale**: 8 artists on the server have two items with one name. Splitting them (the first design)
listed each artist's Releases twice, doubled the source queries and let Unfollow act on one copy only.
The lowest id is the same on every scan, so the stored id does not flip.

**Alternatives**: split into one library artist per item with a key built from the Jellyfin id (tried in
0.5.2, reversed); the first item the query returns (its order can change between scans).

## R4. Merge step in the scan

The scan merges entries that share a key. Two different album-artist names that fit the same item
(t.A.T.u and t.A.T.u.) have different keys (one MBID, one name key) and stay two library artists pointing
at one item.
