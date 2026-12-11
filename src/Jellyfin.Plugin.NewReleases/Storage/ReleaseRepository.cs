using System.Globalization;
using System.Text.Json;
using Jellyfin.Plugin.NewReleases.Matching;
using Jellyfin.Plugin.NewReleases.Model;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.NewReleases.Storage;

/// <summary>Data access for <c>release</c>, <c>source_entry</c>, <c>edition</c> and the ownership columns. Parameterized SQL, no ORM.</summary>
public sealed class ReleaseRepository
{
    private readonly PluginDatabase _db;

    public ReleaseRepository(PluginDatabase db)
    {
        _db = db;
    }

    /// <summary>
    /// Merges one source's listing into the release identified by (artist, normalized title) (FR-006a) and
    /// records the source entry for this run. Returns the release id.
    /// </summary>
    public async Task<long> UpsertFromSourceAsync(long artistId, string source, CatalogueItem item, long runId, DateTimeOffset now, CancellationToken ct)
    {
        var normalizedTitle = TitleNormalizer.NormalizeAlbum(item.Title);
        var timestamp = now.ToString("O");
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);

        long releaseId;
        await using (var release = connection.CreateCommand())
        {
            release.Transaction = transaction;
            release.CommandText = """
                INSERT INTO release (library_artist_id, normalized_title, title, canonical_source, canonical_source_id, primary_type, secondary_types, release_date, first_seen_at, last_seen_at, ownership_state)
                VALUES (@artistId, @normalizedTitle, @title, @source, @sourceReleaseId, @primary, @secondaries, @date, @now, @now, 'Missing')
                ON CONFLICT (library_artist_id, normalized_title) DO UPDATE SET last_seen_at = excluded.last_seen_at
                RETURNING id
                """;
            release.Parameters.AddWithValue("@artistId", artistId);
            release.Parameters.AddWithValue("@normalizedTitle", normalizedTitle);
            release.Parameters.AddWithValue("@title", item.Title);
            release.Parameters.AddWithValue("@source", source);
            release.Parameters.AddWithValue("@sourceReleaseId", item.SourceReleaseId);
            release.Parameters.AddWithValue("@primary", item.PrimaryType.ToString());
            release.Parameters.AddWithValue("@secondaries", JsonSerializer.Serialize(item.SecondaryTypes.Select(t => t.ToString())));
            release.Parameters.AddWithValue("@date", (object?)item.Date ?? DBNull.Value);
            release.Parameters.AddWithValue("@now", timestamp);
            releaseId = (long)(await release.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
        }

        await using (var stale = connection.CreateCommand())
        {
            // The same source release id may have moved to another title at the source; one entry per source id.
            stale.Transaction = transaction;
            stale.CommandText = "DELETE FROM source_entry WHERE source = @source AND source_release_id = @sourceReleaseId AND release_id <> @releaseId";
            stale.Parameters.AddWithValue("@source", source);
            stale.Parameters.AddWithValue("@sourceReleaseId", item.SourceReleaseId);
            stale.Parameters.AddWithValue("@releaseId", releaseId);
            await stale.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var entry = connection.CreateCommand())
        {
            entry.Transaction = transaction;
            entry.CommandText = """
                INSERT INTO source_entry (release_id, source, source_release_id, url, source_title, source_primary_type, source_secondary_types, source_date, last_seen_run_id, credit, listen_links)
                VALUES (@releaseId, @source, @sourceReleaseId, @url, @title, @primary, @secondaries, @date, @runId, @credit, @listen)
                ON CONFLICT (release_id, source) DO UPDATE SET
                    source_release_id = excluded.source_release_id,
                    url = excluded.url,
                    source_title = excluded.source_title,
                    source_primary_type = excluded.source_primary_type,
                    source_secondary_types = excluded.source_secondary_types,
                    source_date = excluded.source_date,
                    credit = excluded.credit,
                    -- Spec 013 R3: another page of the same run adds to the links; the first sight in a run replaces them.
                    listen_links = CASE WHEN source_entry.last_seen_run_id = excluded.last_seen_run_id
                        THEN (SELECT json_group_array(value) FROM (SELECT value FROM json_each(source_entry.listen_links) UNION SELECT value FROM json_each(excluded.listen_links)))
                        ELSE excluded.listen_links END,
                    last_seen_run_id = excluded.last_seen_run_id
                """;
            entry.Parameters.AddWithValue("@releaseId", releaseId);
            entry.Parameters.AddWithValue("@source", source);
            entry.Parameters.AddWithValue("@sourceReleaseId", item.SourceReleaseId);
            entry.Parameters.AddWithValue("@url", item.Url);
            entry.Parameters.AddWithValue("@title", item.Title);
            entry.Parameters.AddWithValue("@primary", item.PrimaryType.ToString());
            entry.Parameters.AddWithValue("@secondaries", JsonSerializer.Serialize(item.SecondaryTypes.Select(t => t.ToString())));
            entry.Parameters.AddWithValue("@date", (object?)item.Date ?? DBNull.Value);
            entry.Parameters.AddWithValue("@runId", runId);
            entry.Parameters.AddWithValue("@credit", JsonSerializer.Serialize(item.Credit, JsonWeb));
            entry.Parameters.AddWithValue("@listen", JsonSerializer.Serialize(item.ListenUrls));
            await entry.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await RecomputeCanonicalAsync(connection, transaction, releaseId, ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return releaseId;
    }

    /// <summary>Canonical identity, types and date come from the MusicBrainz entry when one exists, else from Deezer (R17).</summary>
    private static async Task RecomputeCanonicalAsync(SqliteConnection connection, SqliteTransaction transaction, long releaseId, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE release SET
                canonical_source = e.source,
                canonical_source_id = e.source_release_id,
                title = e.source_title,
                primary_type = COALESCE(e.source_primary_type, 'Other'),
                secondary_types = COALESCE(e.source_secondary_types, '[]'),
                release_date = COALESCE(e.source_date, (SELECT source_date FROM source_entry WHERE release_id = @id AND source_date IS NOT NULL ORDER BY source LIMIT 1))
            FROM (SELECT * FROM source_entry WHERE release_id = @id ORDER BY CASE source WHEN 'musicbrainz' THEN 0 ELSE 1 END LIMIT 1) AS e
            WHERE release.id = @id
            """;
        command.Parameters.AddWithValue("@id", releaseId);
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

        // date_sort: partial dates padded with 00 so a year-only release sorts after that year's dated ones (R16).
        await using var sort = connection.CreateCommand();
        sort.Transaction = transaction;
        sort.CommandText = """
            UPDATE release SET date_sort = CASE length(release_date)
                WHEN 4 THEN release_date || '-00-00'
                WHEN 7 THEN release_date || '-00'
                ELSE release_date END
            WHERE id = @id
            """;
        sort.Parameters.AddWithValue("@id", releaseId);
        await sort.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// After a Complete fetch of (artist, source) in <paramref name="runId"/>: drops this pair's entries the run did not
    /// return and recomputes the canonical entry of the releases touched (FR-014).
    /// </summary>
    public async Task PruneEntriesAsync(long artistId, string source, long runId, CancellationToken ct)
    {
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);

        var touched = new List<long>();
        await using (var prune = connection.CreateCommand())
        {
            prune.Transaction = transaction;
            prune.CommandText = """
                DELETE FROM source_entry
                WHERE source = @source AND last_seen_run_id < @runId
                  AND release_id IN (SELECT id FROM release WHERE library_artist_id = @artistId)
                RETURNING release_id
                """;
            prune.Parameters.AddWithValue("@source", source);
            prune.Parameters.AddWithValue("@runId", runId);
            prune.Parameters.AddWithValue("@artistId", artistId);
            await using var reader = await prune.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                touched.Add(reader.GetInt64(0));
            }
        }

        await using (var orphans = connection.CreateCommand())
        {
            orphans.Transaction = transaction;
            orphans.CommandText = "DELETE FROM release WHERE library_artist_id = @artistId AND NOT EXISTS (SELECT 1 FROM source_entry WHERE release_id = release.id)";
            orphans.Parameters.AddWithValue("@artistId", artistId);
            await orphans.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        foreach (var releaseId in touched)
        {
            await RecomputeCanonicalAsync(connection, transaction, releaseId, ct).ConfigureAwait(false);
        }

        await transaction.CommitAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The list (or the Archive): joined rows in display order. Ordering is `date_sort` descending with undated rows
    /// last and title as tiebreak (R16). Read-time rules (types, released-since, state, Archive) are applied here.
    /// </summary>
    // ponytail: no paging; the API returns all matching rows up to this cap and the client groups (R16). Upgrade: cursor paging by date_sort.
    public const int MaxListRows = 5_000;

    public async Task<IReadOnlyList<ListedRelease>> ListAsync(ReleaseFilter filter, CancellationToken ct)
    {
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        // The view is a fixed condition on the decision and ownership (spec 010 R3); no caller text reaches the SQL.
        // A Want-it release the library already has matches no view: it is not listed and not archived, and its decision stays.
        // Spec 011 R3: the List also hides an unfollowed artist's undecided releases; Want-it and Archive rows stay whatever the artist's state.
        var view = filter.Archived ? "d.kind IN ('Ignore', 'HaveIt')"
            : filter.Wanted ? "r.ownership_state <> 'Owned' AND d.kind = 'WantIt'"
            : "r.ownership_state <> 'Owned' AND d.kind IS NULL AND NOT EXISTS (SELECT 1 FROM unfollowed_artist u WHERE u.artist_key = a.artist_key)";
        command.CommandText = $"""
            SELECT r.id, a.name, a.jellyfin_id, a.library_ids, r.title, r.primary_type, r.secondary_types, r.release_date, r.date_sort,
                   r.ownership_state, r.missing_tracks, e.source, e.title,
                   a.artist_key, r.normalized_title, d.kind, d.user_id, d.decided_at,
                   (SELECT json_group_array(json_object('source', s.source, 'url', s.url, 'sourceReleaseId', s.source_release_id, 'listenLinks', json(s.listen_links)))
                      FROM (SELECT source, url, source_release_id, listen_links FROM source_entry WHERE release_id = r.id ORDER BY source) AS s) AS sources,
                   EXISTS (SELECT 1 FROM unfollowed_artist u WHERE u.artist_key = a.artist_key) AS artist_unfollowed, a.id
            FROM release r
            JOIN library_artist a ON a.id = r.library_artist_id
            LEFT JOIN edition e ON e.id = r.compared_edition_id
            LEFT JOIN decision d ON d.artist_key = a.artist_key AND d.normalized_title = r.normalized_title
            WHERE {view}
              AND (@artist IS NULL OR a.jellyfin_id = @artist)
            ORDER BY r.date_sort IS NULL, r.date_sort DESC, r.title
            """;
        command.Parameters.AddWithValue("@artist", (object?)filter.ArtistJellyfinId?.ToString("D") ?? DBNull.Value);
        var today = filter.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var from = filter.From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = filter.To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var rows = new List<ListedRelease>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var primary = Enum.Parse<ReleaseType>(reader.GetString(5));
            var secondaries = (JsonSerializer.Deserialize<string[]>(reader.GetString(6)) ?? []).Select(Enum.Parse<ReleaseType>).ToArray();
            if (!ReleaseTypeMapper.IsIncluded(primary, secondaries, filter.EnabledTypes))
            {
                continue;
            }

            var dateSort = reader.IsDBNull(8) ? null : reader.GetString(8);
            if (filter.ReleasedSince is { } since && dateSort is not null
                && string.CompareOrdinal(dateSort, since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) < 0)
            {
                continue; // "released since" never cuts undated releases (data-model: Included)
            }

            if ((from is not null || to is not null) && dateSort is null)
            {
                continue; // a date range says nothing about undated rows (contract: excluded when either bound is set)
            }

            if ((from is not null && string.CompareOrdinal(dateSort, from) < 0) || (to is not null && string.CompareOrdinal(dateSort, to) > 0))
            {
                continue;
            }

            var row = ReadListed(reader, primary, secondaries, today);
            if ((filter.Type is { } type && row.Type != type) || (filter.State is { } state && row.State != state))
            {
                continue;
            }

            rows.Add(row);
            if (rows.Count == MaxListRows)
            {
                break;
            }
        }

        return rows;
    }

    private static ListedRelease ReadListed(SqliteDataReader r, ReleaseType primary, IReadOnlyList<ReleaseType> secondaries, string today)
    {
        var ownership = Enum.Parse<OwnershipState>(r.GetString(9));
        var dateSort = r.IsDBNull(8) ? null : r.GetString(8);
        var state = dateSort is not null && string.CompareOrdinal(dateSort, today) > 0 ? ListState.Upcoming
            : ownership == OwnershipState.Incomplete ? ListState.Incomplete
            : ListState.Missing;
        var sources = (JsonSerializer.Deserialize<List<SourceLink>>(r.GetString(18), JsonWeb) ?? []).AsReadOnly();
        return new ListedRelease(
            r.GetInt64(0),
            r.GetString(1),
            Guid.Parse(r.GetString(2)),
            JsonSerializer.Deserialize<Guid[]>(r.GetString(3)) ?? [],
            r.GetString(4),
            ReleaseTypeMapper.DisplayType(primary, secondaries),
            r.IsDBNull(7) ? null : r.GetString(7),
            dateSort,
            state,
            JsonSerializer.Deserialize<string[]>(r.GetString(10)) ?? [],
            r.IsDBNull(11) ? null : new ComparedEdition(r.GetString(11), r.GetString(12)),
            sources,
            r.IsDBNull(15) || r.GetString(15) == nameof(DecisionKind.WantIt) ? null : new Decision(r.GetString(13), r.GetString(14), Enum.Parse<DecisionKind>(r.GetString(15)), Guid.Parse(r.GetString(16)), DateTimeOffset.Parse(r.GetString(17), CultureInfo.InvariantCulture)),
            r.GetInt64(19) != 0,
            r.GetInt64(20));
    }

    private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

    /// <summary>Stores one Official edition; unique on (source, source edition id) so a re-fetch updates in place (R11).</summary>
    public async Task<long> UpsertEditionAsync(long releaseId, string source, EditionTrackList edition, DateTimeOffset now, CancellationToken ct)
    {
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO edition (release_id, source, source_edition_id, title, status, tracks, fetched_at)
            VALUES (@releaseId, @source, @editionId, @title, 'Official', @tracks, @now)
            ON CONFLICT (source, source_edition_id) DO UPDATE SET
                release_id = excluded.release_id, title = excluded.title, tracks = excluded.tracks, fetched_at = excluded.fetched_at
            RETURNING id
            """;
        command.Parameters.AddWithValue("@releaseId", releaseId);
        command.Parameters.AddWithValue("@source", source);
        command.Parameters.AddWithValue("@editionId", edition.SourceEditionId);
        command.Parameters.AddWithValue("@title", edition.Title);
        command.Parameters.AddWithValue("@tracks", JsonSerializer.Serialize(edition.NormalizedTrackTitles));
        command.Parameters.AddWithValue("@now", now.ToString("O"));
        return (long)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    public async Task<IReadOnlyList<Edition>> GetEditionsAsync(long releaseId, CancellationToken ct)
    {
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, release_id, source, source_edition_id, title, tracks, fetched_at FROM edition WHERE release_id = @releaseId ORDER BY source, source_edition_id";
        command.Parameters.AddWithValue("@releaseId", releaseId);
        var result = new List<Edition>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            result.Add(new Edition(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                JsonSerializer.Deserialize<string[]>(reader.GetString(5)) ?? [],
                DateTimeOffset.Parse(reader.GetString(6), CultureInfo.InvariantCulture)));
        }

        return result;
    }

    /// <summary>Writes the ownership check result onto the release (FR-005, FR-005a).</summary>
    public async Task WriteOwnershipAsync(long releaseId, OwnershipResult result, DateTimeOffset now, CancellationToken ct)
    {
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE release SET ownership_state = @state, match_method = @method, library_album_id = @album,
                compared_edition_id = @edition, missing_tracks = @missing, ownership_checked_at = @now
            WHERE id = @id
            """;
        command.Parameters.AddWithValue("@id", releaseId);
        command.Parameters.AddWithValue("@state", result.State.ToString());
        command.Parameters.AddWithValue("@method", (object?)result.MatchMethod ?? DBNull.Value);
        command.Parameters.AddWithValue("@album", (object?)result.LibraryAlbumId?.ToString("D") ?? DBNull.Value);
        command.Parameters.AddWithValue("@edition", (object?)result.EditionId ?? DBNull.Value);
        command.Parameters.AddWithValue("@missing", JsonSerializer.Serialize(result.MissingTracks));
        command.Parameters.AddWithValue("@now", now.ToString("O"));
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether any release is stored, server-wide (002 FR-008). The empty state and the reported age both follow
    /// this rather than whether a refresh has ever run, so a purge returns the page to the empty state.
    /// </summary>
    public async Task<bool> HasAnyAsync(CancellationToken ct)
    {
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS(SELECT 1 FROM release LIMIT 1)";
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>Purge release data (FR-013): releases, entries and editions go; decisions, artists and their match state stay.</summary>
    public async Task PurgeAsync(CancellationToken ct)
    {
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM edition; DELETE FROM source_entry; DELETE FROM release;";
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Release>> GetByArtistAsync(long artistId, CancellationToken ct)
    {
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = ReleaseColumns + " FROM release WHERE library_artist_id = @artistId ORDER BY id";
        command.Parameters.AddWithValue("@artistId", artistId);
        var result = new List<Release>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            result.Add(ReadRelease(reader));
        }

        return result;
    }

    /// <summary>(source, source release id) of every entry of a release — what the edition fetch needs.</summary>
    public async Task<IReadOnlyList<(string Source, string SourceReleaseId)>> GetSourceEntriesAsync(long releaseId, CancellationToken ct)
    {
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT source, source_release_id FROM source_entry WHERE release_id = @id ORDER BY source";
        command.Parameters.AddWithValue("@id", releaseId);
        var result = new List<(string, string)>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            result.Add((reader.GetString(0), reader.GetString(1)));
        }

        return result;
    }

    public async Task<Release?> GetAsync(long releaseId, CancellationToken ct)
    {
        await using var connection = await _db.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = ReleaseColumns + " FROM release WHERE id = @id";
        command.Parameters.AddWithValue("@id", releaseId);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await reader.ReadAsync(ct).ConfigureAwait(false) ? ReadRelease(reader) : null;
    }

    private const string ReleaseColumns =
        "SELECT id, library_artist_id, normalized_title, title, canonical_source, canonical_source_id, primary_type, secondary_types, release_date, date_sort, " +
        "first_seen_at, last_seen_at, ownership_state, match_method, library_album_id, compared_edition_id, missing_tracks, ownership_checked_at, " +
        "(SELECT json_group_array(json(c.value)) FROM source_entry e, json_each(e.credit) c WHERE e.release_id = release.id) AS credit";

    private static Release ReadRelease(SqliteDataReader r) => new(
        r.GetInt64(0),
        r.GetInt64(1),
        r.GetString(2),
        r.GetString(3),
        r.GetString(4),
        r.GetString(5),
        Enum.Parse<ReleaseType>(r.GetString(6)),
        (JsonSerializer.Deserialize<string[]>(r.GetString(7)) ?? []).Select(Enum.Parse<ReleaseType>).ToArray(),
        r.IsDBNull(8) ? null : r.GetString(8),
        r.IsDBNull(9) ? null : r.GetString(9),
        DateTimeOffset.Parse(r.GetString(10), CultureInfo.InvariantCulture),
        DateTimeOffset.Parse(r.GetString(11), CultureInfo.InvariantCulture),
        Enum.Parse<OwnershipState>(r.GetString(12)),
        r.IsDBNull(13) ? null : r.GetString(13),
        r.IsDBNull(14) ? null : Guid.Parse(r.GetString(14)),
        r.IsDBNull(15) ? null : r.GetInt64(15),
        JsonSerializer.Deserialize<string[]>(r.GetString(16)) ?? [],
        r.IsDBNull(17) ? null : DateTimeOffset.Parse(r.GetString(17), CultureInfo.InvariantCulture))
    {
        Credit = (JsonSerializer.Deserialize<CreditedArtist[]>(r.GetString(18), JsonWeb) ?? []).Distinct().ToArray(),
    };
}
