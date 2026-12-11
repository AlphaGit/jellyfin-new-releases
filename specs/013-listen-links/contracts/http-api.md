# Contract: release list

`GET Plugins/NewReleases/Releases` (and the Want it and Archive views of it). Route, status codes and
camelCase naming are unchanged ([docs/http-surface.md](../../../docs/http-surface.md)).

## Added field

Each `items[]` object gains:

```json
"listen": [
  { "service": "Bandcamp", "url": "https://artist.bandcamp.com/album/x" },
  { "service": "Deezer",   "url": "https://www.deezer.com/album/123" },
  { "service": "Spotify",  "url": "https://open.spotify.com/album/abc" }
]
```

- At most one object per `service`, in the order Bandcamp, Deezer, Spotify, SoundCloud, YouTube, then
  other services by host name.
- `url` is always `http` or `https`.
- `[]` when the Release has no free-streaming link and no Deezer entry. The field is always present.

## Unchanged

`sources`, `covers` and every other field keep their shape and values. The page reads `sources` for the
small MusicBrainz link and ignores its Deezer element.
