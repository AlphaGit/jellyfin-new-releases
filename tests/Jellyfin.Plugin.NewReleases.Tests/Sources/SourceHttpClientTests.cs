using System.Net;
using Jellyfin.Plugin.NewReleases.Configuration;
using Jellyfin.Plugin.NewReleases.Sources;
using Jellyfin.Plugin.NewReleases.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace Jellyfin.Plugin.NewReleases.Tests.Sources;

public sealed class SourceHttpClientTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 9, 6, 12, 0, 0, TimeSpan.Zero);
    private const string Deezer = "deezer";
    private const string Url = "https://api.deezer.com/artist/27/albums?index=0&limit=100";

    private readonly TimeProviderStub _clock = new(Start);
    private readonly StubHttpMessageHandler _http = new();
    private readonly PluginConfiguration _configuration = new();
    private TestDatabase _db = null!;

    public async Task InitializeAsync() => _db = await TestDatabase.CreateAsync(_clock);

    public async Task DisposeAsync() => await _db.DisposeAsync();

    private SourceHttpClient Client()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(SourceHttpClient.ClientName).Returns(_ => new HttpClient(_http, disposeHandler: false));
        return new SourceHttpClient(factory, _db.SourceState, _clock, NullLogger<SourceHttpClient>.Instance, () => _configuration);
    }

    [Fact]
    public async Task GetStringAsync_EveryRequestCarriesThePluginUserAgent()
    {
        _configuration.UserAgentContact = "ops@example.org";
        _http.AlwaysReturn(HttpStatusCode.OK, "{}");

        await Client().GetStringAsync(Deezer, Url, CancellationToken.None);

        var request = Assert.Single(_http.ReceivedRequests);
        Assert.Equal($"JellyfinNewReleases/{typeof(Plugin).Assembly.GetName().Version!.ToString(3)} ( ops@example.org )", request.Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task GetStringAsync_RecordsOneCallPerHttpRequestForThatSource()
    {
        _http.AlwaysReturn(HttpStatusCode.OK, "{}");
        var client = Client();

        await client.GetStringAsync(Deezer, Url, CancellationToken.None);
        await client.GetStringAsync(Deezer, Url, CancellationToken.None);

        var state = await _db.SourceState.GetAsync(Deezer, CancellationToken.None);
        Assert.NotNull(state);
        Assert.Equal(2, state.CallsToday);
        Assert.Null(await _db.SourceState.GetAsync("musicbrainz", CancellationToken.None));
    }

    private Task SpendBudgetAsync(string source, int calls)
        => _db.ExecuteAsync($"INSERT INTO source_state (source, calls_today, calls_day) VALUES ('{source}', {calls}, '{Start:yyyy-MM-dd}')");

    [Fact]
    public async Task GetStringAsync_LastUnitOfBudgetIsSent_ExhaustedBudgetThrowsWithoutSending()
    {
        _http.AlwaysReturn(HttpStatusCode.OK, "{}");
        var budget = SourceLimits.BySource[Deezer].DailyBudget;
        await SpendBudgetAsync(Deezer, budget - 1);
        var client = Client();

        await client.GetStringAsync(Deezer, Url, CancellationToken.None);
        Assert.Single(_http.ReceivedRequests);

        await Assert.ThrowsAsync<DailyBudgetExhaustedException>(() => client.GetStringAsync(Deezer, Url, CancellationToken.None));
        Assert.Single(_http.ReceivedRequests);
    }

    /// <summary>Drives a task that waits on the stub clock: advance in steps until it completes (bounded).</summary>
    private async Task<T> RunAdvancingAsync<T>(Task<T> task, TimeSpan step, int maxSteps = 20)
    {
        for (var i = 0; i < maxSteps && !task.IsCompleted; i++)
        {
            var created = _clock.TimersCreated;
            var fired = _clock.Advance(step);
            if (fired > 0)
            {
                // A timer fired: wait until its continuation finishes or registers its next timer, so a slow runner cannot be overtaken.
                // (A fixed pause here made this flaky on CI.) Bounded, so a continuation that never comes back is reported, not hung.
                var deadline = DateTime.UtcNow.AddSeconds(2);
                while (!task.IsCompleted && _clock.TimersCreated == created && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(1);
                }
            }
        }

        // A task still pending here is waiting on the stub clock forever: report it instead of hanging the run.
        return await task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    private static HttpResponseMessage Response(HttpStatusCode status, string body, int? retryAfterSeconds = null)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
        if (retryAfterSeconds is { } seconds)
        {
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        }

        return response;
    }

    [Fact]
    public async Task GetStringAsync_503WithRetryAfter_SetsNextAllowedAtWaitsRetriesAndReturnsTheLaterBody()
    {
        _http.OnUrlPattern(".*", (_, attempt) => attempt == 0 ? Response(HttpStatusCode.ServiceUnavailable, "busy", retryAfterSeconds: 2) : Response(HttpStatusCode.OK, "{\"ok\":true}"));
        var client = Client();

        var pending = client.GetStringAsync(Deezer, Url, CancellationToken.None);
        Assert.False(pending.IsCompleted);
        Assert.Equal(Start + TimeSpan.FromSeconds(2), (await _db.SourceState.GetAsync(Deezer, CancellationToken.None))!.NextAllowedAt);

        var body = await RunAdvancingAsync(pending, TimeSpan.FromSeconds(1));

        Assert.Equal("{\"ok\":true}", body);
        Assert.Equal(2, _http.ReceivedRequests.Count);
    }

    [Fact]
    public async Task GetStringAsync_Persistent500_RetriesThreeTimesWithBackoffThenThrows()
    {
        var sentAt = new List<DateTimeOffset>();
        _http.OnUrlPattern(".*", (_, _) => { sentAt.Add(_clock.GetUtcNow()); return Response(HttpStatusCode.InternalServerError, "boom"); });
        var client = Client();

        var pending = client.GetStringAsync(Deezer, Url, CancellationToken.None);
        await Assert.ThrowsAsync<HttpRequestException>(() => RunAdvancingAsync(pending, TimeSpan.FromSeconds(1), maxSteps: 30));

        Assert.Equal(4, _http.ReceivedRequests.Count);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(16)], sentAt.Zip(sentAt.Skip(1), (a, b) => b - a));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task GetStringAsync_ClientError_ThrowsImmediatelyWithoutRetry(HttpStatusCode status)
    {
        _http.AlwaysReturn(status, "nope");

        var pending = Client().GetStringAsync(Deezer, Url, CancellationToken.None);
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => RunAdvancingAsync(pending, TimeSpan.FromSeconds(1)));

        Assert.Equal(status, error.StatusCode);
        Assert.Single(_http.ReceivedRequests);
    }

    [Fact]
    public async Task GetStringAsync_FailureIncrementsConsecutiveFailures_LaterSuccessResetsThem()
    {
        var calls = 0;
        _http.OnUrlPattern(".*", (_, _) => ++calls <= 2 ? Response(HttpStatusCode.NotFound, "nope") : Response(HttpStatusCode.OK, "{}"));
        var client = Client();

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync(Deezer, Url, CancellationToken.None));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync(Deezer, Url, CancellationToken.None));
        Assert.Equal(2, (await _db.SourceState.GetAsync(Deezer, CancellationToken.None))!.ConsecutiveFailures);

        await client.GetStringAsync(Deezer, Url, CancellationToken.None);

        Assert.Equal(0, (await _db.SourceState.GetAsync(Deezer, CancellationToken.None))!.ConsecutiveFailures);
    }

    [Fact]
    public async Task IsAvailableAsync_FalseDuringCooldownOrBeforeNextAllowedAt_TrueOtherwise()
    {
        var client = Client();
        Assert.True(await client.IsAvailableAsync(Deezer, CancellationToken.None));

        await _db.SourceState.SetNextAllowedAtAsync(Deezer, Start + TimeSpan.FromSeconds(30), CancellationToken.None);
        Assert.False(await client.IsAvailableAsync(Deezer, CancellationToken.None));
        _clock.Advance(TimeSpan.FromSeconds(30));
        Assert.True(await client.IsAvailableAsync(Deezer, CancellationToken.None));

        for (var i = 0; i < SourceLimits.FailureThreshold; i++)
        {
            await _db.SourceState.RecordFailureAsync(Deezer, "boom", SourceLimits.FailureThreshold, SourceLimits.Cooldown, CancellationToken.None);
        }

        Assert.False(await client.IsAvailableAsync(Deezer, CancellationToken.None));
        _clock.Advance(SourceLimits.Cooldown);
        Assert.True(await client.IsAvailableAsync(Deezer, CancellationToken.None));
    }

    [Fact]
    public async Task GetStringAsync_UnknownSourceId_ThrowsArgumentException()
    {
        _http.AlwaysReturn(HttpStatusCode.OK, "{}");

        await Assert.ThrowsAsync<ArgumentException>(() => Client().GetStringAsync("bandcamp", Url, CancellationToken.None));
        Assert.Empty(_http.ReceivedRequests);
    }

    /// <summary>Real wall clock: <c>TokenBucketRateLimiter</c> replenishes on its own timer, so this test takes about one second.</summary>
    [Fact]
    public async Task GetStringAsync_TwoMusicBrainzRequests_AreAtLeastOneSecondApart()
    {
        _http.AlwaysReturn(HttpStatusCode.OK, "{}");
        var client = Client();
        const string musicBrainzUrl = "https://musicbrainz.org/ws/2/artist?query=artist:%22Daft%20Punk%22&limit=5&fmt=json";

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await client.GetStringAsync("musicbrainz", musicBrainzUrl, CancellationToken.None);
        await client.GetStringAsync("musicbrainz", musicBrainzUrl, CancellationToken.None);
        watch.Stop();

        Assert.Equal(2, _http.ReceivedRequests.Count);
        Assert.InRange(watch.Elapsed, TimeSpan.FromMilliseconds(900), TimeSpan.FromSeconds(5));
    }

    /// <summary>Sends 503 with the given Retry-After header once, then 200; returns the gap between the two requests.</summary>
    private async Task<TimeSpan> RetryGapAsync(System.Net.Http.Headers.RetryConditionHeaderValue? retryAfter)
    {
        var sentAt = new List<DateTimeOffset>();
        _http.OnUrlPattern(".*", (_, attempt) =>
        {
            sentAt.Add(_clock.GetUtcNow());
            var response = attempt == 0 ? Response(HttpStatusCode.ServiceUnavailable, "busy") : Response(HttpStatusCode.OK, "{}");
            response.Headers.RetryAfter = attempt == 0 ? retryAfter : null;
            return response;
        });

        await RunAdvancingAsync(Client().GetStringAsync(Deezer, Url, CancellationToken.None), TimeSpan.FromMilliseconds(100));
        return sentAt[1] - sentAt[0];
    }

    private async Task<DateTimeOffset?> NextAllowedAtAsync() => (await _db.SourceState.GetAsync(Deezer, CancellationToken.None))?.NextAllowedAt;

    /// <summary>009 US3-AS1, FR-006: "retry after 0 s" does not replace the backoff, and sets no floor.</summary>
    [Fact]
    public async Task GetStringAsync_RetryAfterZero_WaitsTheBackoff_SetsNoFloor()
    {
        var gap = await RetryGapAsync(new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero));

        Assert.Equal(SourceLimits.RetryBackoffs[0], gap);
        Assert.Null(await NextAllowedAtAsync());
    }

    /// <summary>009 US3-AS2, FR-007: a hint longer than the backoff is honoured and becomes the floor.</summary>
    [Fact]
    public async Task GetStringAsync_RetryAfterLongerThanTheBackoff_WaitsTheHint_SetsTheFloor()
    {
        var gap = await RetryGapAsync(new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(2)));

        Assert.Equal(TimeSpan.FromSeconds(2), gap);
        Assert.Equal(Start + TimeSpan.FromSeconds(2), await NextAllowedAtAsync());
    }

    /// <summary>009 US3-AS3: a hint dated in the past waits the backoff and does not fail.</summary>
    [Fact]
    public async Task GetStringAsync_RetryAfterDateInThePast_WaitsTheBackoff_SetsNoFloor()
    {
        var gap = await RetryGapAsync(new System.Net.Http.Headers.RetryConditionHeaderValue(Start - TimeSpan.FromMinutes(1)));

        Assert.Equal(SourceLimits.RetryBackoffs[0], gap);
        Assert.Null(await NextAllowedAtAsync());
    }

    /// <summary>009 US3-AS4: no hint waits the backoff, as before.</summary>
    [Fact]
    public async Task GetStringAsync_NoRetryAfter_WaitsTheBackoff()
    {
        Assert.Equal(SourceLimits.RetryBackoffs[0], await RetryGapAsync(null));
    }
}
