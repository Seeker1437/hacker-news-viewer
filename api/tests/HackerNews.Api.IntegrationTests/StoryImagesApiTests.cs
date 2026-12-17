using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using HackerNews.Api.Client;
using HackerNews.Api.Tests;
using HackerNews.Api.Thumbnails;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.IntegrationTests;

/// <summary>The thumbnail endpoint through the real application, with Hacker News and the open web stubbed.</summary>
public sealed class StoryImagesApiTests : IDisposable
{
    private const string Article = "https://news.example.com/story";
    private const string Image = "https://cdn.example.com/cover.png";

    private readonly StubHackerNewsHandler _hackerNews = new();
    private readonly StubWebHandler _web = new();
    private readonly List<IDisposable> _factories = [];

    public void Dispose() => _factories.ForEach(factory => factory.Dispose());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private HttpClient CreateClient(bool stubTheWeb = true, bool readAhead = true)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("HackerNews:BaseAddress", StubHackerNewsHandler.BaseAddress.ToString());
            builder.UseSetting("Thumbnails:CacheDuration", "00:10:00");
            builder.UseSetting("Thumbnails:ReadSummariesAhead", readAhead.ToString());
            builder.ConfigureTestServices(services =>
            {
                services
                    .AddHttpClient<IHackerNewsClient, HackerNewsClient>()
                    .ConfigurePrimaryHttpMessageHandler(() => _hackerNews);

                if (stubTheWeb)
                {
                    services.AddHttpClient<ArticleImageClient>().ConfigurePrimaryHttpMessageHandler(() => _web);
                }
            });
        });
        _factories.Add(factory);

        return factory.CreateClient();
    }

    private void AddStory(int id, string? url)
    {
        _hackerNews.NewestIds = [.. _hackerNews.NewestIds, id];
        _hackerNews.ItemJson[id] = JsonSerializer.Serialize(new { id, type = "story", title = $"Story {id}", url, time = 1_700_000_000 });
    }

    [Fact]
    public async Task Serves_a_cacheable_webp_thumbnail()
    {
        AddStory(1, Article);
        _web.AddArticle(Article, Image);
        _web.AddImage(Image, TestImages.Png(1200, 630));
        using var client = CreateClient();

        using var response = await client.GetAsync("/api/stories/1/image", Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.ToString());
        Assert.Equal("public, max-age=600", response.Headers.CacheControl?.ToString());
        using var thumbnail = TestImages.Decode(await response.Content.ReadAsByteArrayAsync(Token));
        Assert.Equal((640, 360), (thumbnail.Width, thumbnail.Height));
    }

    [Fact]
    public async Task Adds_the_articles_description_to_the_story_once_the_article_has_been_read()
    {
        AddStory(1, Article);
        _web.AddPage(Article, """<meta property="og:description" content="Tom &amp; Jerry&#39;s &lt;i&gt;day&lt;/i&gt;">""");
        using var client = CreateClient();
        var before = await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);

        using var image = await client.GetAsync("/api/stories/1/image", Token);
        var after = await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);

        Assert.Equal(HttpStatusCode.NotFound, image.StatusCode);
        Assert.Equal(JsonValueKind.Null, before.GetProperty("items")[0].GetProperty("summary").ValueKind);
        // The entities are decoded once, as an attribute value. What they spell is text, not markup.
        Assert.Equal("Tom & Jerry's <i>day</i>", after.GetProperty("items")[0].GetProperty("summary").GetString());
    }

    private static async Task<string?> SummaryAsync(HttpClient client)
    {
        var page = await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        return page.GetProperty("items")[0].GetProperty("summary").GetString();
    }

    [Fact]
    public async Task Learns_a_summary_from_serving_the_list_without_any_picture_being_asked_for()
    {
        AddStory(1, Article);
        _web.AddPage(Article, $"""<meta property="og:image" content="{Image}"><meta property="og:description" content="Read ahead.">""");
        using var client = CreateClient();

        // The first answer does not wait for the article. A later one has what was read meanwhile.
        string? summary = null;
        for (var attempt = 0; attempt < 200 && summary is null; attempt++)
        {
            summary = await SummaryAsync(client);
            await Task.Delay(20, Token);
        }

        Assert.Equal("Read ahead.", summary);
        Assert.DoesNotContain(_web.Requests, request => request.RequestUri!.AbsoluteUri == Image);
    }

    [Fact]
    public async Task Reads_an_article_once_however_often_the_list_and_its_picture_are_asked_for()
    {
        AddStory(1, Article);
        _web.AddArticle(Article, Image);
        _web.AddImage(Image, TestImages.Png(1200, 630));
        using var client = CreateClient();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        }

        using var image = await client.GetAsync("/api/stories/1/image", Token);
        await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);

        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Single(_web.Requests, request => request.RequestUri!.AbsoluteUri == Article);
    }

    [Fact]
    public async Task Reads_nothing_ahead_when_that_is_switched_off()
    {
        AddStory(1, Article);
        _web.AddPage(Article, """<meta property="og:description" content="Not read.">""");
        using var client = CreateClient(readAhead: false);

        await client.GetFromJsonAsync<JsonElement>("/api/stories", Token);
        await Task.Delay(200, Token);

        Assert.Empty(_web.Requests);
        Assert.Null(await SummaryAsync(client));
    }

    [Fact]
    public async Task Serves_the_thumbnail_of_a_front_page_story()
    {
        _hackerNews.TopIds = [8];
        _hackerNews.ItemJson[8] = JsonSerializer.Serialize(new { id = 8, type = "story", title = "Popular", url = Article, time = 1_700_000_000 });
        _web.AddArticle(Article, Image);
        _web.AddImage(Image, TestImages.Png(1200, 630));
        using var client = CreateClient();

        using var response = await client.GetAsync("/api/stories/8/image", Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Identifies_itself_to_the_sites_it_reads()
    {
        AddStory(1, Article);
        using var client = CreateClient();

        using var response = await client.GetAsync("/api/stories/1/image", Token);

        Assert.Equal("HackerNewsViewer/1.0 (link preview)", Assert.Single(_web.Requests).Headers.UserAgent.ToString());
    }

    [Theory]
    [InlineData(1, "an article with no image")]
    [InlineData(2, "a story with no link")]
    [InlineData(3, "a story that is not in the feed")]
    public async Task Answers_not_found_and_lets_the_browser_remember_it(int id, string reason)
    {
        AddStory(1, Article);
        AddStory(2, url: null);
        _web.AddPage(Article, "<html></html>");
        using var client = CreateClient();

        using var response = await client.GetAsync($"/api/stories/{id}/image", Token);

        Assert.True(response.StatusCode == HttpStatusCode.NotFound, reason);
        Assert.Equal("public, max-age=600", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Answers_unavailable_when_hacker_news_is_down()
    {
        _hackerNews.StatusCode = HttpStatusCode.InternalServerError;
        using var client = CreateClient();

        using var response = await client.GetAsync("/api/stories/1/image", Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Never_connects_to_this_machine_for_a_story_that_points_at_it()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        AddStory(1, $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/admin");
        AddStory(2, "http://localhost/admin");
        using var client = CreateClient(stubTheWeb: false);

        using var byPort = await client.GetAsync("/api/stories/1/image", Token);
        using var byName = await client.GetAsync("/api/stories/2/image", Token);

        Assert.Equal(HttpStatusCode.NotFound, byPort.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, byName.StatusCode);
        Assert.False(listener.Pending());
    }

    [Fact]
    public void Refuses_to_start_with_invalid_thumbnail_settings()
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseSetting("Thumbnails:Width", "0"));
        _factories.Add(factory);

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }
}
