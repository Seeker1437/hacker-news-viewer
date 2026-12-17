using System.Net;
using HackerNews.Api.Client;
using HackerNews.Api.Live;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Tests.Live;

public class HackerNewsStreamTests
{
    private const string Path = "/v0/updates.json";

    private readonly StubStreamHandler _hackerNews = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private HackerNewsStream Stream(TimeSpan? idleTimeout = null) => new(
        _hackerNews.CreateClient(),
        Options.Create(new HackerNewsOptions { StreamIdleTimeout = idleTimeout ?? TimeSpan.FromSeconds(30) }));

    private async Task<List<IReadOnlyList<int>>> ReadToEndAsync()
    {
        _hackerNews.Close(Path);
        List<IReadOnlyList<int>> changes = [];
        await foreach (var ids in Stream().ReadChangesAsync("updates.json", Token))
        {
            changes.Add(ids);
        }

        return changes;
    }

    [Fact]
    public async Task Asks_for_an_event_stream()
    {
        await ReadToEndAsync();

        var request = Assert.Single(_hackerNews.Requests);
        Assert.Equal("/v0/updates.json", request.RequestUri!.AbsolutePath);
        Assert.Equal("text/event-stream", Assert.Single(request.Headers.Accept).MediaType);
    }

    [Fact]
    public async Task Reads_the_ids_from_a_list()
    {
        await _hackerNews.PutAsync(Path, "[3,2,1]");

        Assert.Equal([[3, 2, 1]], await ReadToEndAsync());
    }

    [Fact]
    public async Task Reads_the_changed_items_and_ignores_the_changed_profiles()
    {
        await _hackerNews.PutAsync(Path, """{"items":[8423305,8420805],"profiles":["thefox"]}""");

        Assert.Equal([[8423305, 8420805]], await ReadToEndAsync());
    }

    [Fact]
    public async Task Yields_once_for_every_change_in_order()
    {
        await _hackerNews.PutAsync(Path, "[1]");
        await _hackerNews.SendAsync(Path, "patch", """{"path":"/","data":{"items":[2]}}""");
        await _hackerNews.PutAsync(Path, "[3]");

        Assert.Equal([[1], [2], [3]], await ReadToEndAsync());
    }

    [Theory]
    [InlineData("""{"path":"/","data":null}""")]
    [InlineData("""{"path":"/","data":"text"}""")]
    [InlineData("""{"path":"/","data":{"profiles":["pg"]}}""")]
    [InlineData("""{"path":"/"}""")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    [InlineData("not json")]
    public async Task Reports_a_change_that_names_no_items_as_a_change_without_ids(string data)
    {
        await _hackerNews.SendAsync(Path, "put", data);

        Assert.Equal([[]], await ReadToEndAsync());
    }

    [Fact]
    public async Task Skips_entries_that_are_not_whole_number_ids()
    {
        await _hackerNews.PutAsync(Path, """[1,"two",3.5,null,99999999999,4]""");

        Assert.Equal([[1, 4]], await ReadToEndAsync());
    }

    [Theory]
    [InlineData("keep-alive")]
    [InlineData("cancel")]
    [InlineData("auth_revoked")]
    public async Task Does_not_treat_other_events_as_changes(string eventType)
    {
        await _hackerNews.SendAsync(Path, eventType, "null");

        Assert.Empty(await ReadToEndAsync());
    }

    [Fact]
    public async Task Fails_when_hacker_news_refuses_the_stream()
    {
        _hackerNews.StatusCode = HttpStatusCode.ServiceUnavailable;

        await Assert.ThrowsAsync<HttpRequestException>(ReadToEndAsync);
    }

    [Fact]
    public async Task Gives_up_on_a_stream_that_falls_silent()
    {
        await _hackerNews.PutAsync(Path, "[1]");
        List<IReadOnlyList<int>> changes = [];

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var ids in Stream(TimeSpan.FromMilliseconds(150)).ReadChangesAsync("updates.json", Token))
            {
                changes.Add(ids);
            }
        });

        Assert.Equal([[1]], changes);
        Assert.False(Token.IsCancellationRequested);
    }

    [Fact]
    public async Task A_keep_alive_counts_as_a_sign_of_life()
    {
        var reading = Task.Run(async () =>
        {
            var count = 0;
            await foreach (var _ in Stream(TimeSpan.FromMilliseconds(400)).ReadChangesAsync("updates.json", Token))
            {
                count++;
            }

            return count;
        }, Token);

        for (var beat = 0; beat < 5; beat++)
        {
            await Task.Delay(150, Token);
            await _hackerNews.SendAsync(Path, "keep-alive", "null");
        }

        await _hackerNews.PutAsync(Path, "[1]");
        _hackerNews.Close(Path);

        Assert.Equal(1, await reading);
    }
}
