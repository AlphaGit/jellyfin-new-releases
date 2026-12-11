namespace Jellyfin.Plugin.NewReleases.Api;

// Wire shapes from specs/001-track-new-releases/contracts/http-api.md.
//
// The naming these reach a browser under is NOT a property of this file. It is stated by the
// endpoint that returns them, with [Produces(JsonDefaults.CamelCaseMediaType)]; see
// docs/http-surface.md rule 2. An earlier comment here asserted "Jellyfin serializes camelCase"
// as though it were a fact about the host, and on Jellyfin 12 it was not.

public sealed record ListResponse(
    IReadOnlyList<ReleaseDto> Items,
    int Total,
    bool HasStoredReleases,
    DateTimeOffset? ReleasesLastCheckedAt,
    int RefreshIntervalHours,
    string ServerToday);

public sealed record ReleaseDto(
    long Id,
    string ArtistName,
    Guid ArtistJellyfinId,
    string Title,
    string Type,
    string? Date,
    string DatePrecision,
    string State,
    IReadOnlyList<string>? MissingTracks,
    ComparedEditionDto? ComparedEdition,
    IReadOnlyList<SourceLinkDto> Sources,
    ArchivedDto? Archived,
    IReadOnlyList<string> Covers,
    bool ArtistUnfollowed,
    IReadOnlyList<ListenLinkDto> Listen,
    long ArtistId = 0);

/// <summary>Spec 013: one free-streaming link, named for its service.</summary>
public sealed record ListenLinkDto(string Service, string Url);

public sealed record ComparedEditionDto(string Source, string Title);

public sealed record SourceLinkDto(string Source, string Url);

public sealed record ArchivedDto(string Kind, DateTimeOffset DecidedAt);

public sealed record ArtistDto(Guid JellyfinId, string Name, long ArtistId = 0);

public sealed record ArtistsResponse(IReadOnlyList<ArtistDto> Items);

public sealed record StatusResponse(bool HasStoredReleases, DateTimeOffset? ReleasesLastCheckedAt, int RefreshIntervalHours, bool IsRunning);

// Admin status (contracts/http-api.md, GET api/admin/status).

public sealed record AdminStatusResponse(
    IReadOnlyList<SourceStatusDto> Sources,
    RunDto? LastRun,
    DateTimeOffset? ReleasesLastCheckedAt,
    DateTimeOffset? NextRunAt,
    bool IsRunning,
    int LibraryArtists,
    int UnfollowedArtists,
    IReadOnlyDictionary<string, int> MatchedArtists,
    IReadOnlyList<UnmatchedArtistDto> Unmatched);

public sealed record SourceStatusDto(string Id, string DisplayName, bool Enabled, string Health, string? LastError, int CallsToday, int DailyBudget, DateTimeOffset? CooldownUntil, DateTimeOffset? LastSuccessAt);

public sealed record RunDto(DateTimeOffset StartedAt, DateTimeOffset? EndedAt, string? Outcome, int ArtistsProcessed, int ReleasesFound, int EditionsFetched, int Errors);

public sealed record UnmatchedArtistDto(Guid JellyfinId, string Name, IReadOnlyList<ReasonDto> Reasons);

/// <summary>One enabled source's result for an unmatched artist (008 contracts/http-api.md): state, step trail, and the attempt detail.</summary>
public sealed record ReasonDto(
    string Source,
    string State,
    string? FailedStep,
    IReadOnlyList<StepDto> Steps,
    string? Reason,
    IReadOnlyList<CandidateDto>? Candidates,
    int? ExactNameCount,
    int? AlbumsCompared);

public sealed record StepDto(string Name, string State, IReadOnlyList<int>? Values);

public sealed record CandidateDto(string Name, int? Score, string? Id);
