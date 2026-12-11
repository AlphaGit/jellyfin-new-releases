using Jellyfin.Plugin.NewReleases.Library;
using Jellyfin.Plugin.NewReleases.Matching;
using Jellyfin.Plugin.NewReleases.Model;
using Jellyfin.Plugin.NewReleases.Sources;
using Jellyfin.Plugin.NewReleases.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.NewReleases.Tests.Sources;

public sealed class DeezerSourceTests : IAsyncLifetime
{
    private const string Search = @"api\.deezer\.com/search/artist\?q=";
    private SourceHarness _h = null!;

    public async Task InitializeAsync() => _h = await SourceHarness.CreateAsync();

    public async Task DisposeAsync() => await _h.DisposeAsync();

    private DeezerSource Source() => new(_h.HttpClient, _h.Clock, NullLogger<DeezerSource>.Instance);

    private const string EmptyPage = "{\"data\":[],\"total\":0}";

    private static LibraryArtistSnapshot Artist(string name, params string[] albumTitles)
        => new("name:" + TitleNormalizer.NormalizeName(name), Guid.NewGuid(), name, null, [],
            albumTitles.Select(t => new LibraryAlbumSnapshot(Guid.NewGuid(), t, TitleNormalizer.NormalizeAlbum(t), null, null, [])).ToArray());

    [Fact]
    public async Task MatchArtistAsync_ExactNameWhoseFirstAlbumsPageContainsALibraryAlbum_IsMatched()
    {
        _h.Fixture(Search, "deezer/search_artist_exact.json");                       // Daft Punk = id 27, plus near-misses
        _h.Fixture(@"api\.deezer\.com/artist/27/albums\?", "deezer/artist_albums_page1.json"); // contains Discovery

        var match = await Source().MatchArtistAsync(Artist("Daft Punk", "Discovery (Deluxe Edition)"), CancellationToken.None);

        Assert.Equal(ArtistMatch.Matched("27"), match);
    }

    [Fact]
    public async Task MatchArtistAsync_ExactNameWithoutACorroboratingAlbum_IsUnmatchedWithReason()
    {
        _h.Fixture(Search, "deezer/search_artist_exact.json"); // exact-name candidates: 27 and 412557421
        _h.Fixture(@"api\.deezer\.com/artist/27/albums\?", "deezer/artist_albums_page1.json");
        _h.Http.OnUrlPattern(@"api\.deezer\.com/artist/412557421/albums\?", System.Net.HttpStatusCode.OK, EmptyPage);

        var match = await Source().MatchArtistAsync(Artist("Daft Punk", "Some Album The Library Made Up"), CancellationToken.None);

        // 008 FR-015 adds the attempt detail, compared in its own test; everything else is the record a bare Unmatched has.
        Assert.Equal(ArtistMatch.Unmatched("no corroborating album") with { Detail = match.Detail }, match);
    }

    [Fact]
    public async Task MatchArtistAsync_TwoExactNameHomonyms_OnlyTheSecondCorroborated_MatchesTheSecond()
    {
        _h.Fixture(Search, "deezer/search_artist_homonyms.json"); // exact "Nirvana": 415 then 278793911
        _h.Http.OnUrlPattern(@"api\.deezer\.com/artist/415/albums\?", System.Net.HttpStatusCode.OK, EmptyPage);
        _h.Http.OnUrlPattern(@"api\.deezer\.com/artist/278793911/albums\?", System.Net.HttpStatusCode.OK,
            "{\"data\":[{\"id\":1,\"title\":\"Nevermind\",\"link\":\"https://www.deezer.com/album/1\",\"record_type\":\"album\",\"release_date\":\"1991-09-24\"}],\"total\":1}");

        var match = await Source().MatchArtistAsync(Artist("Nirvana", "Nevermind"), CancellationToken.None);

        Assert.Equal(ArtistMatch.Matched("278793911"), match);
    }

    [Fact]
    public async Task MatchArtistAsync_NoSearchResults_IsUnmatched()
    {
        _h.Fixture(Search, "deezer/search_artist_empty.json");

        var match = await Source().MatchArtistAsync(Artist("zzqxjv nonexistent artist qqq", "Anything"), CancellationToken.None);

        Assert.Equal(MatchStatus.Unmatched, match.Status);
        Assert.DoesNotContain(_h.RequestedUrls, u => u.Contains("/albums", StringComparison.Ordinal));
    }

    /// <summary>Spec 008 FR-015, FR-016: with no exact name, the first three artists Deezer returned are kept by name, in its order.</summary>
    [Fact]
    public async Task MatchArtistAsync_NoExactName_KeepsTheFirstThreeNamesInResponseOrder()
    {
        _h.Fixture(Search, "deezer/search_artist_exact.json"); // five artists, none named "Daft Punk Live"

        var match = await Source().MatchArtistAsync(Artist("Daft Punk Live", "Anything"), CancellationToken.None);

        Assert.Equal("no result", match.Reason);
        Assert.Equal(
            [new MatchCandidate("Daft Punk"), new MatchCandidate("Daft Punk - Stardust"), new MatchCandidate("Daft Punk")],
            match.Detail?.Candidates ?? []);
    }

    /// <summary>Spec 008 FR-015: a search that found nobody records that, as an empty candidate list.</summary>
    [Fact]
    public async Task MatchArtistAsync_NoSearchResults_RecordsAnEmptyCandidateList()
    {
        _h.Fixture(Search, "deezer/search_artist_empty.json");

        var match = await Source().MatchArtistAsync(Artist("zzqxjv nonexistent artist qqq", "Anything"), CancellationToken.None);

        Assert.Equal("no result", match.Reason);
        Assert.NotNull(match.Detail);
        Assert.Empty(match.Detail.Candidates);
    }

    /// <summary>Spec 008 FR-015: an album check that found nothing in common records how many same-name artists it checked.</summary>
    [Fact]
    public async Task MatchArtistAsync_NoCorroboratingAlbum_RecordsHowManyExactNameArtistsWereChecked()
    {
        _h.Fixture(Search, "deezer/search_artist_homonyms.json"); // exact "Nirvana": 415 then 278793911
        _h.Http.OnUrlPattern(@"api\.deezer\.com/artist/\d+/albums\?", System.Net.HttpStatusCode.OK, EmptyPage);

        var match = await Source().MatchArtistAsync(Artist("Nirvana", "Nevermind"), CancellationToken.None);

        Assert.Equal(("no corroborating album", 2), (match.Reason, match.Detail?.ExactNameCount));
    }

    /// <summary>Spec 008 FR-015: the album check records how many albums it compared, across every same-name artist.</summary>
    [Fact]
    public async Task MatchArtistAsync_NoCorroboratingAlbum_RecordsTheAlbumsComparedAcrossBothArtists()
    {
        _h.Fixture(Search, "deezer/search_artist_homonyms.json"); // exact "Nirvana": 415 then 278793911
        _h.Http.OnUrlPattern(@"api\.deezer\.com/artist/415/albums\?", System.Net.HttpStatusCode.OK,
            SourceJson.Deezer.Albums((1, "Live at Leeds", "album", "1990-01-01"), (2, "Rarities", "album", "1991-01-01")));
        _h.Http.OnUrlPattern(@"api\.deezer\.com/artist/278793911/albums\?", System.Net.HttpStatusCode.OK,
            SourceJson.Deezer.Albums((3, "Bleach", "album", "1989-06-15"), (4, "Incesticide", "album", "1992-12-14"), (5, "In Utero", "album", "1993-09-21")));

        var match = await Source().MatchArtistAsync(Artist("Nirvana", "Nevermind"), CancellationToken.None);

        Assert.Equal(5, match.Detail?.AlbumsCompared);
    }

    /// <summary>Spec 008 FR-015: keeping the detail sends nothing new: the search, then each same-name artist's first album page.</summary>
    [Fact]
    public async Task MatchArtistAsync_NoCorroboratingAlbum_SendsOnlyTheSearchAndEachFirstAlbumPage()
    {
        _h.Fixture(Search, "deezer/search_artist_homonyms.json"); // exact "Nirvana": 415 then 278793911
        _h.Http.OnUrlPattern(@"api\.deezer\.com/artist/\d+(/albums)?\?", System.Net.HttpStatusCode.OK, EmptyPage); // answers any request a change might add

        await Source().MatchArtistAsync(Artist("Nirvana", "Nevermind"), CancellationToken.None);

        Assert.Equal(
            [
                "https://api.deezer.com/search/artist?q=Nirvana&limit=25",
                "https://api.deezer.com/artist/415/albums?index=0&limit=100",
                "https://api.deezer.com/artist/278793911/albums?index=0&limit=100",
            ],
            _h.RequestedUrls);
    }

    /// <summary>Spec 008 FR-011: every reason the match writes names its failed step, so the admin page can show the trail.</summary>
    [Theory]
    [InlineData("deezer/search_artist_empty.json", "Daft Punk", "Name")]       // no artist at all
    [InlineData("deezer/search_artist_exact.json", "Daft Punk Live", "Name")]  // near names only
    [InlineData("deezer/search_artist_exact.json", "Daft Punk", "Album")]      // exact names, no album in common
    public async Task MatchArtistAsync_EveryUnmatchedReason_ParsesToItsFailedStep(string fixture, string name, string step)
    {
        _h.Fixture(Search, fixture);
        _h.Http.OnUrlPattern(@"api\.deezer\.com/artist/\d+/albums\?", System.Net.HttpStatusCode.OK, EmptyPage);

        var match = await Source().MatchArtistAsync(Artist(name, "Some Album The Library Made Up"), CancellationToken.None);

        Assert.Equal(step, MatchReasons.Parse(Source().Id, match.Reason)?.Step);
    }

    private const string Albums27 = @"api\.deezer\.com/artist/27/albums\?";

    [Fact]
    public async Task FetchCataloguePageAsync_MapsRecordTypeAndTakesNextOffsetFromNext()
    {
        _h.Fixture(Albums27 + "index=0", "deezer/artist_albums_page1.json");  // next = …index=25, total 39
        _h.Fixture(Albums27 + "index=25", "deezer/artist_albums_page2.json"); // no next
        var source = Source();

        var first = await source.FetchCataloguePageAsync("27", 0, CancellationToken.None);
        var last = await source.FetchCataloguePageAsync("27", 25, CancellationToken.None);

        Assert.Equal((25, 39), (first.NextOffset, first.Total));
        Assert.Null(last.NextOffset);
        Assert.Equal(ReleaseType.Album, first.Items.Single(i => i.Title == "Discovery").PrimaryType);
        Assert.Equal(ReleaseType.EP, first.Items.Single(i => i.Title == "Revolution 909").PrimaryType);
        Assert.Equal(ReleaseType.Single, first.Items.Single(i => i.Title.StartsWith("Get Lucky")).PrimaryType);
        Assert.All(first.Items, i => Assert.Empty(i.SecondaryTypes));
    }

    [Fact]
    public async Task FetchCataloguePageAsync_UnknownDateBecomesNull_LinkBecomesTheUrl()
    {
        _h.Fixture(Albums27, "deezer/artist_albums_unknown_date.json"); // first row release_date 0000-00-00

        var page = await Source().FetchCataloguePageAsync("27", 0, CancellationToken.None);

        Assert.Null(page.Items[0].Date);
        Assert.Equal("2010-03-15", page.Items[1].Date);
        Assert.All(page.Items, i => Assert.Equal($"https://www.deezer.com/album/{i.SourceReleaseId}", i.Url));
    }

    /// <summary>Spec 013 R5: a Deezer album's own link is its Listen address, and only when it is an http or https address.</summary>
    [Fact]
    public async Task FetchCataloguePageAsync_ListenUrls_IsTheAlbumLinkWhenItIsHttp()
    {
        _h.Fixture(Albums27, "deezer/artist_albums_unknown_date.json");

        var page = await Source().FetchCataloguePageAsync("27", 0, CancellationToken.None);

        Assert.All(page.Items, i => Assert.Equal([$"https://www.deezer.com/album/{i.SourceReleaseId}"], i.ListenUrls));
    }

    [Fact]
    public async Task FetchEditionsAsync_TracksAcrossTwoPages_ComeBackAsOneEditionTitledAsTheAlbum()
    {
        _h.Fixture(@"api\.deezer\.com/album/302127$", "deezer/album.json");
        _h.Fixture(@"api\.deezer\.com/album/302127/tracks\?(?!.*index=8)", "deezer/album_tracks_page1.json"); // next → index=8
        _h.Fixture(@"api\.deezer\.com/album/302127/tracks\?.*index=8", "deezer/album_tracks_page2.json");

        var editions = await Source().FetchEditionsAsync("302127", CancellationToken.None);

        var edition = Assert.Single(editions);
        Assert.Equal(("302127", "Discovery", 14), (edition.SourceEditionId, edition.Title, edition.NormalizedTrackTitles.Count));
        Assert.Equal("one more time", edition.NormalizedTrackTitles[0]);
        Assert.Equal("too long", edition.NormalizedTrackTitles[13]);
    }

    /// <summary>U133: the common case — an album whose whole track list fits one page, so there is no `next` to follow.</summary>
    [Fact]
    public async Task FetchEditionsAsync_TracksOnASinglePage_NeedNoFurtherRequest()
    {
        _h.Fixture(@"api\.deezer\.com/album/302127$", "deezer/album.json");
        _h.Fixture(@"api\.deezer\.com/album/302127/tracks\?", "deezer/album_tracks.json"); // 14 tracks, no next

        var edition = Assert.Single(await Source().FetchEditionsAsync("302127", CancellationToken.None));

        Assert.Equal(("302127", "Discovery", 14), (edition.SourceEditionId, edition.Title, edition.NormalizedTrackTitles.Count));
        Assert.Equal("harder better faster stronger", edition.NormalizedTrackTitles[3]);
        Assert.Equal(2, _h.RequestedUrls.Count); // the album, then its one page of tracks
    }

    [Fact]
    public async Task ErrorEnvelope_QuotaCode4IsRetriedAsTransient_OtherCodesThrow()
    {
        var quota = FixtureLoader.LoadText("deezer/error_quota.json");
        var page = FixtureLoader.LoadText("deezer/artist_albums_page2.json");
        _h.Http.OnUrlPattern(Albums27, (_, attempt) => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(attempt == 0 ? quota : page) });
        _h.Http.OnUrlPattern(@"api\.deezer\.com/artist/99/albums\?", System.Net.HttpStatusCode.OK, "{\"error\":{\"type\":\"DataException\",\"message\":\"no data\",\"code\":800}}");
        var source = Source();

        var pending = source.FetchCataloguePageAsync("27", 0, CancellationToken.None);
        var recovered = await _h.RunAdvancingAsync(pending, TimeSpan.FromSeconds(1));

        Assert.Equal(4, recovered.Items.Count);
        Assert.Equal(2, _h.RequestedUrls.Count(u => u.Contains("/artist/27/", StringComparison.Ordinal)));
        await Assert.ThrowsAsync<HttpRequestException>(() => source.FetchCataloguePageAsync("99", 0, CancellationToken.None));
    }
}
