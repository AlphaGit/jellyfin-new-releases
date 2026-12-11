using Jellyfin.Plugin.NewReleases.Matching;
using Xunit;

namespace Jellyfin.Plugin.NewReleases.Tests.Matching;

/// <summary>Spec 013 R4: service names, fixed order, one link per service.</summary>
public sealed class ListenLinksTests
{
    [Theory]
    [InlineData("https://artist.bandcamp.com/album/x", "Bandcamp")]
    [InlineData("https://www.deezer.com/album/1", "Deezer")]
    [InlineData("https://open.spotify.com/album/abc", "Spotify")]
    [InlineData("https://soundcloud.com/a/b", "SoundCloud")]
    [InlineData("https://music.youtube.com/playlist?list=1", "YouTube")]
    [InlineData("https://www.youtube.com/watch?v=1", "YouTube")]
    [InlineData("https://youtu.be/1", "YouTube")]
    [InlineData("https://www.example.org/a", "example.org")]
    [InlineData("http://tidal-ish.example/a", "tidal-ish.example")]
    public void Build_NamesTheServiceFromTheHost(string url, string service)
        => Assert.Equal(service, Assert.Single(ListenLinks.Build([url], [])).Service);

    [Fact]
    public void Build_OrdersBandcampDeezerSpotifySoundCloudYouTubeThenOtherHostsOrdinally()
    {
        var links = ListenLinks.Build(
        [
            "https://zeta.example/a", "https://youtu.be/1", "https://alpha.example/a", "https://soundcloud.com/a",
            "https://open.spotify.com/a", "https://www.deezer.com/album/9", "https://x.bandcamp.com/a",
        ], []);

        Assert.Equal(["Bandcamp", "Deezer", "Spotify", "SoundCloud", "YouTube", "alpha.example", "zeta.example"], links.Select(l => l.Service));
    }

    [Fact]
    public void Build_KeepsOneLinkPerService_TheOrdinallySmallestAddress()
    {
        var links = ListenLinks.Build(["https://b.bandcamp.com/z", "https://a.bandcamp.com/z", "https://open.spotify.com/b", "https://open.spotify.com/a"], []);

        Assert.Equal(["https://a.bandcamp.com/z", "https://open.spotify.com/a"], links.Select(l => l.Url));
    }

    [Fact]
    public void Build_TheDeezerEntrysAddressWinsOverAMusicBrainzDeezerAddress()
    {
        var links = ListenLinks.Build(["https://www.deezer.com/album/1"], ["https://www.deezer.com/album/2"]);

        Assert.Equal("https://www.deezer.com/album/2", Assert.Single(links).Url);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://files.example/a")]
    [InlineData("/relative/path")]
    [InlineData("")]
    public void Build_DropsAnAddressThatIsNotAbsoluteHttpOrHttps(string url)
        => Assert.Empty(ListenLinks.Build([url], [url]));

    [Fact]
    public void Build_WithNoAddressesGivesNoLinks()
        => Assert.Empty(ListenLinks.Build([], []));
}
