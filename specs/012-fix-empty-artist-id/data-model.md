# Data Model: Fix library artists stored with an empty Jellyfin id

No schema change and no migration.

- `library_artist.jellyfin_id` keeps its meaning: the Jellyfin artist item of the library artist.
  After a Refresh it is never the all-zero id on a library where every album artist has an item.
- `library_artist.artist_key` is unchanged for every existing row. New rows for the second and later
  items of one artist use the key `<base key>#<jellyfin id>`.
- `unfollowed_artist`, `decision` and all release tables are untouched.
