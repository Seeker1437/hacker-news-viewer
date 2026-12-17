using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using HackerNews.Api.Client;
using HackerNews.Api.Live;
using HackerNews.Api.Tests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace HackerNews.Api.IntegrationTests;

/// <summary>
/// Runs the real application with Hacker News' change streams stubbed, and reads the
/// application's own event stream the way a page does.
/// </summary>
public sealed class LiveUpdatesApiTests : IDisposable
{
    private const string NewStories = "/v0/newstories.json";
    private const string Updates = "/v0/updates.json";

    private readonly StubHackerNewsHandler _hackerNews = new();
    private readonly StubStreamHandler _streams = new();
    private readonly List<IDisposable> _disposables = [];

    public LiveUpdatesApiTests()
    {
        SetStory(1, score: 1, comments: 0);
        SetStory(2, score: 1, comments: 0);
        _hackerNews.NewestIds = [2, 1];
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> CreateFactory(bool liveUpdates = true)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("HackerNews:BaseAddress", StubHackerNewsHandler.BaseAddress.ToString());
            builder.UseSetting("HackerNews:LiveUpdates", liveUpdates.ToString());
            // Long enough that only the streams, never expiry or the timer, can explain a fresh answer.
            builder.UseSetting("HackerNews:NewestStoriesCacheDuration", "01:00:00");
            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient<IHackerNewsClient, HackerNewsClient>().ConfigurePrimaryHttpMessageHandler(() => _hackerNews);
                services.AddHttpClient<HackerNewsStream>().ConfigurePrimaryHttpMessageHandler(() => _streams);
            });
        });
        _disposables.Add(factory);
        return factory;
    }

    private void SetStory(int id, int score, int comments) =>
        _hackerNews.ItemJson[id] = JsonSerializer.Serialize(new
        {
            id,
            type = "story",
            title = $"Story {id}",
            time = 1_700_000_000 + id,
            score,
            descendants = comments,
        });

    private async Task<IAsyncEnumerator<SseItem<string>>> OpenEventsAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/stories/events", HttpCompletionOption.ResponseHeadersRead, Token);
        _disposables.Add(response);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

        var events = SseParser.Create(await response.Content.ReadAsStreamAsync(Token)).EnumerateAsync(Token).GetAsyncEnumerator();
        Assert.True(await events.MoveNextAsync());
        Assert.Equal(("ping", "{}"), (events.Current.EventType, events.Current.Data));
        return events;
    }

    /// <summary>
    /// The next event that is not a keep-alive. The upstream notice is repeated until it lands,
    /// because the application may still be doing its first read of the feed when a test begins.
    /// </summary>
    private static async Task<SseItem<string>> NextAsync(IAsyncEnumerator<SseItem<string>> events, Func<Task> notify)
    {
        using var landed = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var notifying = Task.Run(async () =>
        {
            while (!landed.IsCancellationRequested)
            {
                await notify();
                await Task.Delay(50, landed.Token).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }, Token);

        try
        {
            do
            {
                Assert.True(await events.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20), Token));
            }
            while (events.Current.EventType == "ping");

            return events.Current;
        }
        finally
        {
            await landed.CancelAsync();
            await notifying;
        }
    }

    [Fact]
    public async Task Tells_the_page_a_story_has_new_counts_and_serves_them_at_once()
    {
        using var client = CreateFactory().CreateClient();
        var before = await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        Assert.Equal(1, before.GetProperty("items")[0].GetProperty("score").GetInt32());
        await using var events = await OpenEventsAsync(client);

        SetStory(2, score: 5, comments: 3);
        var changed = await NextAsync(events, () => _streams.PutAsync(Updates, """{"items":[2,999],"profiles":["pg"]}"""));

        Assert.Equal(("story", """{"id":2,"score":5,"comments":3}"""), (changed.EventType, changed.Data));
        var after = await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        Assert.Equal(5, after.GetProperty("items")[0].GetProperty("score").GetInt32());
        Assert.Equal(1, _hackerNews.RequestCount("/v0/item/1.json"));
    }

    [Fact]
    public async Task Tells_the_page_about_new_counts_on_a_front_page_story_that_is_not_among_the_newest()
    {
        SetStory(77, score: 100, comments: 40);
        _hackerNews.TopIds = [77];
        using var client = CreateFactory().CreateClient();
        var before = await client.GetFromJsonAsync<JsonElement>("/api/stories?feed=top", Token);
        Assert.Equal(100, before.GetProperty("items")[0].GetProperty("score").GetInt32());
        await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        await using var events = await OpenEventsAsync(client);

        SetStory(77, score: 101, comments: 40);
        var changed = await NextAsync(events, () => _streams.PutAsync(Updates, """{"items":[77],"profiles":[]}"""));

        Assert.Equal(("story", """{"id":77,"score":101,"comments":40}"""), (changed.EventType, changed.Data));
    }

    [Fact]
    public async Task Tells_the_page_a_story_has_arrived_and_serves_it_at_once()
    {
        using var client = CreateFactory().CreateClient();
        await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        await using var events = await OpenEventsAsync(client);

        SetStory(3, score: 1, comments: 0);
        _hackerNews.NewestIds = [3, 2, 1];
        var arrived = await NextAsync(events, () => _streams.PutAsync(NewStories, "[3,2,1]"));

        Assert.Equal(("newest", """{"newest":3}"""), (arrived.EventType, arrived.Data));
        var after = await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        Assert.Equal(3, after.GetProperty("items")[0].GetProperty("id").GetInt32());

        // The notice carries the whole list. Stories already known are not fetched again for it.
        Assert.Equal(1, _hackerNews.RequestCount("/v0/item/1.json"));
        Assert.Equal(1, _hackerNews.RequestCount("/v0/item/2.json"));
    }

    [Fact]
    public async Task A_story_listed_before_it_can_be_read_is_announced_once_it_can()
    {
        using var client = CreateFactory().CreateClient();
        await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        await using var events = await OpenEventsAsync(client);

        // Listed, but the item itself answers null for now.
        _hackerNews.NewestIds = [3, 2, 1];
        await _streams.PutAsync(NewStories, "[3,2,1]");
        for (var attempt = 0; attempt < 200 && _hackerNews.RequestCount("/v0/item/3.json") == 0; attempt++)
        {
            await Task.Delay(20, Token);
        }

        // No further notice comes. The watcher looks again by itself a moment later.
        SetStory(3, score: 1, comments: 0);
        Assert.True(await events.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20), Token));

        Assert.Equal(("newest", """{"newest":3}"""), (events.Current.EventType, events.Current.Data));
    }

    [Fact]
    public async Task Turns_a_page_away_when_every_live_update_place_is_taken()
    {
        using var client = CreateFactory()
            .WithWebHostBuilder(builder => builder.UseSetting("HackerNews:MaxLiveConnections", "1"))
            .CreateClient();
        await using var first = await OpenEventsAsync(client);

        using var second = await client.GetAsync("/api/stories/events", HttpCompletionOption.ResponseHeadersRead, Token);

        Assert.Equal(System.Net.HttpStatusCode.ServiceUnavailable, second.StatusCode);
        Assert.Equal("application/problem+json", second.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromSeconds(30), second.Headers.RetryAfter?.Delta);
    }

    [Fact]
    public async Task Says_nothing_when_the_changed_items_are_not_in_the_feed()
    {
        using var client = CreateFactory().CreateClient();
        await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        await using var events = await OpenEventsAsync(client);

        SetStory(2, score: 5, comments: 0);
        await _streams.PutAsync(Updates, """{"items":[998,999]}""");
        await _streams.PutAsync(Updates, """{"items":[998,999]}""");
        SetStory(1, score: 7, comments: 0);
        var changed = await NextAsync(events, () => _streams.PutAsync(Updates, """{"items":[1]}"""));

        // Story 2 changed upstream too, but no notice named it, so its cached copy stands.
        Assert.Equal(("story", """{"id":1,"score":7,"comments":0}"""), (changed.EventType, changed.Data));
        Assert.Equal(1, _hackerNews.RequestCount("/v0/item/2.json"));
    }

    [Fact]
    public async Task Reconnects_when_a_stream_cannot_be_opened()
    {
        _streams.FailuresBeforeAnswering = 2;
        using var client = CreateFactory().CreateClient();
        await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        await using var events = await OpenEventsAsync(client);

        SetStory(2, score: 4, comments: 0);
        var changed = await NextAsync(events, () => _streams.PutAsync(Updates, """{"items":[2]}"""));

        Assert.Equal("story", changed.EventType);
        Assert.True(_streams.Requests.Count >= 4);
    }

    [Fact]
    public async Task Forgets_a_page_that_goes_away()
    {
        var factory = CreateFactory();
        var broadcaster = factory.Services.GetRequiredService<FeedBroadcaster>();
        using var client = factory.CreateClient();
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(Token);

        using (var response = await client.GetAsync("/api/stories/events", HttpCompletionOption.ResponseHeadersRead, leaving.Token))
        {
            Assert.Equal(1, broadcaster.SubscriberCount);
            await leaving.CancelAsync();
        }

        for (var attempt = 0; attempt < 100 && broadcaster.SubscriberCount > 0; attempt++)
        {
            await Task.Delay(20, Token);
        }

        Assert.Equal(0, broadcaster.SubscriberCount);
    }

    [Fact]
    public async Task Opens_no_stream_when_live_updates_are_off_and_still_answers_pages()
    {
        using var client = CreateFactory(liveUpdates: false).CreateClient();

        await using var events = await OpenEventsAsync(client);
        await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);

        Assert.Empty(_streams.Requests);
    }
}
