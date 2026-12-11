namespace Jellyfin.Plugin.NewReleases.Matching;

/// <summary>One Listen link: a service's name and the address where the release can be heard for free.</summary>
public sealed record ListenLink(string Service, string Url);

/// <summary>
/// Spec 013 R4: turns the addresses of a release's entries into at most one named link per service, in a fixed order.
/// ponytail: the service table is a constant; add an entry when another service is worth its own name and place.
/// </summary>
public static class ListenLinks
{
    private static readonly string[] Order = ["Bandcamp", "Deezer", "Spotify", "SoundCloud", "YouTube"];

    /// <summary>Bandcamp, Deezer, Spotify, SoundCloud, YouTube, then other hosts ordinally. The Deezer entry's address wins for Deezer; otherwise the ordinally smallest address wins.</summary>
    public static IReadOnlyList<ListenLink> Build(IEnumerable<string> musicBrainzUrls, IEnumerable<string> deezerUrls)
    {
        var chosen = new Dictionary<string, (string Url, bool FromDeezer)>(StringComparer.Ordinal);
        foreach (var (url, fromDeezer) in musicBrainzUrls.Select(u => (u, false)).Concat(deezerUrls.Select(u => (u, true))))
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                continue;
            }

            var service = ServiceOf(uri.Host);
            if (!chosen.TryGetValue(service, out var current)
                || (fromDeezer && !current.FromDeezer)
                || (fromDeezer == current.FromDeezer && string.CompareOrdinal(url, current.Url) < 0))
            {
                chosen[service] = (url, fromDeezer);
            }
        }

        return chosen
            .OrderBy(c => Array.IndexOf(Order, c.Key) is var i and >= 0 ? i : Order.Length)
            .ThenBy(c => c.Key, StringComparer.Ordinal)
            .Select(c => new ListenLink(c.Key, c.Value.Url))
            .ToList();
    }

    private static string ServiceOf(string host)
    {
        host = host.ToLowerInvariant();
        return host switch
        {
            _ when HostIs(host, "bandcamp.com") => "Bandcamp",
            _ when HostIs(host, "deezer.com") => "Deezer",
            _ when HostIs(host, "spotify.com") => "Spotify",
            _ when HostIs(host, "soundcloud.com") => "SoundCloud",
            _ when HostIs(host, "youtube.com") || host == "youtu.be" => "YouTube",
            _ => host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host,
        };
    }

    private static bool HostIs(string host, string domain) => host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);
}
