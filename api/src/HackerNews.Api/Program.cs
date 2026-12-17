using HackerNews.Api;
using HackerNews.Api.Client;
using HackerNews.Api.Live;
using HackerNews.Api.Stories;
using HackerNews.Api.Thumbnails;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<HackerNewsUnavailableExceptionHandler>();

builder.Services.AddOptions<HackerNewsOptions>()
    .BindConfiguration(HackerNewsOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services
    .AddHttpClient<IHackerNewsClient, HackerNewsClient>((services, httpClient) =>
        httpClient.BaseAddress = services.GetRequiredService<IOptions<HackerNewsOptions>>().Value.BaseAddress)
    .AddStandardResilienceHandler();

// Article pages are not all UTF-8. This makes the older encodings they name readable.
System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

builder.Services.AddHybridCache();

// Scoped, not singleton: it holds a typed HttpClient, which must stay short-lived so
// IHttpClientFactory can rotate its handlers. The cache itself is a singleton.
builder.Services.AddScoped<INewestStoriesProvider, CachedNewestStoriesProvider>();
builder.Services.AddScoped<StoryComments>();

// No resilience handler here: its timeouts would end a stream that is meant to stay open.
// The watcher reconnects by itself.
builder.Services.AddHttpClient<HackerNewsStream>((services, httpClient) =>
    httpClient.BaseAddress = services.GetRequiredService<IOptions<HackerNewsOptions>>().Value.BaseAddress);
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton(services =>
    new FeedBroadcaster(services.GetRequiredService<IOptions<HackerNewsOptions>>().Value.MaxLiveConnections));
builder.Services.AddHostedService<FeedWatcher>();

builder.Services.AddOptions<ThumbnailOptions>()
    .BindConfiguration(ThumbnailOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

// No retries here: an article that does not answer simply has no thumbnail.
builder.Services
    .AddHttpClient<ArticleImageClient>(httpClient =>
        httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("HackerNewsViewer/1.0 (link preview)"))
    .ConfigurePrimaryHttpMessageHandler(PublicInternet.CreateHandler);

builder.Services.AddSingleton<ThumbnailThrottle>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ArticleSummaries>();
builder.Services.AddSingleton<SummaryReader>();
builder.Services.AddScoped<StoryThumbnails>();

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// In production the published Angular app is served from wwwroot. The fallback
// answers "/" as well as client-side paths, so no default-document step is needed.
app.UseStaticFiles();

app.MapControllers();
app.MapFallbackToFile("index.html");

app.Run();
