using System.Net;
using HackerNews.Api.Client;

namespace HackerNews.Api.Tests.Client;

public class HackerNewsClientTests
{
    private readonly StubHackerNewsHandler _hackerNews = new();
    private readonly HackerNewsClient _client;

    public HackerNewsClientTests()
    {
        _client = new HackerNewsClient(_hackerNews.CreateClient());
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetNewestStoryIdsAsync_reads_the_newstories_feed()
    {
        _hackerNews.NewestIds = [3, 2, 1];

        var ids = await _client.GetNewestStoryIdsAsync(Token);

        Assert.Equal([3, 2, 1], ids);
        Assert.Equal(["/v0/newstories.json"], _hackerNews.RequestedPaths);
    }

    [Fact]
    public async Task GetTopStoryIdsAsync_reads_the_topstories_feed_in_its_order()
    {
        _hackerNews.TopIds = [7, 9, 8];

        Assert.Equal([7, 9, 8], await _client.GetTopStoryIdsAsync(Token));
        Assert.Equal(["/v0/topstories.json"], _hackerNews.RequestedPaths);
    }

    [Fact]
    public async Task GetNewestStoryIdsAsync_treats_a_null_feed_as_empty()
    {
        _hackerNews.BodyOverride = "null";

        Assert.Empty(await _client.GetNewestStoryIdsAsync(Token));
    }

    [Fact]
    public async Task GetItemAsync_parses_a_story()
    {
        _hackerNews.ItemJson[8863] = """
            {
              "by": "dhouston",
              "descendants": 71,
              "id": 8863,
              "kids": [9224, 8917],
              "score": 104,
              "time": 1175714200,
              "title": "My YC app: Dropbox - Throw away your USB drive",
              "type": "story",
              "url": "http://www.getdropbox.com/u/2/screencast.html"
            }
            """;

        var item = await _client.GetItemAsync(8863, Token);

        Assert.Equal(
            new HackerNewsItem(
                8863,
                "story",
                "My YC app: Dropbox - Throw away your USB drive",
                "http://www.getdropbox.com/u/2/screencast.html",
                "dhouston",
                1175714200,
                Score: 104,
                Descendants: 71),
            item! with { Kids = null });
        Assert.Equal([9224, 8917], item.Kids);
        Assert.Equal(["/v0/item/8863.json"], _hackerNews.RequestedPaths);
    }

    [Fact]
    public async Task GetItemAsync_parses_a_story_without_a_url()
    {
        _hackerNews.ItemJson[121003] = """{"by":"tel","id":121003,"time":1203647620,"title":"Ask HN: The Arc Effect","type":"story","text":"..."}""";

        var item = await _client.GetItemAsync(121003, Token);

        Assert.NotNull(item);
        Assert.Null(item.Url);
    }

    [Fact]
    public async Task GetItemAsync_parses_a_deleted_item()
    {
        _hackerNews.ItemJson[5] = """{"deleted":true,"id":5,"time":1203647620,"type":"story"}""";

        var item = await _client.GetItemAsync(5, Token);

        Assert.True(item is { Deleted: true, Title: null });
    }

    [Fact]
    public async Task GetItemAsync_returns_null_when_hacker_news_has_no_such_item()
    {
        Assert.Null(await _client.GetItemAsync(999, Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "[]")]
    [InlineData(HttpStatusCode.TooManyRequests, "[]")]
    [InlineData(HttpStatusCode.OK, "<html>not json</html>")]
    public async Task A_failed_or_malformed_response_is_reported_as_unavailable(HttpStatusCode statusCode, string body)
    {
        _hackerNews.StatusCode = statusCode;
        _hackerNews.BodyOverride = body;

        var exception = await Assert.ThrowsAsync<HackerNewsUnavailableException>(
            () => _client.GetNewestStoryIdsAsync(Token));

        Assert.NotNull(exception.InnerException);
        Assert.Equal("Hacker News request 'newstories.json' failed.", exception.Message);
    }

    [Fact]
    public async Task A_failure_that_is_not_hacker_news_being_down_is_not_disguised_as_one()
    {
        _hackerNews.Failure = new InvalidOperationException("a bug, not an outage");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => _client.GetItemAsync(1, Token));

        Assert.Same(_hackerNews.Failure, exception);
    }

    [Fact]
    public async Task A_cancelled_call_stays_a_cancellation()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _client.GetItemAsync(1, cancelled.Token));
    }
}
