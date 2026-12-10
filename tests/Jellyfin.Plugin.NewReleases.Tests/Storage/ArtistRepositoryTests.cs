using Jellyfin.Plugin.NewReleases.Library;
using Jellyfin.Plugin.NewReleases.Model;
using Jellyfin.Plugin.NewReleases.Tests.Support;
using Xunit;

namespace Jellyfin.Plugin.NewReleases.Tests.Storage;

public sealed class ArtistRepositoryTests : IAsyncLifetime
{
    private static readonly Guid LibraryA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid LibraryB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    private TestDatabase _db = null!;

    public async Task InitializeAsync() => _db = await TestDatabase.CreateAsync();

    public async Task DisposeAsync() => await _db.DisposeAsync();

    internal static LibraryArtistSnapshot Artist(string key, string name, string? mbid = null, int albums = 1, params Guid[] libraries)
        => new(
            key,
            Guid.NewGuid(),
            name,
            mbid,
            libraries.Length == 0 ? [LibraryA] : libraries,
            Enumerable.Range(1, albums).Select(i => new LibraryAlbumSnapshot(Guid.NewGuid(), $"Album {i}", $"album {i}", null, null, [])).ToArray());

    /// <summary>Spec 012 FR-004, FR-005: a later scan that finds the real Jellyfin id rewrites the id and keeps the row, its Releases and its Unfollow.</summary>
    [Fact]
    public async Task UpsertAsync_ARealJellyfinIdReplacesTheEmptyOne_AndKeepsTheRowTheReleasesAndTheUnfollow()
    {
        var empty = Artist("name:alex ubago", "Alex Ubago") with { JellyfinId = Guid.Empty };
        var id = await _db.Artists.UpsertAsync(empty, CancellationToken.None);
        await _db.Releases.UpsertFromSourceAsync(id, "musicbrainz", new CatalogueItem("rg-1", "Sirope", "https://musicbrainz.org/release-group/x", ReleaseType.Album, [], "2013-01-01"), 1, DateTimeOffset.UnixEpoch, CancellationToken.None);
        await _db.Unfollowed.SetAsync(empty.ArtistKey, Guid.NewGuid(), DateTimeOffset.UnixEpoch, CancellationToken.None);
        var real = Guid.NewGuid();

        var again = await _db.Artists.UpsertAsync(empty with { JellyfinId = real }, CancellationToken.None);

        Assert.Equal(id, again);
        Assert.Equal(real.ToString("D"), await _db.ScalarAsync<string>("SELECT jellyfin_id FROM library_artist"));
        Assert.Equal(1L, await _db.ScalarAsync<long>("SELECT count(*) FROM release"));
        Assert.Equal([empty.ArtistKey], await _db.Unfollowed.GetKeysAsync(CancellationToken.None));
    }

    [Fact]
    public async Task UpsertAsync_SameKeyKeepsIdAndUpdatesFields()
    {
        var first = await _db.Artists.UpsertAsync(Artist("name:daft punk", "Daft Punk", albums: 1), CancellationToken.None);

        var second = await _db.Artists.UpsertAsync(
            Artist("name:daft punk", "DAFT PUNK", mbid: "056e4f3e-d505-4dad-8ec1-d04f521cbb56", albums: 3, LibraryA, LibraryB), CancellationToken.None);

        Assert.Equal(first, second);
        var stored = Assert.Single(await _db.Artists.GetAllAsync(CancellationToken.None));
        Assert.Equal("DAFT PUNK", stored.Name);
        Assert.Equal("056e4f3e-d505-4dad-8ec1-d04f521cbb56", stored.Mbid);
        Assert.Equal([LibraryA, LibraryB], stored.LibraryIds);
        Assert.Equal(3, stored.AlbumCount);
    }

    [Fact]
    public async Task DeleteMissingAsync_RemovesArtistsAbsentFromTheSnapshotWithTheirRows()
    {
        var keep = await _db.Artists.UpsertAsync(Artist("name:keep", "Keep"), CancellationToken.None);
        var gone = await _db.Artists.UpsertAsync(Artist("name:gone", "Gone"), CancellationToken.None);
        foreach (var id in new[] { keep, gone })
        {
            await _db.ExecuteAsync($"""
                INSERT INTO artist_source (library_artist_id, source, status) VALUES ({id}, 'musicbrainz', 'Pending');
                INSERT INTO release (id, library_artist_id, normalized_title, title, canonical_source, canonical_source_id, primary_type, secondary_types, first_seen_at, last_seen_at, ownership_state)
                    VALUES ({id * 100}, {id}, 'x', 'X', 'musicbrainz', 'rg-{id}', 'Album', '[]', '2026-01-01T00:00:00Z', '2026-01-01T00:00:00Z', 'Missing');
                INSERT INTO source_entry (release_id, source, source_release_id, url, source_title, last_seen_run_id) VALUES ({id * 100}, 'musicbrainz', 'rg-{id}', 'https://musicbrainz.org/release-group/rg-{id}', 'X', 1);
                INSERT INTO edition (release_id, source, source_edition_id, title, status, tracks, fetched_at) VALUES ({id * 100}, 'musicbrainz', 'rel-{id}', 'X', 'Official', '[]', '2026-01-01T00:00:00Z');
                """);
        }

        await _db.Artists.DeleteMissingAsync(["name:keep"], CancellationToken.None);

        Assert.Equal("Keep", Assert.Single(await _db.Artists.GetAllAsync(CancellationToken.None)).Name);
        foreach (var table in new[] { "artist_source", "release", "source_entry", "edition" })
        {
            Assert.Equal(1L, await _db.ScalarAsync<long>($"SELECT COUNT(*) FROM {table}"));
        }
    }

    [Fact]
    public async Task GetRotationAsync_NeverRefreshedFirstThenOldestThenName()
    {
        var old = await _db.Artists.UpsertAsync(Artist("name:old", "Old"), CancellationToken.None);
        var recent = await _db.Artists.UpsertAsync(Artist("name:recent", "Recent"), CancellationToken.None);
        await _db.Artists.UpsertAsync(Artist("name:zed never", "Zed Never"), CancellationToken.None);
        await _db.Artists.UpsertAsync(Artist("name:amy never", "Amy Never"), CancellationToken.None);
        await _db.ExecuteAsync($"UPDATE library_artist SET last_refreshed_at = '2026-01-01T00:00:00Z' WHERE id = {old}; UPDATE library_artist SET last_refreshed_at = '2026-06-01T00:00:00Z' WHERE id = {recent};");

        var rotation = await _db.Artists.GetRotationAsync(CancellationToken.None);

        Assert.Equal(["Amy Never", "Zed Never", "Old", "Recent"], rotation.Select(a => a.Name));
    }

    [Fact]
    public async Task ArtistSource_UpsertStoresMatchAndOutcome_CompleteResetsOffset()
    {
        var now = new DateTimeOffset(2026, 9, 6, 3, 0, 0, TimeSpan.Zero);
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);

        await _db.Artists.SetMatchAsync(id, "musicbrainz", ArtistMatch.Matched("mbid-1"), CancellationToken.None);
        await _db.Artists.SetFetchOutcomeAsync(id, "musicbrainz", FetchOutcome.Partial, resumeOffset: 100, error: null, now, CancellationToken.None);
        var partial = await _db.Artists.GetSourceStateAsync(id, "musicbrainz", CancellationToken.None);

        Assert.Equal(new ArtistSourceState(id, "musicbrainz", MatchStatus.Matched, "mbid-1", null, 100, FetchOutcome.Partial, null, null), partial);

        await _db.Artists.SetMatchAsync(id, "musicbrainz", ArtistMatch.Unmatched("no result"), CancellationToken.None);
        await _db.Artists.SetFetchOutcomeAsync(id, "musicbrainz", FetchOutcome.Complete, resumeOffset: 100, error: null, now, CancellationToken.None);
        var complete = await _db.Artists.GetSourceStateAsync(id, "musicbrainz", CancellationToken.None);

        Assert.Equal(new ArtistSourceState(id, "musicbrainz", MatchStatus.Unmatched, null, "no result", 0, FetchOutcome.Complete, now, null), complete);
    }

    [Fact]
    public async Task GetCountsAsync_ReportsTotalsMatchedPerSourceAndUnmatchedReasons()
    {
        var both = Artist("name:both", "Both");
        var mbOnly = Artist("name:mb only", "MB Only");
        var neither = Artist("name:neither", "Neither");
        var bothId = await _db.Artists.UpsertAsync(both, CancellationToken.None);
        var mbOnlyId = await _db.Artists.UpsertAsync(mbOnly, CancellationToken.None);
        var neitherId = await _db.Artists.UpsertAsync(neither, CancellationToken.None);
        await _db.Artists.SetMatchAsync(bothId, "musicbrainz", ArtistMatch.Matched("mb-1"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(bothId, "deezer", ArtistMatch.Matched("dz-1"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(mbOnlyId, "musicbrainz", ArtistMatch.Matched("mb-2"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(mbOnlyId, "deezer", ArtistMatch.Unmatched("no corroborating album"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(neitherId, "musicbrainz", ArtistMatch.Unmatched("ambiguous (score 90 vs 85)"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(neitherId, "deezer", ArtistMatch.Unmatched("no result"), CancellationToken.None);

        var counts = await _db.Artists.GetCountsAsync(["musicbrainz", "deezer"], CancellationToken.None);

        Assert.Equal(3, counts.LibraryArtists);
        Assert.Equal(2, counts.MatchedBySource["musicbrainz"]);
        Assert.Equal(1, counts.MatchedBySource["deezer"]);
        // Records holding lists compare by reference; flatten to (artist, source, status, reason) rows.
        // 008 FR-002: a listed artist carries every enabled source, its matches included, each with its own reason.
        Assert.Equal(
            [
                (mbOnly.JellyfinId, "MB Only", "musicbrainz", MatchStatus.Matched, (string?)null),
                (mbOnly.JellyfinId, "MB Only", "deezer", MatchStatus.Unmatched, "no corroborating album"),
                (neither.JellyfinId, "Neither", "musicbrainz", MatchStatus.Unmatched, "ambiguous (score 90 vs 85)"),
                (neither.JellyfinId, "Neither", "deezer", MatchStatus.Unmatched, "no result"),
            ],
            counts.Unmatched.SelectMany(u => u.Sources.Select(s => (u.JellyfinId, u.Name, s.Source, s.Status, s.Reason))));
    }

    /// <summary>008 FR-002: a listed artist carries every enabled source, in the order the caller gives them.</summary>
    [Fact]
    public async Task GetCountsAsync_AListedArtistHasOneEntryPerEnabledSource_InTheOrderGiven()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "musicbrainz", ArtistMatch.Matched("mb-1"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "deezer", ArtistMatch.Unmatched("no result"), CancellationToken.None);

        var counts = await _db.Artists.GetCountsAsync(["deezer", "musicbrainz"], CancellationToken.None);

        Assert.Equal(
            [("deezer", MatchStatus.Unmatched), ("musicbrainz", MatchStatus.Matched)],
            Assert.Single(counts.Unmatched).Sources.Select(s => (s.Source, s.Status)));
    }

    /// <summary>008 FR-002: an enabled source that never ran for the artist is still listed, as not checked (Pending).</summary>
    [Fact]
    public async Task GetCountsAsync_AnEnabledSourceWithNoRow_IsListedAsPending()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "musicbrainz", ArtistMatch.Unmatched("no result"), CancellationToken.None);

        var counts = await _db.Artists.GetCountsAsync(["musicbrainz", "deezer"], CancellationToken.None);

        Assert.Equal(
            [("musicbrainz", MatchStatus.Unmatched), ("deezer", MatchStatus.Pending)],
            Assert.Single(counts.Unmatched).Sources.Select(s => (s.Source, s.Status)));
    }

    /// <summary>008 FR-002: a source whose stored state is still Pending reads as not checked, like one with no row.</summary>
    [Fact]
    public async Task GetCountsAsync_AnEnabledSourceWithAPendingRow_IsListedAsPending()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "musicbrainz", ArtistMatch.Unmatched("no result"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "deezer", new ArtistMatch(MatchStatus.Pending, null, null), CancellationToken.None);

        var counts = await _db.Artists.GetCountsAsync(["musicbrainz", "deezer"], CancellationToken.None);

        Assert.Equal(MatchStatus.Pending, Assert.Single(counts.Unmatched).Sources.Single(s => s.Source == "deezer").Status);
    }

    /// <summary>008: only an Unmatched entry has a reason; a match and a source not checked have none.</summary>
    [Fact]
    public async Task GetCountsAsync_MatchedAndNotCheckedEntries_HaveNoReason()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "musicbrainz", ArtistMatch.Matched("mb-1"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "deezer", ArtistMatch.Unmatched("no result"), CancellationToken.None);

        var counts = await _db.Artists.GetCountsAsync(["musicbrainz", "deezer", "other"], CancellationToken.None);

        Assert.Equal(
            [("musicbrainz", null), ("deezer", "no result"), ("other", null)],
            Assert.Single(counts.Unmatched).Sources.Select(s => (s.Source, s.Reason)));
    }

    /// <summary>008 FR-014: an artist is listed only for a failure at a source that is switched on.</summary>
    [Fact]
    public async Task GetCountsAsync_AnArtistUnmatchedOnlyAtADisabledSource_IsNotListed()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "musicbrainz", ArtistMatch.Matched("mb-1"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "deezer", ArtistMatch.Unmatched("no result"), CancellationToken.None);

        var counts = await _db.Artists.GetCountsAsync(["musicbrainz"], CancellationToken.None);

        Assert.Empty(counts.Unmatched);
    }

    /// <summary>008 FR-014: hiding a disabled source keeps its stored result, so enabling it again lists the artist as before.</summary>
    [Fact]
    public async Task GetCountsAsync_ADisabledSourcesResultIsKept_AndListsAgainOnceEnabled()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "deezer", ArtistMatch.Unmatched("no result"), CancellationToken.None);
        await _db.Artists.GetCountsAsync(["musicbrainz"], CancellationToken.None); // read while Deezer is off (U30 pins what that hides)

        var counts = await _db.Artists.GetCountsAsync(["musicbrainz", "deezer"], CancellationToken.None);

        Assert.Equal("no result", Assert.Single(counts.Unmatched).Sources.Single(s => s.Source == "deezer").Reason);
    }

    /// <summary>008 FR-015: a failed match's candidates and counts are stored with it and read back unchanged.</summary>
    [Fact]
    public async Task GetCountsAsync_ReadsBackTheDetailStoredWithAnUnmatchedResult()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);
        var detail = new MatchDetail([new MatchCandidate("Nirvana", 100, "mbid-1"), new MatchCandidate("Nirvana (UK)")], 2, 37);
        await _db.Artists.SetMatchAsync(id, "deezer", ArtistMatch.Unmatched("no corroborating album", detail), CancellationToken.None);

        var read = Assert.Single(Assert.Single((await _db.Artists.GetCountsAsync(["deezer"], CancellationToken.None)).Unmatched).Sources).Detail;

        Assert.Equal(detail.Candidates, read?.Candidates ?? []);
        Assert.Equal((2, 37), (read?.ExactNameCount, read?.AlbumsCompared));
    }

    /// <summary>008 data-model: a match replaces the failed attempt, its detail included.</summary>
    [Fact]
    public async Task SetMatchAsync_AMatchAfterAFailedAttempt_LeavesNoDetail()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "deezer", ArtistMatch.Unmatched("no result", new MatchDetail([new MatchCandidate("B")])), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "deezer", ArtistMatch.Matched("27"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "musicbrainz", ArtistMatch.Unmatched("no result"), CancellationToken.None);

        var deezer = Assert.Single((await _db.Artists.GetCountsAsync(["musicbrainz", "deezer"], CancellationToken.None)).Unmatched).Sources.Single(s => s.Source == "deezer");

        Assert.Null(deezer.Detail);
    }

    /// <summary>008 edge case: a result written without detail, as every release before 008 wrote it, reads back with none.</summary>
    [Fact]
    public async Task GetCountsAsync_AResultWrittenWithoutDetail_ReadsBackWithNone()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "musicbrainz", ArtistMatch.Unmatched("low score (70)"), CancellationToken.None);

        Assert.Null(Assert.Single(Assert.Single((await _db.Artists.GetCountsAsync(["musicbrainz"], CancellationToken.None)).Unmatched).Sources).Detail);
    }

    private static readonly HashSet<string> BothSources = ["musicbrainz", "deezer"];

    private async Task CompleteFetchAsync(long artistId, string source, DateTimeOffset at)
        => await _db.Artists.SetFetchOutcomeAsync(artistId, source, FetchOutcome.Complete, 0, null, at, CancellationToken.None);

    // Every combination of where the newer fetch sits by source name ("deezer" sorts first) and by
    // write order, so neither order can stand in for the newest instant.
    [Theory]
    [InlineData("deezer", true)]
    [InlineData("deezer", false)]
    [InlineData("musicbrainz", true)]
    [InlineData("musicbrainz", false)]
    public async Task GetReleasesLastCheckedAtAsync_IsTheNewestCompletedFetchAcrossArtists_WhateverItsSourceOrWriteOrder(string newerSource, bool newerWrittenFirst)
    {
        var older = new DateTimeOffset(2026, 9, 1, 3, 0, 0, TimeSpan.Zero);
        var newer = new DateTimeOffset(2026, 9, 6, 3, 0, 0, TimeSpan.Zero);
        var olderSource = newerSource == "deezer" ? "musicbrainz" : "deezer";
        var one = await _db.Artists.UpsertAsync(Artist("name:one", "One"), CancellationToken.None);
        var two = await _db.Artists.UpsertAsync(Artist("name:two", "Two"), CancellationToken.None);
        await CompleteFetchAsync(two, newerWrittenFirst ? newerSource : olderSource, newerWrittenFirst ? newer : older);
        await CompleteFetchAsync(one, newerWrittenFirst ? olderSource : newerSource, newerWrittenFirst ? older : newer);

        Assert.Equal(newer, await _db.Artists.GetReleasesLastCheckedAtAsync(BothSources, CancellationToken.None));
    }

    [Fact]
    public async Task GetReleasesLastCheckedAtAsync_IgnoresASourceThatIsNotEnabled_EvenWhenItIsTheNewest()
    {
        var older = new DateTimeOffset(2026, 9, 1, 3, 0, 0, TimeSpan.Zero);
        var newer = new DateTimeOffset(2026, 9, 6, 3, 0, 0, TimeSpan.Zero);
        var id = await _db.Artists.UpsertAsync(Artist("name:one", "One"), CancellationToken.None);
        await CompleteFetchAsync(id, "musicbrainz", older);
        await CompleteFetchAsync(id, "deezer", newer);

        Assert.Equal(older, await _db.Artists.GetReleasesLastCheckedAtAsync(new HashSet<string> { "musicbrainz" }, CancellationToken.None));
    }

    [Fact]
    public async Task GetReleasesLastCheckedAtAsync_WithNoEnabledSource_IsNothing()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:one", "One"), CancellationToken.None);
        await CompleteFetchAsync(id, "musicbrainz", new DateTimeOffset(2026, 9, 6, 3, 0, 0, TimeSpan.Zero));

        Assert.Null(await _db.Artists.GetReleasesLastCheckedAtAsync(new HashSet<string>(), CancellationToken.None));
    }

    [Fact]
    public async Task GetReleasesLastCheckedAtAsync_WithNoFetchEverCompleted_IsNothing()
    {
        var id = await _db.Artists.UpsertAsync(Artist("name:one", "One"), CancellationToken.None);
        await _db.Artists.SetMatchAsync(id, "musicbrainz", ArtistMatch.Matched("mbid-1"), CancellationToken.None);

        Assert.Null(await _db.Artists.GetReleasesLastCheckedAtAsync(BothSources, CancellationToken.None));
    }

    [Theory]
    [InlineData(FetchOutcome.Partial)]
    [InlineData(FetchOutcome.Failed)]
    public async Task GetReleasesLastCheckedAtAsync_AnOutcomeOtherThanComplete_LeavesTheValueWhereTheLastCompleteLeftIt(FetchOutcome later)
    {
        var completed = new DateTimeOffset(2026, 9, 1, 3, 0, 0, TimeSpan.Zero);
        var afterwards = new DateTimeOffset(2026, 9, 6, 3, 0, 0, TimeSpan.Zero);
        var id = await _db.Artists.UpsertAsync(Artist("name:one", "One"), CancellationToken.None);
        await CompleteFetchAsync(id, "musicbrainz", completed);

        await _db.Artists.SetFetchOutcomeAsync(id, "musicbrainz", later, 100, "boom", afterwards, CancellationToken.None);

        Assert.Equal(completed, await _db.Artists.GetReleasesLastCheckedAtAsync(BothSources, CancellationToken.None));
    }

    [Fact]
    public async Task BeginPassAsync_KeepsTheStartingRunAcrossPartialOutcomes_ForgetsItOnComplete()
    {
        var now = new DateTimeOffset(2026, 9, 6, 3, 0, 0, TimeSpan.Zero);
        var id = await _db.Artists.UpsertAsync(Artist("name:a", "A"), CancellationToken.None);

        Assert.Equal(1L, await _db.Artists.BeginPassAsync(id, "musicbrainz", runId: 1, CancellationToken.None));
        await _db.Artists.SetFetchOutcomeAsync(id, "musicbrainz", FetchOutcome.Partial, 100, null, now, CancellationToken.None);
        Assert.Equal(1L, await _db.Artists.BeginPassAsync(id, "musicbrainz", runId: 2, CancellationToken.None));

        await _db.Artists.SetFetchOutcomeAsync(id, "musicbrainz", FetchOutcome.Complete, 0, null, now, CancellationToken.None);

        Assert.Equal(3L, await _db.Artists.BeginPassAsync(id, "musicbrainz", runId: 3, CancellationToken.None));
    }
}
