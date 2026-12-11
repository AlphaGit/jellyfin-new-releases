# Data model: Listen links

## Migration 006

```sql
ALTER TABLE source_entry ADD COLUMN listen_links TEXT NOT NULL DEFAULT '[]';
UPDATE source_entry SET listen_links = json_array(url)
 WHERE source = 'deezer' AND (url LIKE 'https://%' OR url LIKE 'http://%');
```

- `source_entry.listen_links`: JSON array of `http`/`https` address strings, on every entry.
- Deezer entries: filled by the migration with the entry's own `url`, and by `DeezerSource` after.
- MusicBrainz entries: `[]` after the migration. The first Refresh that reaches each artist fills
  them (spec assumption).
- No index, no other table. Only `deezer` rows are rewritten, and only this column. A fresh database
  ends at version 6; the schema test moves from 5 to 6.

## Records

- `CatalogueItem.ListenUrls` (`IReadOnlyList<string>`, default `[]`): addresses from the source (a
  MusicBrainz release's free-streaming links; a Deezer album's own `link`).
- `SourceLink.ListenUrls` (`IReadOnlyList<string>`, default `[]`): the stored array, read with the
  other entry fields.
- `ListenLink(string Service, string Url)`: output of `ListenLinks.Build`.

## Rules

- Written: `UpsertFromSourceAsync` unions on `last_seen_run_id = @runId`, replaces otherwise (R3).
- Pruned with the entry: a dropped entry takes its links with it.
- Read: `ListAsync` adds `'listenLinks', json(s.listen_links)` to each source object.
