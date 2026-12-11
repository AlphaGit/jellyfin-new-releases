# Implementation Plan: Listen links on release cards

**Branch**: `013-listen-links` | **Date**: 2026-12-11 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/013-listen-links/spec.md`

## Summary

MusicBrainz already returns, on the artist release list the plugin pages through, the links
editors attach to each release. Asking for them adds one word to the request (`+url-rels`) and no
request at all. The plugin keeps the `free streaming` ones on the MusicBrainz source entry, merges
them, with each Deezer entry's own address kept in the same structure, and sends them to the page as
`listen`. The page shows them as one row of links, with a small MusicBrainz link at its end. Deezer
stays a source.

1. **Capture** (R1, R2): `MusicBrainzSource` adds `url-rels` to the catalogue request and keeps, per
   release group, the http/https `free streaming` addresses of all its releases on the page.
2. **Store** (R3, R5): migration 006 adds `source_entry.listen_links` (JSON array, default `[]`) and
   fills it for every existing Deezer entry with its own address, so Deezer Listen links exist the
   moment the plugin upgrades. `DeezerSource` writes the same value from then on. MusicBrainz entries
   start empty; the next Refresh fills them. A release group's links are unioned across the pages of
   one run, and replaced on its first sight in the next run.
3. **Build** (R4): a pure function turns the MusicBrainz addresses and the Deezer addresses into at
   most one named link per service, in the fixed order. It runs in the controller.
4. **Show** (R6): `ReleaseDto` gains `listen`. `Sources` stays. The page renders `listen` first and a
   small MusicBrainz link after it, under the contrast and underline rules spec 007 pinned.

## Technical Context

**Language/Version**: C# on `net10.0`; plain JavaScript in the embedded page.

**Primary Dependencies**: `Jellyfin.*` 12.0.0. **No new dependency.**

**Storage**: SQLite. One migration, `006_listen_links.sql`: one `ALTER TABLE ADD COLUMN` and one
`UPDATE` that fills it for Deezer entries ([data-model.md](./data-model.md)).

**Testing**: xunit + NSubstitute for the source, repository, controller and builder; the existing
`node --test` suite in `tests/web/` for the page. Recorded MusicBrainz responses in
`tests/fixtures/musicbrainz/`, scrubbed. No network.

**Target Platform**: Jellyfin 12.0.x server and its web client.

**Project Type**: Jellyfin plugin.

**Performance Goals**: no extra request. A catalogue page grows by about 60% in bytes (measured: 34
releases, 51 KB to 83 KB), far under the 10 MiB response cap.

**Constraints**: constitution V (budget, no new data leaves the server); `docs/http-surface.md`
(camelCase body); spec 007 stylesheet tests (contrast, underline, no dimming).

**Scale/Scope**: about 1,000 artists, about 50,000 releases; each release group has a handful of
links at most.

## Constitution Check

- **I Spec-driven**: this spec exists and was grilled. Pass.
- **III Hermetic tests**: fixtures only, no network. Pass.
- **IV Jellyfin compatibility**: no new host API. Pass.
- **V Respectful sources and privacy**: same requests, same artist ids; no data beyond what leaves
  today. The addresses are stored and opened by the viewer's click, never loaded by the page, so the
  third-party asset rule is untouched. Only `http`/`https` addresses are kept. Pass.
- **VI Simplicity**: one column, one pure function, one DTO field, no setting, no new endpoint,
  no new dependency. Pass.

No deviation, so no Complexity Tracking.

## Project Structure

```text
specs/013-listen-links/
├── plan.md  research.md  data-model.md  quickstart.md
├── contracts/http-api.md
└── tasks.md (later)

src/Jellyfin.Plugin.NewReleases/Sources/MusicBrainzSource.cs        # url-rels, collect links
src/Jellyfin.Plugin.NewReleases/Sources/DeezerSource.cs             # its own address as ListenUrls
src/Jellyfin.Plugin.NewReleases/Model/SourceRecords.cs              # CatalogueItem.ListenUrls
src/Jellyfin.Plugin.NewReleases/Model/StoredRecords.cs              # SourceLink.ListenUrls
src/Jellyfin.Plugin.NewReleases/Storage/Migrations/006_listen_links.sql
src/Jellyfin.Plugin.NewReleases/Storage/ReleaseRepository.cs        # write, merge, read
src/Jellyfin.Plugin.NewReleases/Matching/ListenLinks.cs             # new: service, order, dedupe
src/Jellyfin.Plugin.NewReleases/Api/Dtos.cs  Api/ReleasesController.cs
src/Jellyfin.Plugin.NewReleases/Web/user-view.html                  # row + styles
tests/...                                                           # see quickstart.md
```

**Structure Decision**: edit in place. `ListenLinks` is a static class beside `TitleNormalizer`
because it is pure and has no state, like it. The stylesheet stays inline in `user-view.html`.
