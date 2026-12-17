using HackerNews.Api.Client;
using HackerNews.Api.Stories;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Tests.Stories;

public sealed class StoryCommentsTests : IDisposable
{
    private readonly FakeHackerNewsClient _client = new();
    private readonly ServiceProvider _services = new ServiceCollection().AddHybridCache().Services.BuildServiceProvider();
    private readonly CachedNewestStoriesProvider _provider;
    private readonly StoryComments _comments;

    public StoryCommentsTests()
    {
        var cache = _services.GetRequiredService<HybridCache>();
        var options = Options.Create(new HackerNewsOptions());
        _provider = new CachedNewestStoriesProvider(_client, cache, options);
        _comments = new StoryComments(_provider, _client, cache, options);
    }

    public void Dispose() => _services.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void AddStory(int id, params int[] kids)
    {
        _client.AddStory(id, $"Story {id}");
        _client.Items[id] = _client.Items[id] with { Kids = kids, Descendants = 42 };
    }

    private void AddComment(int id, string? text = null, params int[] kids) =>
        _client.Items[id] = new HackerNewsItem(id, "comment", By: $"user{id}", Time: 1_700_000_000, Text: text ?? $"Comment {id}", Kids: kids);

    private async Task<CommentPage> GetAsync(int storyId = 1, int threads = StoryComments.DefaultThreads) =>
        Assert.IsType<CommentPage>(await _comments.GetAsync(storyId, threads, Token));

    [Fact]
    public async Task Returns_the_first_threads_in_hacker_news_order_and_counts_the_rest()
    {
        AddStory(1, 30, 10, 20, 40);
        foreach (var id in new[] { 10, 20, 30, 40 })
        {
            AddComment(id);
        }

        var page = await GetAsync(threads: 3);

        Assert.Equal([30, 10, 20], page.Items.Select(comment => comment.Id));
        Assert.Equal(4, page.Threads);
        Assert.Equal(42, page.Total);
        Assert.DoesNotContain(40, _client.ItemRequests);
    }

    [Fact]
    public async Task Nests_replies_under_their_parents_and_counts_those_it_does_not_read()
    {
        AddStory(1, 10);
        AddComment(10, kids: [11, 12, 13]);
        AddComment(11, kids: [111]);
        AddComment(12);
        AddComment(13);
        AddComment(111, kids: [1111]);
        AddComment(1111);

        var thread = Assert.Single((await GetAsync()).Items);

        Assert.Equal([11, 12], thread.Replies.Select(reply => reply.Id));
        Assert.Equal(1, thread.MoreReplies);
        var deepest = Assert.Single(thread.Replies[0].Replies);
        Assert.Equal(111, deepest.Id);
        Assert.Empty(deepest.Replies);
        Assert.Equal(1, deepest.MoreReplies);
        Assert.DoesNotContain(13, _client.ItemRequests);
        Assert.DoesNotContain(1111, _client.ItemRequests);
    }

    [Fact]
    public async Task Returns_text_as_plain_paragraphs()
    {
        AddStory(1, 10);
        AddComment(10, "First &amp; <i>foremost</i>.<p>See <a href=\"https://example.com/x\">https://example.com/x</a><p><script>alert(1)</script>");

        var comment = Assert.Single((await GetAsync()).Items);

        Assert.Equal(["First & foremost.", "See https://example.com/x", "alert(1)"], comment.Text);
        Assert.False(comment.Truncated);
        Assert.Equal("user10", comment.By);
    }

    [Fact]
    public async Task Cuts_a_very_long_comment_short_and_says_so()
    {
        AddStory(1, 10);
        AddComment(10, string.Join(' ', Enumerable.Repeat("word", 1000)));

        var comment = Assert.Single((await GetAsync()).Items);

        Assert.True(comment.Truncated);
        Assert.InRange(comment.Text.Sum(paragraph => paragraph.Length), 1, StoryComments.MaxTextLength);
        Assert.EndsWith("…", comment.Text[^1]);
    }

    [Fact]
    public async Task Leaves_out_a_deleted_comment_unless_it_has_replies_to_show()
    {
        AddStory(1, 10, 20, 30);
        AddComment(10);
        _client.Items[10] = _client.Items[10] with { Deleted = true };
        AddComment(20, "Secret", 21);
        _client.Items[20] = _client.Items[20] with { Dead = true };
        AddComment(21);

        var kept = Assert.Single((await GetAsync()).Items);

        Assert.Equal(20, kept.Id);
        Assert.Null(kept.By);
        Assert.Empty(kept.Text);
        Assert.Equal(21, Assert.Single(kept.Replies).Id);
    }

    [Fact]
    public async Task Knows_nothing_about_a_story_that_is_on_neither_list()
    {
        _client.Items[99] = new HackerNewsItem(99, "story", "Unlisted", Kids: [10]);
        AddComment(10);

        Assert.Null(await _comments.GetAsync(99, StoryComments.DefaultThreads, Token));
        Assert.DoesNotContain(10, _client.ItemRequests);
    }

    [Fact]
    public async Task Finds_a_story_that_is_only_on_the_front_page()
    {
        _client.TopIds.Add(7);
        _client.Items[7] = new HackerNewsItem(7, "story", "Popular", By: "author", Time: 1_700_000_000, Kids: [10]);
        AddComment(10);

        Assert.Equal(10, Assert.Single((await GetAsync(storyId: 7)).Items).Id);
    }

    [Fact]
    public async Task Reads_a_discussion_once_until_the_story_is_said_to_have_changed()
    {
        AddStory(1, 10);
        AddComment(10);

        await GetAsync();
        await GetAsync();
        Assert.Single(_client.ItemRequests, id => id == 10);

        _client.Items[1] = _client.Items[1] with { Kids = [20, 10] };
        AddComment(20);
        await _provider.InvalidateAsync([1], Token);

        Assert.Equal([20, 10], (await GetAsync()).Items.Select(comment => comment.Id));
    }

    [Fact]
    public async Task Has_no_threads_for_a_story_nobody_has_commented_on()
    {
        _client.AddStory(1, "Quiet");

        var page = await GetAsync();

        Assert.Empty(page.Items);
        Assert.Equal(0, page.Threads);
    }
}
