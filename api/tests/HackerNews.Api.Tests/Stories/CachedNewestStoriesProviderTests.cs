using HackerNews.Api.Client;
using HackerNews.Api.Stories;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Tests.Stories;

public sealed class CachedNewestStoriesProviderTests : IDisposable
{
    private readonly FakeHackerNewsClient _client = new();
    private readonly ServiceProvider _services = new ServiceCollection().AddHybridCache().Services.BuildServiceProvider();
    private readonly HybridCache _cache;
    private readonly CachedNewestStoriesProvider _provider;

    public CachedNewestStoriesProviderTests()
    {
        _cache = _services.GetRequiredService<HybridCache>();
        _provider = new CachedNewestStoriesProvider(_client, _cache, Options.Create(new HackerNewsOptions()));
    }

    public void Dispose() => _services.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Returns_stories_in_hacker_news_order()
    {
        foreach (var id in Enumerable.Range(1, 100).Reverse())
        {
            _client.AddStory(id, $"Story {id}");
        }

        var stories = await _provider.GetNewestStoriesAsync(Token);

        Assert.Equal(_client.NewestIds, stories.Select(story => story.Id));
    }

    [Fact]
    public async Task Leaves_out_items_that_are_not_readable_stories()
    {
        _client.AddStory(1, "Kept");
        _client.AddStory(2, "Deleted");
        _client.Items[2] = _client.Items[2] with { Deleted = true };
        _client.NewestIds.Add(3);
        _client.AddStory(4, "Also kept", url: null);

        var stories = await _provider.GetNewestStoriesAsync(Token);

        Assert.Equal([1, 4], stories.Select(story => story.Id));
        Assert.Null(stories[1].Url);
    }

    [Fact]
    public async Task Never_has_more_item_requests_open_than_the_configured_limit()
    {
        foreach (var id in Enumerable.Range(1, 40))
        {
            _client.AddStory(id, $"Story {id}");
        }

        _client.ItemDelay = TimeSpan.FromMilliseconds(20);
        var options = Options.Create(new HackerNewsOptions { MaxConcurrentRequests = 2 });

        await new CachedNewestStoriesProvider(_client, _cache, options).GetNewestStoriesAsync(Token);

        Assert.Equal(2, _client.MostItemsInFlight);
    }

    [Fact]
    public async Task Serves_repeat_calls_from_the_cache()
    {
        _client.AddStory(1, "One");
        _client.AddStory(2, "Two");

        var first = await _provider.GetNewestStoriesAsync(Token);
        var second = await _provider.GetNewestStoriesAsync(Token);

        Assert.Same(first, second);
        Assert.Equal(1, _client.IdRequests);
        Assert.Equal(2, _client.ItemRequests.Count);
    }

    [Fact]
    public async Task Invalidating_reads_the_list_and_the_named_stories_again_and_no_others()
    {
        _client.AddStory(1, "One");
        _client.AddStory(2, "Two");
        await _provider.GetNewestStoriesAsync(Token);
        _client.Items[2] = _client.Items[2] with { Score = 9 };
        _client.Items[1] = _client.Items[1] with { Score = 9 };

        await _provider.InvalidateAsync([2], Token);
        var stories = await _provider.GetNewestStoriesAsync(Token);

        Assert.Equal([0, 9], stories.Select(story => story.Score));
        Assert.Equal(2, _client.IdRequests);
        Assert.Equal([1, 2, 2], _client.ItemRequests.Order());
    }

    [Fact]
    public async Task A_story_listed_before_its_item_exists_appears_on_the_next_read()
    {
        // Hacker News adds an id to the list a moment before the item itself can be read.
        _client.AddStory(1, "Old");
        _client.NewestIds.Insert(0, 2);
        Assert.Equal([1], (await _provider.GetNewestStoriesAsync(Token)).Select(story => story.Id));

        _client.AddStory(2, "Just posted");
        _client.NewestIds.RemoveAll(id => id == 2);
        _client.NewestIds.Insert(0, 2);

        // Nothing is invalidated by hand: a list with a story missing is not kept.
        Assert.Equal([2, 1], (await _provider.GetNewestStoriesAsync(Token)).Select(story => story.Id));
        Assert.Equal(1, _client.ItemRequests.Count(id => id == 1));
    }

    [Fact]
    public async Task A_complete_list_is_kept_and_not_built_again()
    {
        _client.AddStory(1, "Old");
        await _provider.GetNewestStoriesAsync(Token);

        await _provider.GetNewestStoriesAsync(Token);

        Assert.Equal(1, _client.IdRequests);
    }

    [Fact]
    public async Task A_deleted_story_is_remembered_and_not_asked_for_again()
    {
        _client.AddStory(1, "Kept");
        _client.AddStory(2, "Deleted");
        _client.Items[2] = _client.Items[2] with { Deleted = true };
        await _provider.GetNewestStoriesAsync(Token);

        await _provider.InvalidateAsync([], Token);
        await _provider.GetNewestStoriesAsync(Token);

        Assert.Equal([1, 2], _client.ItemRequests.Order());
    }

    [Fact]
    public async Task Returns_the_front_page_in_its_ranking_and_shares_stories_with_the_newest_list()
    {
        _client.AddStory(1, "One");
        _client.AddStory(2, "Two");
        _client.Items[3] = _client.Items[1] with { Id = 3, Title = "Old but popular" };
        _client.TopIds.AddRange([3, 1]);
        await _provider.GetNewestStoriesAsync(Token);

        var top = await _provider.GetTopStoriesAsync(Token);
        await _provider.GetTopStoriesAsync(Token);

        Assert.Equal([3, 1], top.Select(story => story.Id));
        Assert.Equal(1, _client.TopIdRequests);
        Assert.Equal([1, 2, 3], _client.ItemRequests.Order());
    }

    [Fact]
    public async Task Invalidating_reads_the_front_page_again_too()
    {
        _client.AddStory(1, "One");
        _client.TopIds.Add(1);
        await _provider.GetTopStoriesAsync(Token);
        _client.Items[1] = _client.Items[1] with { Score = 9 };

        await _provider.InvalidateAsync([1], Token);

        Assert.Equal(9, (await _provider.GetTopStoriesAsync(Token)).Single().Score);
        Assert.Equal(2, _client.TopIdRequests);
    }

    [Fact]
    public async Task Invalidating_no_stories_still_reads_the_list_again()
    {
        _client.AddStory(1, "One");
        await _provider.GetNewestStoriesAsync(Token);
        _client.AddStory(2, "Two");

        await _provider.InvalidateAsync([], Token);
        var stories = await _provider.GetNewestStoriesAsync(Token);

        Assert.Equal([1, 2], stories.Select(story => story.Id));
        Assert.Equal([1, 2], _client.ItemRequests.Order());
    }

    [Fact]
    public async Task Concurrent_callers_share_one_load()
    {
        _client.AddStory(1, "One");
        _client.Gate = new TaskCompletionSource();

        var calls = Enumerable.Range(0, 10)
            .Select(_ => _provider.GetNewestStoriesAsync(Token))
            .ToArray();
        _client.Gate.SetResult();
        var results = await Task.WhenAll(calls);

        Assert.Equal(1, _client.IdRequests);
        Assert.Single(_client.ItemRequests);
        Assert.All(results, stories => Assert.Equal([1], stories.Select(story => story.Id)));
    }

    [Fact]
    public async Task Refreshing_the_list_only_fetches_stories_not_seen_before()
    {
        _client.AddStory(1, "One");
        _client.AddStory(2, "Two");
        await _provider.GetNewestStoriesAsync(Token);

        _client.NewestIds.Insert(0, 3);
        _client.Items[3] = new HackerNewsItem(3, "story", "Three");
        await ExpireNewestStoriesAsync();
        var refreshed = await _provider.GetNewestStoriesAsync(Token);

        Assert.Equal([3, 1, 2], refreshed.Select(story => story.Id));
        Assert.Equal(2, _client.IdRequests);
        Assert.Equal([1, 2, 3], _client.ItemRequests.Order());
    }

    [Fact]
    public async Task Does_not_cache_a_failed_load()
    {
        _client.AddStory(1, "One");
        _client.Failure = new HackerNewsUnavailableException("down", new HttpRequestException());

        await Assert.ThrowsAsync<HackerNewsUnavailableException>(() => _provider.GetNewestStoriesAsync(Token));

        _client.Failure = null;
        var stories = await _provider.GetNewestStoriesAsync(Token);

        Assert.Single(stories);
    }

    [Fact]
    public async Task Does_not_cache_a_load_that_failed_on_one_story()
    {
        _client.AddStory(1, "One");
        _client.AddStory(2, "Two");
        _client.ItemFailures[2] = new HackerNewsUnavailableException("down", new HttpRequestException());

        await Assert.ThrowsAsync<HackerNewsUnavailableException>(() => _provider.GetNewestStoriesAsync(Token));

        _client.ItemFailures.Clear();
        var stories = await _provider.GetNewestStoriesAsync(Token);

        Assert.Equal([1, 2], stories.Select(story => story.Id));
        Assert.Equal(2, _client.ItemRequests.Count(id => id == 2));
    }

    [Fact]
    public async Task A_caller_that_cancels_does_not_break_the_load_for_others()
    {
        _client.AddStory(1, "One");
        _client.Gate = new TaskCompletionSource();
        var otherRequest = new CachedNewestStoriesProvider(_client, _cache, Options.Create(new HackerNewsOptions()));
        using var impatient = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var cancelled = _provider.GetNewestStoriesAsync(impatient.Token);
        var patient = otherRequest.GetNewestStoriesAsync(Token);
        await impatient.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        _client.Gate.SetResult();
        var stories = await patient;

        Assert.Equal([1], stories.Select(story => story.Id));
        Assert.Equal(1, _client.IdRequests);
    }

    [Fact]
    public async Task A_cancelled_load_is_not_cached()
    {
        _client.AddStory(1, "One");
        _client.Gate = new TaskCompletionSource();
        using var impatient = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var cancelled = _provider.GetNewestStoriesAsync(impatient.Token);
        await impatient.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);

        _client.Gate = null;
        var stories = await _provider.GetNewestStoriesAsync(Token);

        Assert.Equal([1], stories.Select(story => story.Id));
    }

    private ValueTask ExpireNewestStoriesAsync() =>
        _cache.RemoveAsync(CachedNewestStoriesProvider.NewestStoriesKey, Token);
}
