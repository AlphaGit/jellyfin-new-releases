---
description: "Task list for 012-fix-empty-artist-id"
---

# Tasks: Fix library artists stored with an empty Jellyfin id

**Input**: Design documents from `/specs/012-fix-empty-artist-id/`

**Prerequisites**: [plan.md](./plan.md), [spec.md](./spec.md), [research.md](./research.md),
[data-model.md](./data-model.md), [contracts/](./contracts/), [quickstart.md](./quickstart.md)

**Tests**: Included. The suite is the gate (constitution III). No live network call.

**Organization**: No setup or foundational phase: only `LibraryScanner` changes. US1 and US2 touch
different files and can run in parallel.

## Format: `[ID] [P?] [Story] Description`

## Commands

```bash
PATH=/opt/homebrew/opt/dotnet/bin:$PATH dotnet test --configuration Release --filter "FullyQualifiedName~{Class}"
PATH=/opt/homebrew/opt/dotnet/bin:$PATH dotnet build --configuration Release && dotnet test
```

## Phase 1: User Story 1 - The artist link works for every artist (P1)

**Goal**: the scan finds the right Jellyfin artist item, and keeps every fitting item as its own
library artist.

**Independent Test**: scan a library with "Alex Ubago" / "Álex Ubago" and check the stored id.

- [X] T001 [P] [US1] In `tests/Jellyfin.Plugin.NewReleases.Tests/Library/LibraryScannerTests.cs` add
  cases: accent, look-alike hyphen, `&` against comma, `J.Rabbit`, an id used only when no name fits,
  several items sharing a collaboration's id (the name-fitting one is used, nothing extra), two items with
  one name (one library artist, the lowest id, the old key), two album-artist names fitting one item, and
  a looser name match that leaves the key and MusicBrainz id unchanged.
- [X] T002 [US1] In `src/Jellyfin.Plugin.NewReleases/Library/LibraryScanner.cs` build three indexes of the artist items
  (normalizer name, letters and digits, MusicBrainz id). Per album-artist group use the first pass that
  finds items, take the lowest Jellyfin id, and keep the key and MusicBrainz id by their old rule (R2, R3).

**Checkpoint**: `dotnet test --filter FullyQualifiedName~LibraryScannerTests` is green.

## Phase 2: User Story 2 - Existing artists heal on the next refresh (P1)

**Goal**: a stored row with the empty id gets the right id on the next scan and keeps everything else.

**Independent Test**: store an artist with the empty id plus a Release, a decision and an Unfollow;
upsert it again with a real id; compare.

- [X] T003 [P] [US2] In `tests/Jellyfin.Plugin.NewReleases.Tests/Storage/ArtistRepositoryTests.cs` add
  a test: upsert a key with `Guid.Empty`, add a Release, a decision and an Unfollow for that key, upsert
  the same key with a real id. Assert the id is the real one, the row id is the same, and the Release,
  the decision and the Unfollow row are unchanged (FR-004, FR-005). It should pass with no code change;
  it pins R1.

**Checkpoint**: the test passes.

## Phase 3: Polish

- [X] T004 Run `dotnet build --configuration Release && dotnet test` and `node --test tests/web/*.test.js`;
  both are green.
- [X] T005 Add a `CHANGELOG.md` entry for the fix (artist link and Unfollow on artists with accents or
  look-alike punctuation), in the format the file already uses.

## Dependencies

- T002 needs T001. T003 is independent. T004 and T005 come last.
