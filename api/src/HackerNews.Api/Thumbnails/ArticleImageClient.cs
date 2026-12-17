using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Thumbnails;

/// <summary>What an article offers for a link preview. Either part may be missing.</summary>
[System.ComponentModel.ImmutableObject(true)]
public sealed record ArticlePreview(Uri? ImageUrl, string? Description)
{
    public static ArticlePreview None { get; } = new(null, null);
}

/// <summary>Fetches an article and the preview image it names. Sizes are capped because both come from strangers.</summary>
public sealed class ArticleImageClient(HttpClient httpClient, IOptions<ThumbnailOptions> options)
{
    private readonly ThumbnailOptions _options = options.Value;

    /// <summary>The preview image and description the article names. Empty when the page cannot be read.</summary>
    public async Task<ArticlePreview> ReadPreviewAsync(Uri articleUrl, CancellationToken cancellationToken)
    {
        using var response = await GetAsync(articleUrl, "text/html", cancellationToken);

        if (!response.IsSuccessStatusCode || !IsMediaType(response, "text/html", "application/xhtml+xml"))
        {
            return ArticlePreview.None;
        }

        // A long page is cut off, not refused: the head has been read by then.
        var html = await ReadAsync(response, _options.MaxPageBytes, cancellationToken);

        // Relative addresses resolve against where the article ended up after redirects.
        var page = EncodingOf(response).GetString(html);

        return new ArticlePreview(
            PageMetadata.FindImageUrl(page, response.RequestMessage!.RequestUri!),
            PageMetadata.FindDescription(page));
    }

    /// <summary>The encoded image at <paramref name="imageUrl"/>, or <c>null</c> when it is not an image or is too large.</summary>
    public async Task<byte[]?> GetImageAsync(Uri imageUrl, CancellationToken cancellationToken)
    {
        using var response = await GetAsync(imageUrl, "image/*", cancellationToken);

        if (!response.IsSuccessStatusCode ||
            response.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true ||
            response.Content.Headers.ContentLength > _options.MaxImageBytes)
        {
            return null;
        }

        var image = await ReadAsync(response, _options.MaxImageBytes + 1, cancellationToken);

        return image.Length > _options.MaxImageBytes ? null : image;
    }

    private Task<HttpResponseMessage> GetAsync(Uri url, string accept, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));

        return httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    // What the site says the page is written in. Only the head is read, which is ASCII in
    // practice, but a description in another encoding would otherwise come out as nonsense.
    private static Encoding EncodingOf(HttpResponseMessage response)
    {
        try
        {
            return response.Content.Headers.ContentType?.CharSet?.Trim('"') is { Length: > 0 } charset
                ? Encoding.GetEncoding(charset)
                : Encoding.UTF8;
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8;
        }
    }

    private static bool IsMediaType(HttpResponseMessage response, params string[] mediaTypes) =>
        mediaTypes.Contains(response.Content.Headers.ContentType?.MediaType, StringComparer.OrdinalIgnoreCase);

    private static async Task<byte[]> ReadAsync(HttpResponseMessage response, int limit, CancellationToken cancellationToken)
    {
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);

        var buffer = new byte[limit];
        var length = await body.ReadAtLeastAsync(buffer, limit, throwOnEndOfStream: false, cancellationToken);

        return buffer.AsSpan(0, length).ToArray();
    }
}
