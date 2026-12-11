using Jellyfin.Plugin.NewReleases.Api;
using Jellyfin.Plugin.NewReleases.Configuration;
using Jellyfin.Plugin.NewReleases.Library;
using Jellyfin.Plugin.NewReleases.Model;
using Jellyfin.Plugin.NewReleases.Tests.Support;
using Jellyfin.Plugin.NewReleases.ScheduledTasks;
using MediaBrowser.Model.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace Jellyfin.Plugin.NewReleases.Tests.Api;

/// <summary>Controller actions invoked directly with a real temp database; the ASP.NET pipeline (routing, `[Authorize]`) is not in the loop.</summary>
public sealed class ReleasesControllerTests : IAsyncLifetime
{
    private static readonly Guid Library = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Alice = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");
    private static readonly Guid Bob = Guid.Parse("bbbbbbbb-2222-2222-2222-222222222222");

    private readonly TimeProviderStub _clock = new(new DateTimeOffset(2026, 9, 6, 12, 0, 0, TimeSpan.Zero));
    private readonly PluginConfiguration _configuration = new();
    private readonly ITaskManager _tasks = Substitute.For<ITaskManager>();
    private TestDatabase _db = null!;

    public async Task InitializeAsync() => _db = await TestDatabase.CreateAsync(_clock);

    public async Task DisposeAsync() => await _db.DisposeAsync();

    private ReleasesController Controller(Guid caller, params Jellyfin.Database.Implementations.Entities.User[] users)
        => Build(ControllerContextFactory.ForUser(caller), users);

    /// <summary>Alice, signed in, with access to every library.</summary>
    private ReleasesController SignedInController() => Controller(Alice, ControllerContextFactory.User(Alice, allFolders: true));

    /// <summary>A caller authenticated with no user behind it: an API key, or a deleted user's token (004 research R1).</summary>
    private ReleasesController ControllerWithoutUser() => Build(ControllerContextFactory.ForCallerWithoutUser());

    private ReleasesController Build(ControllerContext context, params Jellyfin.Database.Implementations.Entities.User[] users)
        => new(_db.Releases, _db.Artists, _db.Archive, _db.Unfollowed, _db.SourceState, ControllerContextFactory.UserManager(users), _tasks, _clock, NullLogger<ReleasesController>.Instance, () => _configuration)
        {
            ControllerContext = context,
        };

    [Fact]
    public async Task GetReleases_ForACallerWithoutAUser_Is401()
    {
        var result = await ControllerWithoutUser().GetReleasesAsync(cancellationToken: CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result.Result);
    }

    private static readonly Guid OtherLibrary = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly DateTimeOffset Seeded = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Daft Punk with one release, fetched completely from MusicBrainz at the clock's current instant.</summary>
    private async Task SeedCheckedArtistAsync()
    {
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        var artist = (await _db.Artists.GetAllAsync(CancellationToken.None)).Single();
        await _db.Artists.SetFetchOutcomeAsync(artist.Id, "musicbrainz", FetchOutcome.Complete, 0, null, _clock.GetUtcNow(), CancellationToken.None);
    }

    /// <summary>Stores one artist in the given library with one Missing release per title (via the real repositories).</summary>
    private async Task<Guid> SeedArtistAsync(string name, Guid library, params (string Title, string? Date)[] releases)
    {
        var jellyfinId = Guid.NewGuid();
        var id = await _db.Artists.UpsertAsync(new LibraryArtistSnapshot("name:" + name.ToLowerInvariant(), jellyfinId, name, null, [library], []), CancellationToken.None);
        foreach (var (title, date) in releases)
        {
            var item = new CatalogueItem("rg-" + title.ToLowerInvariant().Replace(' ', '-'), title, "https://musicbrainz.org/release-group/x", ReleaseType.Album, [], date);
            await _db.Releases.UpsertFromSourceAsync(id, "musicbrainz", item, 1, Seeded, CancellationToken.None);
        }

        return jellyfinId;
    }

    private async Task<long> ArtistIdAsync(Guid jellyfinId) => (await _db.Artists.GetAllAsync(CancellationToken.None)).Single(a => a.JellyfinId == jellyfinId).Id;

    private static ListResponse Ok(ActionResult<ListResponse> result) => result.Value ?? (ListResponse)((ObjectResult)result.Result!).Value!;

    [Fact]
    public async Task GetReleases_FollowsTheCallersLibraryAccess()
    {
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        await SeedArtistAsync("Justice", OtherLibrary, ("Cross", "2007-06-11"));

        var everything = Ok(await SignedInController().GetReleasesAsync(cancellationToken: CancellationToken.None));
        var none = Ok(await Controller(Alice, ControllerContextFactory.User(Alice, allFolders: false, OtherLibrary)).GetReleasesAsync(cancellationToken: CancellationToken.None));
        var some = Ok(await Controller(Alice, ControllerContextFactory.User(Alice, allFolders: false, Library)).GetReleasesAsync(cancellationToken: CancellationToken.None));

        Assert.Equal(["Cross", "Discovery"], everything.Items.Select(i => i.Title));
        Assert.Equal(["Cross"], none.Items.Select(i => i.Title));
        Assert.Equal(["Discovery"], some.Items.Select(i => i.Title));
        Assert.Equal(1, some.Total);
    }

    [Fact]
    public async Task GetReleases_PassesFromTypeStateAndArtistToTheFilter()
    {
        var daftPunk = await SeedArtistAsync("Daft Punk", Library, ("On The Day", "2020-01-01"), ("Day Before", "2019-12-31"), ("Future One", "2027-01-01"));
        await SeedArtistAsync("Justice", Library, ("Cross", "2007-06-11"));
        await _db.ExecuteAsync("UPDATE release SET primary_type = 'EP' WHERE title = 'Cross'");
        var controller = SignedInController();

        Assert.Equal(["Future One", "On The Day"], Ok(await controller.GetReleasesAsync(from: "2020-01-01", cancellationToken: CancellationToken.None)).Items.Select(i => i.Title));
        Assert.Equal(["Cross"], Ok(await controller.GetReleasesAsync(type: "EP", cancellationToken: CancellationToken.None)).Items.Select(i => i.Title));
        Assert.Equal(["Future One"], Ok(await controller.GetReleasesAsync(state: "Upcoming", cancellationToken: CancellationToken.None)).Items.Select(i => i.Title));
        Assert.Equal(["Future One", "On The Day", "Day Before"], Ok(await controller.GetReleasesAsync(artistId: daftPunk, cancellationToken: CancellationToken.None)).Items.Select(i => i.Title));
    }

    private void TriggersAre(params TaskTriggerInfo[] triggers)
    {
        var worker = Substitute.For<IScheduledTaskWorker>();
        worker.ScheduledTask.Returns(new RefreshNewReleasesTask(null!, null!, null!, null!, null!, null!, [], null!, null!)); // only its type/key matter here
        worker.Triggers.Returns(triggers);
        _tasks.ScheduledTasks.Returns([worker]);
    }

    /// <summary>002 FR-001/FR-002/FR-004: the reported instant is the newest completed catalogue fetch, not a run's start or end.</summary>
    [Fact]
    public async Task GetReleases_ReportsTheNewestCompletedFetch_NotTheLastRunsStartOrEnd()
    {
        var controller = SignedInController();
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        var artist = (await _db.Artists.GetAllAsync(CancellationToken.None)).Single();
        var fetchedAt = _clock.GetUtcNow();
        await _db.Artists.SetFetchOutcomeAsync(artist.Id, "musicbrainz", FetchOutcome.Complete, 0, null, fetchedAt, CancellationToken.None);

        // A run that starts and ends later must not become the reported instant.
        _clock.Advance(TimeSpan.FromHours(1));
        var run = await _db.SourceState.StartRunAsync(CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(5));
        await _db.SourceState.FinishRunAsync(run, 1, 1, 0, 0, "Completed", CancellationToken.None);

        var list = Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None));
        Assert.Equal((true, fetchedAt), (list.HasStoredReleases, list.ReleasesLastCheckedAt));
    }

    /// <summary>001 FR-015 (R15): the refresh interval comes from the task's own trigger; 24 hours when none is readable.</summary>
    [Fact]
    public async Task GetReleases_RefreshIntervalFollowsTheTrigger()
    {
        var controller = SignedInController();

        TriggersAre(new TaskTriggerInfo { Type = TaskTriggerInfoType.DailyTrigger, TimeOfDayTicks = TimeSpan.FromHours(3).Ticks });
        Assert.Equal(24, Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).RefreshIntervalHours);

        TriggersAre(new TaskTriggerInfo { Type = TaskTriggerInfoType.IntervalTrigger, IntervalTicks = TimeSpan.FromHours(12).Ticks });
        Assert.Equal(12, Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).RefreshIntervalHours);

        _tasks.ScheduledTasks.Returns([]);
        Assert.Equal(24, Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).RefreshIntervalHours);
    }

    /// <summary>002 FR-011: every place reporting the age reports the same instant.</summary>
    [Fact]
    public async Task GetReleases_ListAndStatusReportTheSameInstant()
    {
        await SeedCheckedArtistAsync();
        var controller = SignedInController();

        var list = Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None));
        var status = (await controller.GetStatusAsync(CancellationToken.None)).Value!;

        Assert.Equal(_clock.GetUtcNow(), list.ReleasesLastCheckedAt);
        Assert.Equal((list.HasStoredReleases, list.ReleasesLastCheckedAt), (status.HasStoredReleases, status.ReleasesLastCheckedAt));
    }

    /// <summary>002 FR-011/FR-008: after a purge the fetch timestamp survives, and neither response may report it.</summary>
    [Fact]
    public async Task GetReleases_AfterAPurge_ListAndStatusBothReportNoInstant()
    {
        await SeedCheckedArtistAsync();
        await _db.Releases.PurgeAsync(CancellationToken.None);
        Assert.NotNull(await _db.Artists.GetReleasesLastCheckedAtAsync(_configuration.EnabledSourceIds(), CancellationToken.None));
        var controller = SignedInController();

        var list = Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None));
        var status = (await controller.GetStatusAsync(CancellationToken.None)).Value!;

        Assert.Equal(((DateTimeOffset?)null, (DateTimeOffset?)null), (list.ReleasesLastCheckedAt, status.ReleasesLastCheckedAt));
    }

    /// <summary>002 FR-008: the empty state follows stored releases, not run history — so a purge returns to it.</summary>
    [Fact]
    public async Task GetReleases_StoredReleasesFlagFollowsTheRows_NotWhetherARunCompleted()
    {
        var controller = SignedInController();
        var run = await _db.SourceState.StartRunAsync(CancellationToken.None);
        await _db.SourceState.FinishRunAsync(run, 1, 0, 0, 0, "Completed", CancellationToken.None);

        Assert.False(Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).HasStoredReleases);

        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        Assert.True(Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).HasStoredReleases);

        await _db.Releases.PurgeAsync(CancellationToken.None);
        Assert.False(Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).HasStoredReleases);
    }

    /// <summary>002 FR-008: a selection that hides every stored row is not the "waiting for its first refresh" state,
    /// and the age of the stored data is still stated.</summary>
    [Fact]
    public async Task GetReleases_FlagAndAgeHoldWhenTheSelectionHidesEveryRow()
    {
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        var artist = (await _db.Artists.GetAllAsync(CancellationToken.None)).Single();
        var fetchedAt = _clock.GetUtcNow();
        await _db.Artists.SetFetchOutcomeAsync(artist.Id, "musicbrainz", FetchOutcome.Complete, 0, null, fetchedAt, CancellationToken.None);

        var list = Ok(await SignedInController().GetReleasesAsync(type: "EP", cancellationToken: CancellationToken.None));

        Assert.Equal((0, true, (DateTimeOffset?)fetchedAt), (list.Items.Count, list.HasStoredReleases, list.ReleasesLastCheckedAt));
    }

    /// <summary>002 Edge Cases: releases on screen with nothing that confirmed them — show them, state no age.</summary>
    [Fact]
    public async Task GetReleases_ReleasesStoredButNoFetchEverCompleted_AreListedWithNoInstant()
    {
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        var run = await _db.SourceState.StartRunAsync(CancellationToken.None);
        await _db.SourceState.FinishRunAsync(run, 1, 1, 0, 0, "Completed", CancellationToken.None);

        var list = Ok(await SignedInController().GetReleasesAsync(cancellationToken: CancellationToken.None));

        Assert.Equal(["Discovery"], list.Items.Select(i => i.Title));
        Assert.True(list.HasStoredReleases);
        Assert.Null(list.ReleasesLastCheckedAt);
    }

    /// <summary>002 FR-002: disabling a source stops its past fetches counting, so the age can jump older.</summary>
    [Fact]
    public async Task GetReleases_DisablingTheNewestSource_FallsBackToTheNewestEnabledOne()
    {
        var older = new DateTimeOffset(2026, 9, 1, 3, 0, 0, TimeSpan.Zero);
        var newer = new DateTimeOffset(2026, 9, 6, 3, 0, 0, TimeSpan.Zero);
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        var artist = (await _db.Artists.GetAllAsync(CancellationToken.None)).Single();
        await _db.Artists.SetFetchOutcomeAsync(artist.Id, "musicbrainz", FetchOutcome.Complete, 0, null, older, CancellationToken.None);
        await _db.Artists.SetFetchOutcomeAsync(artist.Id, "deezer", FetchOutcome.Complete, 0, null, newer, CancellationToken.None);
        var controller = SignedInController();

        Assert.Equal(newer, Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).ReleasesLastCheckedAt);

        _configuration.DeezerEnabled = false;
        Assert.Equal(older, Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).ReleasesLastCheckedAt);

        _configuration.MusicBrainzEnabled = false;
        Assert.Null(Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).ReleasesLastCheckedAt);
    }

    [Fact]
    public async Task GetArtists_ReturnsOnlyArtistsInLibrariesTheCallerMayAccess()
    {
        await SeedArtistAsync("Daft Punk", Library);
        await SeedArtistAsync("Justice", OtherLibrary);

        var limited = await Controller(Alice, ControllerContextFactory.User(Alice, allFolders: false, Library)).GetArtistsAsync(CancellationToken.None);
        var all = await SignedInController().GetArtistsAsync(CancellationToken.None);

        Assert.Equal(["Daft Punk"], limited.Value!.Items.Select(a => a.Name));
        Assert.Equal(["Daft Punk", "Justice"], all.Value!.Items.Select(a => a.Name));
    }

    [Fact]
    public async Task GetArtists_ForACallerWithoutAUser_Is401()
    {
        var result = await ControllerWithoutUser().GetArtistsAsync(CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result.Result);
    }

    [Fact]
    public async Task Decisions_IgnoreAndHaveItStoreTheCallerAndClock_RestoreDeletes_EachReturns204()
    {
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"), ("Homework", "1997-01-20"));
        var controller = SignedInController();
        var ids = Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).Items.ToDictionary(i => i.Title, i => i.Id);

        Assert.IsType<NoContentResult>(await controller.IgnoreAsync(ids["Discovery"], CancellationToken.None));
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.IsType<NoContentResult>(await controller.HaveItAsync(ids["Homework"], CancellationToken.None));

        Assert.Equal(new Decision("name:daft punk", "discovery", DecisionKind.Ignore, Alice, _clock.GetUtcNow() - TimeSpan.FromMinutes(1)), await _db.Archive.GetAsync("name:daft punk", "discovery", CancellationToken.None));
        Assert.Equal(new Decision("name:daft punk", "homework", DecisionKind.HaveIt, Alice, _clock.GetUtcNow()), await _db.Archive.GetAsync("name:daft punk", "homework", CancellationToken.None));

        Assert.IsType<NoContentResult>(await controller.RestoreAsync(ids["Discovery"], CancellationToken.None));

        Assert.Null(await _db.Archive.GetAsync("name:daft punk", "discovery", CancellationToken.None));
        Assert.NotNull(await _db.Archive.GetAsync("name:daft punk", "homework", CancellationToken.None));
    }

    /// <summary>A non-empty id the host no longer knows: only possible when the user is deleted while the request is in flight (004 session 2026-10-04).</summary>
    [Fact]
    public async Task GetReleases_ForAUserDeletedMidRequest_Is401()
    {
        var result = await Controller(Bob, ControllerContextFactory.User(Alice, allFolders: true)).GetReleasesAsync(cancellationToken: CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result.Result);
    }

    /// <summary>FR-004: an endpoint that does not read the caller answers a caller with no user exactly as it answers a signed-in one.</summary>
    [Fact]
    public async Task GetStatus_ForACallerWithoutAUser_AnswersAsForASignedInCaller()
    {
        await SeedCheckedArtistAsync();
        var signedIn = (await SignedInController().GetStatusAsync(CancellationToken.None)).Value;

        var result = await ControllerWithoutUser().GetStatusAsync(CancellationToken.None);

        Assert.Equal(new StatusResponse(true, _clock.GetUtcNow(), 24, false), result.Value);
        Assert.Equal(signedIn, result.Value);
    }

    [Theory]
    [InlineData("Ignore")]
    [InlineData("HaveIt")]
    [InlineData("WantIt")]
    [InlineData("Restore")]
    public async Task EveryDecision_ForACallerWithoutAUser_Is401(string decision)
    {
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        var artist = (await _db.Artists.GetAllAsync(CancellationToken.None)).Single();
        var id = (await _db.Releases.GetByArtistAsync(artist.Id, CancellationToken.None)).Single().Id;
        var controller = ControllerWithoutUser();

        var result = decision switch
        {
            "Ignore" => await controller.IgnoreAsync(id, CancellationToken.None),
            "HaveIt" => await controller.HaveItAsync(id, CancellationToken.None),
            "WantIt" => await controller.WantItAsync(id, CancellationToken.None),
            "Restore" => await controller.RestoreAsync(id, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, "not a decision action"),
        };

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task Decisions_UnknownReleaseIs404_ReleaseOutsideTheCallersLibrariesIs403WithNothingWritten()
    {
        await SeedArtistAsync("Justice", OtherLibrary, ("Cross", "2007-06-11"));
        var crossId = Ok(await SignedInController().GetReleasesAsync(cancellationToken: CancellationToken.None)).Items.Single().Id;
        var limited = Controller(Alice, ControllerContextFactory.User(Alice, allFolders: false, Library));

        Assert.IsType<NotFoundResult>(await limited.IgnoreAsync(999_999, CancellationToken.None));
        Assert.IsType<ForbidResult>(await limited.IgnoreAsync(crossId, CancellationToken.None));
        Assert.IsType<ForbidResult>(await limited.WantItAsync(crossId, CancellationToken.None));
        Assert.IsType<ForbidResult>(await limited.RestoreAsync(crossId, CancellationToken.None));
        Assert.Equal(0L, await _db.ScalarAsync<long>("SELECT COUNT(*) FROM decision"));
    }

    [Fact]
    public async Task Decisions_AreSharedServerWide_ASecondUserSeesTheFirstUsersDecisionInTheArchive()
    {
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        var alice = SignedInController();
        var id = Ok(await alice.GetReleasesAsync(cancellationToken: CancellationToken.None)).Items.Single().Id;
        await alice.HaveItAsync(id, CancellationToken.None);

        var bob = Controller(Bob, ControllerContextFactory.User(Bob, allFolders: true));
        var list = Ok(await bob.GetReleasesAsync(cancellationToken: CancellationToken.None));
        var archive = Ok(await bob.GetReleasesAsync(archived: true, cancellationToken: CancellationToken.None));

        Assert.Empty(list.Items);
        var archived = Assert.Single(archive.Items);
        Assert.Equal(("Discovery", "HaveIt", _clock.GetUtcNow()), (archived.Title, archived.Archived!.Kind, archived.Archived.DecidedAt));
    }

    [Fact]
    public async Task WantIt_StoresTheCallerAndClock_ReplacesAnEarlierDecision_RestoreDeletesIt_Returns204()
    {
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        var controller = SignedInController();
        var id = Ok(await controller.GetReleasesAsync(cancellationToken: CancellationToken.None)).Items.Single().Id;
        await controller.IgnoreAsync(id, CancellationToken.None);

        Assert.IsType<NoContentResult>(await controller.WantItAsync(id, CancellationToken.None));

        Assert.Equal(new Decision("name:daft punk", "discovery", DecisionKind.WantIt, Alice, _clock.GetUtcNow()), await _db.Archive.GetAsync("name:daft punk", "discovery", CancellationToken.None));
        Assert.Equal(1L, await _db.ScalarAsync<long>("SELECT COUNT(*) FROM decision"));

        Assert.IsType<NoContentResult>(await controller.RestoreAsync(id, CancellationToken.None));

        Assert.Null(await _db.Archive.GetAsync("name:daft punk", "discovery", CancellationToken.None));
    }

    [Fact]
    public async Task WantIt_UnknownReleaseIs404()
    {
        Assert.IsType<NotFoundResult>(await SignedInController().WantItAsync(999_999, CancellationToken.None));
    }

    [Fact]
    public async Task GetReleases_Wanted_ListsWantItReleasesOnly_AndSharesThemWithEveryUser()
    {
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"), ("Homework", "1997-01-20"));
        var alice = SignedInController();
        var ids = Ok(await alice.GetReleasesAsync(cancellationToken: CancellationToken.None)).Items.ToDictionary(i => i.Title, i => i.Id);
        await alice.WantItAsync(ids["Discovery"], CancellationToken.None);

        var bob = Controller(Bob, ControllerContextFactory.User(Bob, allFolders: true));
        var list = Ok(await bob.GetReleasesAsync(cancellationToken: CancellationToken.None));
        var wanted = Ok(await bob.GetReleasesAsync(wanted: true, cancellationToken: CancellationToken.None));
        var archive = Ok(await bob.GetReleasesAsync(archived: true, cancellationToken: CancellationToken.None));

        Assert.Equal(["Homework"], list.Items.Select(i => i.Title));
        var row = Assert.Single(wanted.Items);
        Assert.Equal(("Discovery", null), (row.Title, row.Archived));
        Assert.Empty(archive.Items);
    }

    [Fact]
    public async Task GetReleases_Wanted_ShowsOnlyTheCallersLibraries()
    {
        await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        await SeedArtistAsync("Justice", OtherLibrary, ("Cross", "2007-06-11"));
        var all = SignedInController();
        foreach (var item in Ok(await all.GetReleasesAsync(cancellationToken: CancellationToken.None)).Items)
        {
            await all.WantItAsync(item.Id, CancellationToken.None);
        }

        var limited = Controller(Alice, ControllerContextFactory.User(Alice, allFolders: false, Library));

        Assert.Equal(["Discovery"], Ok(await limited.GetReleasesAsync(wanted: true, cancellationToken: CancellationToken.None)).Items.Select(i => i.Title));
        Assert.Equal(2, Ok(await all.GetReleasesAsync(wanted: true, cancellationToken: CancellationToken.None)).Items.Count);
    }

    [Fact]
    public async Task GetReleases_ArchivedAndWantedTogether_Is400()
    {
        var result = await SignedInController().GetReleasesAsync(archived: true, wanted: true, cancellationToken: CancellationToken.None);

        Assert.IsType<BadRequestResult>(result.Result);
    }

    /// <summary>Stores one release for a new artist from each (source, source release id) given, and lists it as Alice.</summary>
    private async Task<ReleaseDto> ListedWithSourcesAsync(params (string Source, string Id)[] entries)
    {
        var artist = await _db.Artists.UpsertAsync(new LibraryArtistSnapshot("name:daft punk", Guid.NewGuid(), "Daft Punk", null, [Library], []), CancellationToken.None);
        foreach (var (source, id) in entries)
        {
            await _db.Releases.UpsertFromSourceAsync(artist, source, new CatalogueItem(id, "Discovery", "https://example.org/" + id, ReleaseType.Album, [], "2001-03-12"), 1, Seeded, CancellationToken.None);
        }

        return Assert.Single(Ok(await SignedInController().GetReleasesAsync(cancellationToken: CancellationToken.None)).Items);
    }

    /// <summary>007 FR-006a: Deezer's cover first, then the Cover Art Archive's.</summary>
    [Fact]
    public async Task GetReleases_AReleaseAtBothSources_ListsTheDeezerCoverThenTheCoverArtArchiveCover()
    {
        var release = await ListedWithSourcesAsync(("musicbrainz", "rg-disc"), ("deezer", "302127"));

        Assert.Equal(["https://api.deezer.com/album/302127/image?size=medium", "https://coverartarchive.org/release-group/rg-disc/front-250"], release.Covers);
    }

    [Fact]
    public async Task GetReleases_ADeezerOnlyRelease_ListsExactlyItsDeezerCover()
    {
        var release = await ListedWithSourcesAsync(("deezer", "302127"));

        Assert.Equal(["https://api.deezer.com/album/302127/image?size=medium"], release.Covers);
    }

    [Fact]
    public async Task GetReleases_AMusicBrainzOnlyRelease_ListsExactlyItsCoverArtArchiveCover()
    {
        var release = await ListedWithSourcesAsync(("musicbrainz", "48117b90-a16e-34ca-a514-19c702df1158"));

        Assert.Equal(["https://coverartarchive.org/release-group/48117b90-a16e-34ca-a514-19c702df1158/front-250"], release.Covers);
    }

    /// <summary>The IDs come from third-party responses, so one carrying a reserved character must not reshape its URL.</summary>
    [Theory]
    [InlineData("deezer", "https://api.deezer.com/album/1%2F2%3Fx%3D3/image?size=medium")]
    [InlineData("musicbrainz", "https://coverartarchive.org/release-group/1%2F2%3Fx%3D3/front-250")]
    public async Task GetReleases_ASourceIdWithReservedCharacters_IsEscapedInItsCoverUrl(string source, string expected)
    {
        var release = await ListedWithSourcesAsync((source, "1/2?x=3"));

        Assert.Equal([expected], release.Covers);
    }

    /// <summary>007 FR-011: `covers` has its own order; `sources` keeps the one it had (by source id).</summary>
    [Fact]
    public async Task GetReleases_AddingCovers_KeepsTheSourcesInTheirExistingOrder()
    {
        var release = await ListedWithSourcesAsync(("musicbrainz", "rg-disc"), ("deezer", "302127"));

        Assert.Equal(["deezer", "musicbrainz"], release.Sources.Select(s => s.Source));
    }

    /// <summary>Stores one release with a MusicBrainz entry and an optional Deezer entry that each carry Listen addresses, and lists it as Alice.</summary>
    private async Task<ReleaseDto> ListedWithListenAsync(string[] musicBrainz, string[]? deezer)
    {
        var artist = await _db.Artists.UpsertAsync(new LibraryArtistSnapshot("name:daft punk", Guid.NewGuid(), "Daft Punk", null, [Library], []), CancellationToken.None);
        await _db.Releases.UpsertFromSourceAsync(artist, "musicbrainz", new CatalogueItem("rg-1", "Discovery", "https://musicbrainz.org/release-group/rg-1", ReleaseType.Album, [], "2001-03-12") { ListenUrls = musicBrainz }, 1, Seeded, CancellationToken.None);
        if (deezer is not null)
        {
            await _db.Releases.UpsertFromSourceAsync(artist, "deezer", new CatalogueItem("302127", "Discovery", "https://www.deezer.com/album/302127", ReleaseType.Album, [], "2001-03-12") { ListenUrls = deezer }, 1, Seeded, CancellationToken.None);
        }

        return Assert.Single(Ok(await SignedInController().GetReleasesAsync(cancellationToken: CancellationToken.None)).Items);
    }

    /// <summary>Spec 013 US1: one link per service in the fixed order; the Deezer entry's address is the Deezer link.</summary>
    [Fact]
    public async Task GetReleases_ListenLinks_OnePerServiceInOrder_TheDeezerEntrysAddressWins()
    {
        var release = await ListedWithListenAsync(["https://open.spotify.com/album/a", "https://artist.bandcamp.com/album/d", "https://www.deezer.com/album/999"], ["https://www.deezer.com/album/302127"]);

        Assert.Equal(
            [("Bandcamp", "https://artist.bandcamp.com/album/d"), ("Deezer", "https://www.deezer.com/album/302127"), ("Spotify", "https://open.spotify.com/album/a")],
            release.Listen.Select(l => (l.Service, l.Url)));
    }

    [Fact]
    public async Task GetReleases_ListenLinks_ADeezerOnlyRelease_HasItsDeezerLink()
    {
        var artist = await _db.Artists.UpsertAsync(new LibraryArtistSnapshot("name:sakuzyo", Guid.NewGuid(), "Sakuzyo", null, [Library], []), CancellationToken.None);
        await _db.Releases.UpsertFromSourceAsync(artist, "deezer", new CatalogueItem("77", "Cold Sea", "https://www.deezer.com/album/77", ReleaseType.Album, [], "2026-10-19") { ListenUrls = ["https://www.deezer.com/album/77"] }, 1, Seeded, CancellationToken.None);

        var release = Assert.Single(Ok(await SignedInController().GetReleasesAsync(cancellationToken: CancellationToken.None)).Items);

        Assert.Equal([new ListenLinkDto("Deezer", "https://www.deezer.com/album/77")], release.Listen);
    }

    [Fact]
    public async Task GetReleases_ListenLinks_AReleaseWithNoAddress_HasAnEmptyList_AndSourcesAndCoversAreUnchanged()
    {
        var release = await ListedWithListenAsync([], null);

        Assert.Empty(release.Listen);
        Assert.Equal(["musicbrainz"], release.Sources.Select(s => s.Source));
        Assert.Equal(["https://coverartarchive.org/release-group/rg-1/front-250"], release.Covers);
    }

    // ── Unfollow and Follow (spec 011) ───────────────────────────────────────────

    private async Task<string[]> UnfollowedKeysAsync() => (await _db.Unfollowed.GetKeysAsync(CancellationToken.None)).Order().ToArray();

    [Fact]
    public async Task Unfollow_StoresTheCallerAndClock_Returns204_AndIsIdempotent()
    {
        var artist = await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"));
        var controller = SignedInController();

        Assert.IsType<NoContentResult>(await controller.UnfollowAsync(await ArtistIdAsync(artist), CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.UnfollowAsync(await ArtistIdAsync(artist), CancellationToken.None));

        Assert.Equal(["name:daft punk"], await UnfollowedKeysAsync());
        Assert.Equal(Alice.ToString("D"), await _db.ScalarAsync<string>("SELECT user_id FROM unfollowed_artist"));
        Assert.Equal(_clock.GetUtcNow(), DateTimeOffset.Parse(await _db.ScalarAsync<string>("SELECT decided_at FROM unfollowed_artist") ?? string.Empty, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Unfollow_NamesTheArtistByStoredId_SoArtistsSharingAnEmptyJellyfinIdStayApart()
    {
        var first = await _db.Artists.UpsertAsync(new LibraryArtistSnapshot("name:tatu", Guid.Empty, "Tatu", null, [Library], []), CancellationToken.None);
        var second = await _db.Artists.UpsertAsync(new LibraryArtistSnapshot("name:alex ubago", Guid.Empty, "Alex Ubago", null, [Library], []), CancellationToken.None);

        Assert.IsType<NoContentResult>(await SignedInController().UnfollowAsync(second, CancellationToken.None));

        Assert.Equal(["name:alex ubago"], await UnfollowedKeysAsync());
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task UnfollowAndFollow_AnswerForACallerWithoutAUser401_AnUnknownArtist404_AnArtistOfALibraryTheCallerMaySee403_AndWriteNothing()
    {
        var hidden = await SeedArtistAsync("Justice", OtherLibrary, ("Cross", "2007-06-11"));
        var limited = Controller(Alice, ControllerContextFactory.User(Alice, allFolders: false, Library));

        Assert.IsType<UnauthorizedResult>(await ControllerWithoutUser().UnfollowAsync(await ArtistIdAsync(hidden), CancellationToken.None));
        Assert.IsType<UnauthorizedResult>(await ControllerWithoutUser().FollowAsync(await ArtistIdAsync(hidden), CancellationToken.None));
        Assert.IsType<NotFoundResult>(await limited.UnfollowAsync(999_999L, CancellationToken.None));
        Assert.IsType<NotFoundResult>(await limited.FollowAsync(999_999L, CancellationToken.None));
        Assert.IsType<ForbidResult>(await limited.UnfollowAsync(await ArtistIdAsync(hidden), CancellationToken.None));
        Assert.IsType<ForbidResult>(await limited.FollowAsync(await ArtistIdAsync(hidden), CancellationToken.None));

        Assert.Empty(await UnfollowedKeysAsync());

        await _db.Unfollowed.SetAsync("name:justice", Bob, _clock.GetUtcNow(), CancellationToken.None);
        Assert.IsType<ForbidResult>(await limited.FollowAsync(await ArtistIdAsync(hidden), CancellationToken.None));
        Assert.Equal(["name:justice"], await UnfollowedKeysAsync());
    }

    /// <summary>FR-005, FR-006, FR-013: the List drops the artist's undecided Releases; Want-it and Archive rows stay and carry the flag.</summary>
    [Fact]
    public async Task GetReleases_AfterUnfollow_TheListHidesUndecidedReleases_AndWantItAndArchiveRowsStayWithTheFlag()
    {
        var daftPunk = await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"), ("Homework", "1997-01-20"), ("Alive 2007", "2007-11-19"));
        await SeedArtistAsync("Justice", Library, ("Cross", "2007-06-11"));
        var alice = SignedInController();
        var ids = Ok(await alice.GetReleasesAsync(cancellationToken: CancellationToken.None)).Items.ToDictionary(i => i.Title, i => i.Id);
        await alice.WantItAsync(ids["Discovery"], CancellationToken.None);
        await alice.IgnoreAsync(ids["Homework"], CancellationToken.None);

        await alice.UnfollowAsync(await ArtistIdAsync(daftPunk), CancellationToken.None);

        var list = Ok(await alice.GetReleasesAsync(cancellationToken: CancellationToken.None));
        var wanted = Ok(await alice.GetReleasesAsync(wanted: true, cancellationToken: CancellationToken.None));
        var archive = Ok(await alice.GetReleasesAsync(archived: true, cancellationToken: CancellationToken.None));
        Assert.Equal(["Cross"], list.Items.Select(i => i.Title));
        Assert.All(list.Items, i => Assert.False(i.ArtistUnfollowed));
        Assert.Equal(["Discovery"], wanted.Items.Select(i => i.Title));
        Assert.True(wanted.Items.Single().ArtistUnfollowed);
        Assert.Equal(["Homework"], archive.Items.Select(i => i.Title));
        Assert.True(archive.Items.Single().ArtistUnfollowed);
        Assert.Empty(Ok(await alice.GetReleasesAsync(artistId: daftPunk, cancellationToken: CancellationToken.None)).Items); // the Artist filter on an unfollowed artist: no rows (FR-016)
    }

    /// <summary>FR-007, FR-006: Follow brings the undecided Releases back at once and changes no Release decision.</summary>
    [Fact]
    public async Task Follow_RemovesTheRow_ReturnsTheUndecidedReleasesToTheList_AndLeavesEveryReleaseDecisionAlone()
    {
        var daftPunk = await SeedArtistAsync("Daft Punk", Library, ("Discovery", "2001-03-12"), ("Homework", "1997-01-20"), ("Alive 2007", "2007-11-19"));
        var alice = SignedInController();
        var ids = Ok(await alice.GetReleasesAsync(cancellationToken: CancellationToken.None)).Items.ToDictionary(i => i.Title, i => i.Id);
        await alice.WantItAsync(ids["Discovery"], CancellationToken.None);
        await alice.IgnoreAsync(ids["Homework"], CancellationToken.None);
        var before = await _db.ColumnAsync<string>("SELECT artist_key || '|' || normalized_title || '|' || kind || '|' || user_id || '|' || decided_at FROM decision ORDER BY 1");
        await alice.UnfollowAsync(await ArtistIdAsync(daftPunk), CancellationToken.None);

        Assert.IsType<NoContentResult>(await alice.FollowAsync(await ArtistIdAsync(daftPunk), CancellationToken.None));
        Assert.IsType<NoContentResult>(await alice.FollowAsync(await ArtistIdAsync(daftPunk), CancellationToken.None)); // already followed: nothing happens

        Assert.Empty(await UnfollowedKeysAsync());
        Assert.Equal(["Alive 2007"], Ok(await alice.GetReleasesAsync(cancellationToken: CancellationToken.None)).Items.Select(i => i.Title));
        Assert.Equal(before, await _db.ColumnAsync<string>("SELECT artist_key || '|' || normalized_title || '|' || kind || '|' || user_id || '|' || decided_at FROM decision ORDER BY 1"));
    }

    [Fact]
    public async Task GetUnfollowedArtists_ListsUnfollowedLibraryArtistsTheCallerMaySee_SortedByName_AndOmitsAKeyWithNoLibraryArtist()
    {
        var zed = await SeedArtistAsync("Zed", Library, ("Z1", "2020-01-01"));
        var abba = await SeedArtistAsync("Abba", Library, ("A1", "2020-01-01"));
        var hidden = await SeedArtistAsync("Justice", OtherLibrary, ("Cross", "2007-06-11"));
        await SeedArtistAsync("Followed", Library, ("F1", "2020-01-01"));
        var all = SignedInController();
        foreach (var artist in new[] { zed, abba, hidden })
        {
            await all.UnfollowAsync(await ArtistIdAsync(artist), CancellationToken.None);
        }

        await _db.Unfollowed.SetAsync("name:gone", Alice, _clock.GetUtcNow(), CancellationToken.None); // left the library

        var everything = (await all.GetUnfollowedArtistsAsync(CancellationToken.None)).Value!;
        var some = (await Controller(Alice, ControllerContextFactory.User(Alice, allFolders: false, Library)).GetUnfollowedArtistsAsync(CancellationToken.None)).Value!;

        Assert.Equal(["Abba", "Justice", "Zed"], everything.Items.Select(i => i.Name));
        Assert.Equal(["Abba", "Zed"], some.Items.Select(i => i.Name));
        Assert.IsType<UnauthorizedResult>((await ControllerWithoutUser().GetUnfollowedArtistsAsync(CancellationToken.None)).Result);
    }

    /// <summary>FR-016: the Artist filter's suggestions still name every library artist, unfollowed ones included.</summary>
    [Fact]
    public async Task GetArtists_StillListsEveryLibraryArtist_UnfollowedOnesIncluded()
    {
        var quiet = await SeedArtistAsync("Quiet", Library, ("Q1", "2020-01-01"));
        await SeedArtistAsync("Loud", Library, ("L1", "2020-01-01"));
        var controller = SignedInController();
        await controller.UnfollowAsync(await ArtistIdAsync(quiet), CancellationToken.None);

        var artists = (await controller.GetArtistsAsync(CancellationToken.None)).Value!;

        Assert.Equal(["Loud", "Quiet"], artists.Items.Select(i => i.Name));
    }
}
