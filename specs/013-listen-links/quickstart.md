# Quickstart: validating Listen links

## Automated

```bash
PATH=/opt/homebrew/opt/dotnet/bin:$PATH dotnet build --configuration Release && dotnet test
node --test tests/web/
```

Expected: both green. New or changed coverage:

- `MusicBrainzSourceTests`: the request URL carries `url-rels`; a fixture with free-streaming, paid
  streaming, a non-http address and no links yields the right `ListenUrls`; two releases of one group
  on one page union their links.
- `ListenLinksTests`: order, one per service, Deezer entry wins, unknown host named by host, rejected
  schemes.
- `DeezerSourceTests`: a catalogue item carries its `link` as `ListenUrls`, and nothing when the link
  is not an http or https address.
- `ReleaseRepositoryTests`: union within a run, replace in the next run, links read back with the
  entry; migration 006 on a version-5 database keeps every row, fills every Deezer entry's
  `listen_links` with its own address and leaves MusicBrainz entries at `[]`.
- `ReleasesControllerTests` and `ResponseNamingTests`: `listen` present, camelCase.
- `tests/web/`: the row shows Listen links then one small MusicBrainz link; a Deezer-only card shows
  its Deezer link and no small link; A13–A18 cover the new link rules.

## Against the real library

1. Copy `newreleases.db` from the server (read-only dump) and run the new migration on the copy.
2. Run one Refresh on a development Jellyfin 12 against a copy of the library.
3. Check: no more MusicBrainz requests per artist than before (`refresh_run`, `source_state.calls_today`);
   at least 75% of 2025-or-later Releases with a MusicBrainz free-streaming link show one.
4. Open the view: cards show links named for their service, Deezer once, a small MusicBrainz link.
