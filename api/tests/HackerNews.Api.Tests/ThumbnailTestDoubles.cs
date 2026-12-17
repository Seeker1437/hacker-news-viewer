using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using SkiaSharp;

namespace HackerNews.Api.Tests;

/// <summary>Stands in for the open web: articles and images by address. Unknown addresses answer 404.</summary>
internal sealed class StubWebHandler : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, Func<HttpResponseMessage>> _responses = new();
    private readonly ConcurrentQueue<HttpRequestMessage> _requests = new();
    private int _inFlight;

    public Exception? Failure { get; set; }

    /// <summary>How long each request stays open.</summary>
    public TimeSpan Delay { get; set; }

    public int MostInFlight { get; private set; }

    public IReadOnlyCollection<HttpRequestMessage> Requests => _requests;

    public int RequestCount(string url) => _requests.Count(request => request.RequestUri!.AbsoluteUri == url);

    public void AddPage(string url, string html, string mediaType = "text/html") =>
        Add(url, () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(html, new MediaTypeHeaderValue(mediaType, "utf-8")),
        });

    /// <summary>An article whose only preview tag names <paramref name="imageUrl"/>.</summary>
    public void AddArticle(string url, string imageUrl) =>
        AddPage(url, $"""<html><head><meta property="og:image" content="{imageUrl}"></head></html>""");

    public void AddImage(string url, byte[] bytes, string mediaType = "image/png") =>
        Add(url, () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(bytes) { Headers = { ContentType = new MediaTypeHeaderValue(mediaType) } },
        });

    public void Add(string url, Func<HttpResponseMessage> response) => _responses[url] = response;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _requests.Enqueue(request);

        lock (_requests)
        {
            MostInFlight = Math.Max(MostInFlight, ++_inFlight);
        }

        try
        {
            await Task.Delay(Delay, cancellationToken);

            if (Failure is not null)
            {
                throw Failure;
            }

            var response = _responses.TryGetValue(request.RequestUri!.AbsoluteUri, out var create)
                ? create()
                : new HttpResponseMessage(HttpStatusCode.NotFound);

            // The real handler records which request an answer belongs to, after any redirects.
            response.RequestMessage ??= request;

            return response;
        }
        finally
        {
            lock (_requests)
            {
                _inFlight--;
            }
        }
    }
}

internal static class TestImages
{
    public static byte[] Png(int width, int height, SKColor? colour = null) =>
        Encode(width, height, SKEncodedImageFormat.Png, canvas => canvas.Clear(colour ?? SKColors.Teal));

    public static byte[] Encode(int width, int height, SKEncodedImageFormat format, Action<SKCanvas> draw)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        draw(surface.Canvas);

        using var image = surface.Snapshot();
        using var data = image.Encode(format, 90);

        return data.ToArray();
    }

    public static SKBitmap Decode(byte[] encoded) => SKBitmap.Decode(encoded);

    public static bool IsWebp(byte[] bytes) =>
        bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8);
}
