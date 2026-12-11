using Jellyfin.Plugin.NewReleases.Library;
using Jellyfin.Plugin.NewReleases.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace Jellyfin.Plugin.NewReleases.Tests.Library;

public class LibraryScannerTests
{
    private static readonly Guid Library = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    private readonly LibraryFakes _library = new();

    private LibrarySnapshot Scan() => new LibraryScanner(_library.Manager, NullLogger<LibraryScanner>.Instance).Scan();

    [Fact]
    public void Scan_AlbumArtistsBecomeLibraryArtists_FeaturedOnlyArtistsDoNot()
    {
        _library.Artist("Daft Punk");
        _library.Artist("Pharrell Williams"); // exists as an artist item through a featured credit; owns no album
        _library.Album("Random Access Memories", "Daft Punk", Library, trackTitles: ["Get Lucky (feat. Pharrell Williams)"]);

        var snapshot = Scan();

        Assert.Equal(["Daft Punk"], snapshot.Artists.Select(a => a.Name));
    }

    [Fact]
    public void Scan_MbidFromArtistThenAlbumArtistProviderId_ElseNameKey()
    {
        _library.Artist("Daft Punk", mbid: "056e4f3e-d505-4dad-8ec1-d04f521cbb56");
        _library.Album("Discovery", "Daft Punk", Library);
        _library.Artist("Justice");
        _library.Album("Cross", "Justice", Library, mbAlbumArtist: "f6ccbf37-4a3d-4b6b-9eef-ea5ef0dc4b2d");
        _library.Artist("Sigur Rós");
        _library.Album("Ágætis byrjun", "Sigur Rós", Library);

        var snapshot = Scan();

        Assert.Equal(
            [("Daft Punk", "056e4f3e-d505-4dad-8ec1-d04f521cbb56", "056e4f3e-d505-4dad-8ec1-d04f521cbb56"),
             ("Justice", "f6ccbf37-4a3d-4b6b-9eef-ea5ef0dc4b2d", "f6ccbf37-4a3d-4b6b-9eef-ea5ef0dc4b2d"),
             ("Sigur Rós", null, "name:sigur ros")],
            snapshot.Artists.Select(a => (a.Name, a.Mbid, a.ArtistKey)));
    }

    [Fact]
    public void Scan_AlbumSnapshotsCarryIdentifiersAndNormalizedTrackTitles()
    {
        _library.Artist("Daft Punk");
        var album = _library.Album(
            "Discovery (Deluxe Edition)", "Daft Punk", Library,
            mbAlbum: "d073287b-d1bd-4f11-a933-a4386f8cf701", mbReleaseGroup: "48117b90-a16e-34ca-a514-19c702df1158",
            trackTitles: ["One More Time", "Digital Love (feat. Nobody)"]);
        _library.Album("Homework", "Daft Punk", Library, trackTitles: ["Da Funk"]);

        var artist = Assert.Single(Scan().Artists);

        Assert.Equal(2, artist.Albums.Count);
        var discovery = artist.Albums.Single(a => a.JellyfinId == album.Id);
        Assert.Equal(("Discovery (Deluxe Edition)", "discovery", "d073287b-d1bd-4f11-a933-a4386f8cf701", "48117b90-a16e-34ca-a514-19c702df1158"),
            (discovery.Title, discovery.NormalizedTitle, discovery.MusicBrainzReleaseId, discovery.MusicBrainzReleaseGroupId));
        Assert.Equal(["one more time", "digital love"], discovery.NormalizedTrackTitles);
        Assert.Equal(["da funk"], artist.Albums.Single(a => a.Title == "Homework").NormalizedTrackTitles);
    }

    [Fact]
    public void Scan_LibraryIdsAreTheDistinctCollectionFoldersOfTheArtistsAlbums()
    {
        var secondLibrary = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
        _library.Artist("Daft Punk");
        _library.Album("Discovery", "Daft Punk", Library);
        _library.Album("Homework", "Daft Punk", Library);
        _library.Album("Alive 2007", "Daft Punk", secondLibrary);

        var artist = Assert.Single(Scan().Artists);

        Assert.Equal([Library, secondLibrary], artist.LibraryIds.OrderBy(id => id));
    }

    [Fact]
    public void Scan_TwoArtistItemsSharingAnMbid_BecomeOneLibraryArtistWithBothAlbums()
    {
        const string mbid = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
        _library.Artist("Daft Punk", mbid);
        _library.Artist("Daft Punk (duo)", mbid); // second entry with a different spelling but the same identifier
        _library.Album("Discovery", "Daft Punk", Library);
        _library.Album("Homework", "Daft Punk (duo)", Library);

        var artist = Assert.Single(Scan().Artists);

        Assert.Equal(mbid, artist.ArtistKey);
        Assert.Equal(["Discovery", "Homework"], artist.Albums.Select(a => a.Title).OrderBy(t => t));
    }

    // ── Spec 012: find the Jellyfin artist item despite spelling differences ───────────────────

    [Theory]
    [InlineData("Alex Ubago", "Álex Ubago")] // accent
    [InlineData("blink-182", "blink\u2010182")] // look-alike hyphen
    [InlineData("Dr Deimos", "Dr. Deimos")] // dot
    [InlineData("Code : Red Core", "Code _ Red Core")] // replaced characters
    [InlineData("Laur & Team Grimoire", "Laur, Team Grimoire")] // `&` against a comma: second pass
    [InlineData("J.Rabbit", "J. Rabbit")] // dot against dot and space: second pass
    public void Scan_FindsTheArtistItemWhoseNameDiffersByAccentsOrPunctuation(string albumArtist, string itemName)
    {
        var item = _library.Artist(itemName);
        _library.Album("Some Album", albumArtist, Library);

        var artist = Assert.Single(Scan().Artists);

        Assert.Equal(item.Id, artist.JellyfinId);
    }

    [Fact]
    public void Scan_WhenNoItemFitsTheName_TheItemWithTheAlbumsMbidIsUsed()
    {
        const string mbid = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
        var byMbid = _library.Artist("Thomas Bangalter and Guy-Manuel", mbid);
        _library.Album("Discovery", "Daft Punk", Library, mbAlbumArtist: mbid);

        var artist = Assert.Single(Scan().Artists);

        Assert.Equal(byMbid.Id, artist.JellyfinId);
    }

    /// <summary>Jellyfin can give several unrelated artist items the MusicBrainz id of a collaboration. Only the item that fits the name is the artist (the server had 54 such items).</summary>
    [Fact]
    public void Scan_ItemsSharingACollaborationMbid_AreNotSplit_TheNameFittingOneIsUsed()
    {
        const string mbid = "9fd27863-4b89-4dc4-9368-6d4b01f9ab7a";
        var pair = _library.Artist("Mantis, Rekoil", mbid);
        _library.Artist("Mantis", mbid);
        _library.Artist("Rekoil", mbid);
        _library.Album("Collab", "Mantis & Rekoil", Library, mbAlbumArtist: mbid);

        var artist = Assert.Single(Scan().Artists);

        Assert.Equal(pair.Id, artist.JellyfinId);
        Assert.Equal(mbid, artist.ArtistKey);
    }

    [Fact]
    public void Scan_SeveralItemsFitOnlyByTheMbid_TheLowestIdIsUsedAndNothingIsSplit()
    {
        const string mbid = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
        var a = _library.Artist("Member One", mbid);
        var b = _library.Artist("Member Two", mbid);
        _library.Album("Collab", "The Band", Library, mbAlbumArtist: mbid);

        var artist = Assert.Single(Scan().Artists);

        Assert.Equal(a.Id.CompareTo(b.Id) < 0 ? a.Id : b.Id, artist.JellyfinId);
    }

    [Fact]
    public void Scan_TwoItemsFitOneAlbumArtist_AreTwoLibraryArtists_TheLowestIdKeepsTheKey()
    {
        const string mbid = "d2b83114-af3e-4397-b570-10d81f1dd650";
        var first = _library.Artist("Trans\u2010Siberian Orchestra", mbid);
        var second = _library.Artist("Trans\u2010Siberian Orchestra", mbid);
        _library.Album("Beethoven's Last Night", "Trans-Siberian Orchestra", Library, mbAlbumArtist: mbid);
        var (low, high) = first.Id.CompareTo(second.Id) < 0 ? (first, second) : (second, first);

        var artists = Scan().Artists.OrderBy(a => a.JellyfinId).ToList();

        Assert.Equal([low.Id, high.Id], artists.Select(a => a.JellyfinId));
        Assert.Equal([mbid, mbid + "#" + high.Id.ToString("D")], artists.Select(a => a.ArtistKey));
        Assert.All(artists, a => Assert.Equal(["Beethoven's Last Night"], a.Albums.Select(x => x.Title)));
    }

    /// <summary>FR-005: finding the item by a looser name gives the artist its Jellyfin id only. The key and the MusicBrainz id stay as the exact-name rule made them, so stored decisions and Unfollow keep their key.</summary>
    [Fact]
    public void Scan_AnItemFoundByALooserName_SetsTheJellyfinIdButNotTheKeyOrTheMbid()
    {
        var item = _library.Artist("Álex Ubago", "38e3d9bd-5ff2-47f2-8519-52bf7572dd1c");
        _library.Album("Fantasia o realidad", "Alex Ubago", Library);

        var artist = Assert.Single(Scan().Artists);

        Assert.Equal(item.Id, artist.JellyfinId);
        Assert.Equal("name:alex ubago", artist.ArtistKey);
        Assert.Null(artist.Mbid);
    }

    [Fact]
    public void Scan_TwoAlbumArtistNamesFittingOneItem_StayTwoLibraryArtistsPointingAtIt()
    {
        var item = _library.Artist("t.A.T.u_");
        _library.Album("200 km/h in the Wrong Lane", "t.A.T.u", Library, mbAlbumArtist: "7c20f558-d664-42bd-b6f1-81acf9dbb72d");
        _library.Album("Dangerous and Moving", "t.A.T.u.", Library);

        var artists = Scan().Artists;

        Assert.Equal(2, artists.Count);
        Assert.All(artists, a => Assert.Equal(item.Id, a.JellyfinId));
        Assert.Equal(2, artists.Select(a => a.ArtistKey).Distinct().Count());
    }

    /// <summary>`ILibraryManager.GetArtist(string)` creates the artist item when missing; a read-only scan must never call it (R6).</summary>
    [Fact]
    public void Scan_NeverCallsGetArtistByName()
    {
        _library.Artist("Daft Punk");
        _library.Album("Discovery", "Daft Punk", Library, trackTitles: ["One More Time"]);
        _library.Album("Orphan Album", "Unknown Artist Without Item", Library);

        Scan();

        _library.Manager.DidNotReceive().GetArtist(Arg.Any<string>());
    }
}
