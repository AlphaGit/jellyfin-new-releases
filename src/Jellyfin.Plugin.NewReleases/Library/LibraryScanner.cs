using Jellyfin.Data.Enums;
using Jellyfin.Plugin.NewReleases.Matching;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NewReleases.Library;

/// <summary>
/// Reads the music library into a <see cref="LibrarySnapshot"/> (FR-001, FR-002, FR-005, FR-007). Read-only: it never
/// calls <c>ILibraryManager.GetArtist(string)</c>, which would create items (R6).
/// </summary>
public sealed class LibraryScanner
{
    private readonly ILibraryManager _library;
    private readonly ILogger<LibraryScanner> _logger;

    public LibraryScanner(ILibraryManager library, ILogger<LibraryScanner> logger)
    {
        _library = library;
        _logger = logger;
    }

    public LibrarySnapshot Scan()
    {
        var artistItems = _library.GetItemList(new InternalItemsQuery { IncludeItemTypes = [BaseItemKind.MusicArtist], Recursive = true })
            .OfType<MusicArtist>()
            .ToList();
        var albums = _library.GetItemList(new InternalItemsQuery { IncludeItemTypes = [BaseItemKind.MusicAlbum], Recursive = true })
            .OfType<MusicAlbum>()
            .ToList();

        // Spec 012: find the artist item of an album artist by the key normalizer, else by letters and digits only, else by the
        // albums' MusicBrainz id. The first pass that finds any item wins. Items that fit by name each become their own library
        // artist (R2, R3); an id match is one item.
        var itemsByMbid = artistItems.Where(a => ProviderId(a, MetadataProvider.MusicBrainzArtist) is not null)
            .ToLookup(a => ProviderId(a, MetadataProvider.MusicBrainzArtist)!, StringComparer.OrdinalIgnoreCase);
        var itemsByName = artistItems.ToLookup(a => FoldKey(a.Name, TitleNormalizer.NormalizeName));
        var itemsByLetters = artistItems.ToLookup(a => FoldKey(a.Name, LettersAndDigits));

        var artists = new List<LibraryArtistSnapshot>();
        foreach (var group in albums.SelectMany(album => album.AlbumArtists.Select(name => (Name: name, Album: album))).GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            var albumMbid = group.Select(x => ProviderId(x.Album, MetadataProvider.MusicBrainzAlbumArtist)).FirstOrDefault(id => id is not null);
            var found = itemsByName[FoldKey(group.Key, TitleNormalizer.NormalizeName)].ToList();
            if (found.Count == 0)
            {
                found = itemsByLetters[FoldKey(group.Key, LettersAndDigits)].ToList();
            }

            if (found.Count == 0 && albumMbid is not null)
            {
                // Jellyfin can give several unrelated items the id of a collaboration, so an id alone names one item, never a split.
                found = itemsByMbid[albumMbid].OrderBy(a => a.Id).Take(1).ToList();
            }

            var items = found.OrderBy(a => a.Id).Cast<MusicArtist?>().DefaultIfEmpty(null).ToList(); // no item: one snapshot with the empty id, as before
            // The key and the MusicBrainz id keep their old rule: the exact-name item's id, else the albums', else the name. Finding an
            // item by a looser name sets the Jellyfin id only, so stored decisions and Unfollow stay under the same key (FR-005).
            var exactItem = artistItems.FirstOrDefault(a => string.Equals(a.Name, group.Key, StringComparison.OrdinalIgnoreCase));
            var keyMbid = ProviderId(exactItem, MetadataProvider.MusicBrainzArtist) ?? albumMbid;
            var baseKey = keyMbid ?? "name:" + TitleNormalizer.NormalizeName(group.Key);
            var libraryIds = group.SelectMany(x => _library.GetCollectionFolders(x.Album)).Select(folder => folder.Id).Distinct().ToArray();
            var snapshots = group.Select(x => SnapshotAlbum(x.Album)).ToArray();
            foreach (var item in items)
            {
                artists.Add(new LibraryArtistSnapshot(
                    item == items[0] ? baseKey : baseKey + "#" + item!.Id.ToString("D"),
                    item?.Id ?? Guid.Empty,
                    item?.Name ?? group.Key,
                    keyMbid,
                    libraryIds,
                    snapshots));
            }
        }

        // Entries sharing a key (the same MBID) are one library artist: the first entry's identity, all albums and libraries.
        var merged = artists
            .GroupBy(a => a.ArtistKey, StringComparer.Ordinal)
            .Select(g => g.First() with
            {
                LibraryIds = g.SelectMany(a => a.LibraryIds).Distinct().ToArray(),
                Albums = g.SelectMany(a => a.Albums).ToArray(),
            })
            .ToList();

        _logger.LogInformation("Library scan: {Artists} library artists across {Albums} albums.", merged.Count, albums.Count);
        return new LibrarySnapshot(merged);
    }

    /// <summary>The lookup key of a name; a name that folds to nothing keeps its lower-cased text so it matches only itself.</summary>
    private static string FoldKey(string name, Func<string, string> fold) => fold(name) is { Length: > 0 } key ? key : "raw:" + name.ToLowerInvariant();

    /// <summary>Second pass only (spec 012 R2): accents removed, lower case, letters and digits kept. It finds an item and never builds an artist key.</summary>
    private static string LettersAndDigits(string name) => new(name.Normalize(System.Text.NormalizationForm.FormKD)
        .Where(c => char.IsLetterOrDigit(c) && System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
        .Select(char.ToLowerInvariant).ToArray());

    private LibraryAlbumSnapshot SnapshotAlbum(MusicAlbum album)
    {
        // Audio children by ParentId rather than MusicAlbum.Tracks, which needs the static BaseItem.LibraryManager (R6).
        var tracks = _library.GetItemList(new InternalItemsQuery { IncludeItemTypes = [BaseItemKind.Audio], ParentId = album.Id, Recursive = true })
            .Select(track => TitleNormalizer.NormalizeTrack(track.Name))
            .ToArray();
        return new LibraryAlbumSnapshot(
            album.Id,
            album.Name,
            TitleNormalizer.NormalizeAlbum(album.Name),
            ProviderId(album, MetadataProvider.MusicBrainzAlbum),
            ProviderId(album, MetadataProvider.MusicBrainzReleaseGroup),
            tracks);
    }

    /// <summary>First value of a provider id (Jellyfin may store several, comma-separated), or null.</summary>
    private static string? ProviderId(BaseItem? item, MetadataProvider provider)
    {
        if (item is null || !item.ProviderIds.TryGetValue(provider.ToString(), out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var first = raw.Split(',', 2)[0].Trim();
        return first.Length == 0 ? null : first;
    }
}
