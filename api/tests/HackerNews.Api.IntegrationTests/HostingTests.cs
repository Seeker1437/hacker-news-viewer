using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.IntegrationTests;

/// <summary>How the host is wired: configuration checks, the OpenAPI document, HTTPS and the Angular app.</summary>
public sealed class HostingTests : IDisposable
{
    private const string IndexHtml = "<!doctype html><title>Angular app</title>";

    private readonly DirectoryInfo _webRoot = Directory.CreateTempSubdirectory("hn-wwwroot");
    private readonly List<IDisposable> _factories = [];

    public HostingTests()
    {
        File.WriteAllText(Path.Combine(_webRoot.FullName, "index.html"), IndexHtml);
        File.WriteAllText(Path.Combine(_webRoot.FullName, "main.js"), "console.log('app');");
    }

    public void Dispose()
    {
        _factories.ForEach(factory => factory.Dispose());
        _webRoot.Delete(recursive: true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Refuses_to_start_with_invalid_settings()
    {
        var factory = CreateFactory("Development", builder => builder.UseSetting("HackerNews:MaxConcurrentRequests", "0"));

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    [Fact]
    public async Task Publishes_the_openapi_document_in_development()
    {
        using var client = CreateFactory("Development").CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json", Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/stories", await response.Content.ReadAsStringAsync(Token));
    }

    [Fact]
    public async Task Hides_the_openapi_document_in_production()
    {
        using var client = CreateFactory("Production").CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json", Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Redirects_http_to_https_in_production()
    {
        using var client = CreateFactory("Production", builder => builder.UseSetting("https_port", "443"))
            .CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("http://stories.test"),
            });

        using var response = await client.GetAsync("/api/stories", Token);

        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.Equal(new Uri("https://stories.test/api/stories"), response.Headers.Location);
    }

    [Fact]
    public async Task Sends_the_hsts_header_over_https_in_production()
    {
        using var client = CreateFactory("Production")
            .CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://stories.test") });

        using var response = await client.GetAsync("/", Token);

        Assert.True(response.Headers.Contains("Strict-Transport-Security"));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/a/client/side/route")]
    public async Task Serves_the_angular_app_for_the_root_and_for_unknown_paths(string path)
    {
        using var client = CreateFactory("Production").CreateClient();

        Assert.Equal(IndexHtml, await client.GetStringAsync(path, Token));
    }

    [Fact]
    public async Task Serves_the_angular_app_files()
    {
        using var client = CreateFactory("Production").CreateClient();

        Assert.Equal("console.log('app');", await client.GetStringAsync("/main.js", Token));
    }

    private WebApplicationFactory<Program> CreateFactory(string environment, Action<IWebHostBuilder>? configure = null)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseWebRoot(_webRoot.FullName);
            configure?.Invoke(builder);
        });
        _factories.Add(factory);

        return factory;
    }
}
