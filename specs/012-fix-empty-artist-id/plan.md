# Implementation Plan: Fix library artists stored with an empty Jellyfin id

**Branch**: `012-fix-empty-artist-id` | **Date**: 2026-12-10 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/012-fix-empty-artist-id/spec.md`

## Summary

Only `LibraryScanner.Scan` changes. It finds the Jellyfin artist item for each album artist with a
better match, and emits one library artist per fitting item. Storage, API, page and Refresh stay as
they are: the upsert already rewrites `jellyfin_id` for an existing key on every scan, so stored rows
heal on the next Refresh (R1).

1. **Match** (R2): for an album artist, find Jellyfin artist items by (a) the existing
   `TitleNormalizer.NormalizeName`, else (b) letters and digits only, else (c) the albums' MusicBrainz
   artist id (one item). The first pass that finds any item wins. The artist key and stored MusicBrainz
   id keep their old rule; the match sets the Jellyfin id only.
2. **Split** (R3): one snapshot per item that fits by name. The lowest Jellyfin id keeps the artist key already
   in use (MBID, else `name:<normalized name>`). Each other item gets that key plus `#` and its
   Jellyfin id.
3. **No match**: unchanged (`Guid.Empty`). Not a planned case (spec Clarifications).

## Technical Context

**Language/Version**: C# on `net10.0`.

**Primary Dependencies**: `Jellyfin.*` 12.0.0. **No new dependency.**

**Storage**: SQLite, unchanged. **No migration** ([data-model.md](./data-model.md)).

**Testing**: xunit + NSubstitute in `tests/.../Library/LibraryScannerTests.cs`. No network.

**Target Platform**: Jellyfin 12.0.x server.

**Project Type**: Jellyfin plugin.

**Performance Goals**: none. The scan builds a name index of artist items once, so matching is
linear in albums, not in albums × artists.

**Constraints**: the artist key must not change for an existing row (FR-005).

**Scale/Scope**: about 1500 artist items, about 1000 library artists.

## Constitution Check

- **I Spec-driven**: this spec exists and was grilled. Pass.
- **III Hermetic tests**: scanner tests use substitutes for the library manager. Pass.
- **IV Jellyfin compatibility**: no new server API. The plugin reads the same artist items. Pass.
- **V Respectful sources**: no source change. Pass.
- **VI Simplicity**: one class changes, no table, no endpoint, no setting. Pass.

## Project Structure

```text
specs/012-fix-empty-artist-id/
├── plan.md  research.md  data-model.md  quickstart.md  contracts/  tasks.md (later)

src/Jellyfin.Plugin.NewReleases/Library/LibraryScanner.cs   # matching and split
src/Jellyfin.Plugin.NewReleases/Matching/TitleNormalizer.cs # unchanged
tests/Jellyfin.Plugin.NewReleases.Tests/Library/LibraryScannerTests.cs
```

**Structure Decision**: edit `LibraryScanner` in place. The "letters and digits only" fold is a
private helper there, not a public normalizer, because it never builds a key (R2).
