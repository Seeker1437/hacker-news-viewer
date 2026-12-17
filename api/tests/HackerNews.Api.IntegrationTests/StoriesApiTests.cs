using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HackerNews.Api.Client;
using HackerNews.Api.Stories;
using HackerNews.Api.Tests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace HackerNews.Api.IntegrationTests;

/// <summary>
/// Runs the real application in memory. Only the outbound HTTP transport is replaced,
/// so routing, validation, caching, resilience, the typed client and JSON shapes are all exercised.
/// </summary>
public sealed class StoriesApiTests : IDisposable
{
    private const int RetryAttempts = 2;

    private readonly StubHackerNewsHandler _hackerNews = new();
    private readonly WebApplicationFactory<Program> _factory;

    public StoriesApiTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("HackerNews:BaseAddress", StubHackerNewsHandler.BaseAddress.ToString());
            // These stories link to real hosts, and no test here may reach the internet.
            builder.UseSetting("Thumbnails:ReadSummariesAhead", "false");
            builder.ConfigureTestServices(services =>
            {
                services
                    .AddHttpClient<IHackerNewsClient, HackerNewsClient>()
                    .ConfigurePrimaryHttpMessageHandler(() => _hackerNews);

                // The real retry policy stays in the pipeline. Only its waits are shortened.
                services.ConfigureAll<HttpStandardResilienceOptions>(options =>
                {
                    options.Retry.MaxRetryAttempts = RetryAttempts;
                    options.Retry.Delay = TimeSpan.FromMilliseconds(1);
                    options.Retry.BackoffType = DelayBackoffType.Constant;
                    options.Retry.UseJitter = false;
                });
            });
        });

        for (var id = 30; id >= 1; id--)
        {
            AddStory(id, id % 10 == 0 ? $"Ask HN: question {id}" : $"Story {id}", withUrl: id % 10 != 0);
        }
    }

    public void Dispose() => _factory.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Returns_the_first_page_of_newest_stories_by_default()
    {
        var page = await GetPageAsync("/api/stories");

        Assert.Equal(Enumerable.Range(11, 20).Reverse(), page.Items.Select(story => story.Id));
        Assert.Equal((1, 20, 30, 2), (page.Page, page.PageSize, page.TotalCount, page.TotalPages));
    }

    [Fact]
    public async Task Uses_camel_case_json_and_a_null_url_for_a_story_without_a_link()
    {
        using var client = _factory.CreateClient();

        var json = await client.GetFromJsonAsync<JsonElement>("/api/stories?pageSize=2", Token);

        var withoutLink = json.GetProperty("items")[0];
        Assert.Equal(30, withoutLink.GetProperty("id").GetInt32());
        Assert.Equal("Ask HN: question 30", withoutLink.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, withoutLink.GetProperty("url").ValueKind);
        Assert.Equal("author30", withoutLink.GetProperty("by").GetString());
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_700_000_030), withoutLink.GetProperty("time").GetDateTimeOffset());

        Assert.Equal("https://example.com/29", json.GetProperty("items")[1].GetProperty("url").GetString());
        Assert.Equal(15, json.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    public async Task Reports_the_score_and_comment_count_and_zero_when_hacker_news_sends_neither()
    {
        _hackerNews.ItemJson[30] = """{"id":30,"type":"story","title":"Popular","time":1700000030,"score":128,"descendants":37}""";
        using var client = _factory.CreateClient();

        var json = await client.GetFromJsonAsync<JsonElement>("/api/stories?pageSize=2", Token);

        var items = json.GetProperty("items");
        Assert.Equal((128, 37), (items[0].GetProperty("score").GetInt32(), items[0].GetProperty("comments").GetInt32()));
        Assert.Equal((0, 0), (items[1].GetProperty("score").GetInt32(), items[1].GetProperty("comments").GetInt32()));
    }

    [Fact]
    public async Task Returns_the_authors_text_as_a_plain_summary_and_null_when_there_is_none()
    {
        _hackerNews.ItemJson[30] = """{"id":30,"type":"story","title":"Ask","time":1700000030,"text":"Is &lt;b&gt; safe?<p><a href=\"https:&#x2F;&#x2F;example.com\" rel=\"nofollow\">link</a>"}""";
        using var client = _factory.CreateClient();

        var json = await client.GetFromJsonAsync<JsonElement>("/api/stories?pageSize=2", Token);

        var items = json.GetProperty("items");
        Assert.Equal("Is <b> safe? link", items[0].GetProperty("summary").GetString());
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("summary").ValueKind);
    }

    [Fact]
    public async Task Returns_the_requested_page()
    {
        var page = await GetPageAsync("/api/stories?page=3&pageSize=12");

        Assert.Equal([6, 5, 4, 3, 2, 1], page.Items.Select(story => story.Id));
        Assert.Equal(3, page.TotalPages);
    }

    [Fact]
    public async Task Returns_an_empty_page_past_the_end()
    {
        var page = await GetPageAsync("/api/stories?page=99");

        Assert.Empty(page.Items);
        Assert.Equal(30, page.TotalCount);
    }

    [Fact]
    public async Task Filters_by_search_before_paging()
    {
        var page = await GetPageAsync("/api/stories?search=ask%20QUESTION&pageSize=2");

        Assert.Equal([30, 20], page.Items.Select(story => story.Id));
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.TotalPages);
    }

    [Fact]
    public async Task Returns_no_items_when_nothing_matches()
    {
        var page = await GetPageAsync("/api/stories?search=nothing-like-this");

        Assert.Empty(page.Items);
        Assert.Equal((0, 0), (page.TotalCount, page.TotalPages));
    }

    [Fact]
    public async Task Skips_deleted_and_missing_items()
    {
        _hackerNews.ItemJson[30] = """{"id":30,"type":"story","deleted":true}""";
        _hackerNews.ItemJson.Remove(29);

        var page = await GetPageAsync("/api/stories?pageSize=1");

        Assert.Equal(28, page.Items.Single().Id);
        Assert.Equal(28, page.TotalCount);
    }

    [Fact]
    public async Task Ignores_query_arguments_it_does_not_define()
    {
        var page = await GetPageAsync("/api/stories?page=2&sort=oldest&before=5&utm_source=mail");

        Assert.Equal(Enumerable.Range(1, 10).Reverse(), page.Items.Select(story => story.Id));
        Assert.Equal((2, 20, 30, 2), (page.Page, page.PageSize, page.TotalCount, page.TotalPages));
    }

    [Fact]
    public async Task Reports_the_newest_story_as_the_anchor_when_none_is_sent()
    {
        var page = await GetPageAsync("/api/stories?search=ask");

        Assert.Equal((30, 0), (page.Anchor, page.NewerCount));
    }

    [Fact]
    public async Task Lists_only_stories_at_or_below_the_anchor_and_counts_the_newer_ones()
    {
        var page = await GetPageAsync("/api/stories?anchor=25&pageSize=10&page=2");

        Assert.Equal(Enumerable.Range(6, 10).Reverse(), page.Items.Select(story => story.Id));
        Assert.Equal((25, 3, 25, 5), (page.TotalCount, page.TotalPages, page.Anchor, page.NewerCount));
    }

    [Fact]
    public async Task Counts_only_newer_stories_that_match_the_search()
    {
        var page = await GetPageAsync("/api/stories?search=ask&anchor=15");

        Assert.Equal([10], page.Items.Select(story => story.Id));
        Assert.Equal((1, 2), (page.TotalCount, page.NewerCount));
    }

    [Fact]
    public async Task Lists_nothing_when_every_story_is_newer_than_the_anchor()
    {
        var page = await GetPageAsync("/api/stories?anchor=1000000&search=story");
        var stale = await GetPageAsync("/api/stories?anchor=1");

        Assert.Equal((27, 0), (page.TotalCount, page.NewerCount));
        Assert.Equal((1, 29), (stale.TotalCount, stale.NewerCount));
    }

    [Theory]
    [InlineData("feed=top")]
    [InlineData("feed=Top")]
    public async Task Returns_the_front_page_in_hacker_news_ranking_when_asked(string query)
    {
        _hackerNews.TopIds = [12, 30, 5];

        var page = await GetPageAsync($"/api/stories?{query}&pageSize=2");

        Assert.Equal([12, 30], page.Items.Select(story => story.Id));
        Assert.Equal((3, null, 0), (page.TotalCount, page.Anchor, page.NewerCount));
    }

    [Fact]
    public async Task Reads_the_newest_list_when_the_feed_is_named_or_left_out()
    {
        _hackerNews.TopIds = [5];

        Assert.Equal(30, (await GetPageAsync("/api/stories?feed=newest")).Items[0].Id);
        Assert.Equal(30, (await GetPageAsync("/api/stories")).Items[0].Id);
    }

    [Theory]
    [InlineData("feed=best")]
    [InlineData("feed=7")]
    [InlineData("feed=")]
    public async Task Rejects_a_feed_it_does_not_have(string query)
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/api/stories?{query}", Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("anchor=0")]
    [InlineData("anchor=-5")]
    [InlineData("anchor=abc")]
    [InlineData("anchor=99999999999")]
    public async Task Rejects_an_invalid_anchor(string query)
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/api/stories?{query}", Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("page=-1")]
    [InlineData("page=abc")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    public async Task Rejects_invalid_paging_with_a_validation_problem(string query)
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/api/stories?{query}", Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Token);
        Assert.NotNull(problem);
        Assert.NotEmpty(problem.Errors);
        Assert.Empty(_hackerNews.RequestedPaths);
    }

    [Fact]
    public async Task Rejects_an_overlong_search()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/api/stories?search={new string('a', 101)}", Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Caches_hacker_news_responses_across_requests()
    {
        await GetPageAsync("/api/stories");
        await GetPageAsync("/api/stories?page=2");
        await GetPageAsync("/api/stories?search=ask");

        Assert.Equal(1, _hackerNews.RequestCount("/v0/newstories.json"));
        Assert.Equal(30, _hackerNews.RequestedPaths.Count(path => path.StartsWith("/v0/item/", StringComparison.Ordinal)));
        Assert.Equal(1, _hackerNews.RequestCount("/v0/item/30.json"));
    }

    [Fact]
    public async Task Answers_503_with_problem_details_when_hacker_news_is_unavailable()
    {
        _hackerNews.StatusCode = HttpStatusCode.InternalServerError;
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/api/stories", Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Token);
        Assert.Equal("Hacker News is unavailable", problem?.Title);
        Assert.Equal("The newest stories could not be loaded from Hacker News. Please try again shortly.", problem?.Detail);
        Assert.Equal(1 + RetryAttempts, _hackerNews.RequestCount("/v0/newstories.json"));
    }

    [Fact]
    public async Task Answers_500_not_503_for_a_failure_that_is_not_hacker_news_being_down()
    {
        _hackerNews.Failure = new InvalidOperationException("a bug, not an outage");
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/api/stories", Token);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Returns_an_empty_feed_when_hacker_news_lists_no_stories()
    {
        _hackerNews.NewestIds = [];

        var page = await GetPageAsync("/api/stories");

        Assert.Empty(page.Items);
        Assert.Equal((null, 0, 0), (page.Anchor, page.NewerCount, page.TotalCount));
    }

    [Fact]
    public async Task Recovers_once_hacker_news_is_back()
    {
        _hackerNews.StatusCode = HttpStatusCode.InternalServerError;
        using var client = _factory.CreateClient();
        using var failed = await client.GetAsync("/api/stories", Token);

        _hackerNews.StatusCode = HttpStatusCode.OK;
        var page = await GetPageAsync("/api/stories");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.Equal(30, page.TotalCount);
    }

    [Fact]
    public async Task Skips_a_story_with_an_unrepresentable_timestamp()
    {
        _hackerNews.ItemJson[30] = """{"id":30,"type":"story","title":"Broken clock","time":9223372036854775807}""";

        var page = await GetPageAsync("/api/stories?pageSize=1");

        Assert.Equal(29, page.Items.Single().Id);
        Assert.Equal(29, page.TotalCount);
    }

    private async Task<StoryFeedPage> GetPageAsync(string url)
    {
        using var client = _factory.CreateClient();

        var page = await client.GetFromJsonAsync<StoryFeedPage>(url, Token);

        return Assert.IsType<StoryFeedPage>(page);
    }

    [Fact]
    public async Task Returns_the_comments_of_a_listed_story_as_nested_plain_text()
    {
        AddStory(1, "Discussed", withUrl: true);
        _hackerNews.ItemJson[1] = JsonSerializer.Serialize(new { id = 1, type = "story", title = "Discussed", time = 1_700_000_000, descendants = 2, kids = new[] { 10 } });
        _hackerNews.ItemJson[10] = JsonSerializer.Serialize(new { id = 10, type = "comment", by = "ann", time = 1_700_000_100, text = "One<p>Two", kids = new[] { 11 } });
        _hackerNews.ItemJson[11] = JsonSerializer.Serialize(new { id = 11, type = "comment", by = "bob", time = 1_700_000_200, text = "Reply" });
        using var client = _factory.CreateClient();

        var page = await client.GetFromJsonAsync<JsonElement>("/api/stories/1/comments", Token);

        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal(1, page.GetProperty("threads").GetInt32());
        var thread = page.GetProperty("items")[0];
        Assert.Equal("ann", thread.GetProperty("by").GetString());
        Assert.Equal(["One", "Two"], thread.GetProperty("text").EnumerateArray().Select(part => part.GetString()));
        Assert.Equal("bob", thread.GetProperty("replies")[0].GetProperty("by").GetString());
        Assert.Equal(0, thread.GetProperty("moreReplies").GetInt32());
    }

    [Theory]
    [InlineData("/api/stories/999/comments", HttpStatusCode.NotFound)]
    [InlineData("/api/stories/1/comments?threads=0", HttpStatusCode.BadRequest)]
    [InlineData("/api/stories/1/comments?threads=31", HttpStatusCode.BadRequest)]
    [InlineData("/api/stories/1/comments?threads=many", HttpStatusCode.BadRequest)]
    public async Task Refuses_comments_for_an_unlisted_story_or_an_unusable_count(string url, HttpStatusCode expected)
    {
        AddStory(1, "Listed", withUrl: false);
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(url, Token);

        Assert.Equal(expected, response.StatusCode);
    }

    private void AddStory(int id, string title, bool withUrl)
    {
        _hackerNews.NewestIds = [.. _hackerNews.NewestIds, id];
        _hackerNews.ItemJson[id] = JsonSerializer.Serialize(new
        {
            id,
            type = "story",
            title,
            url = withUrl ? $"https://example.com/{id}" : null,
            by = $"author{id}",
            time = 1_700_000_000 + id,
        });
    }
}
