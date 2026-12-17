using System.Net;
using System.Text.RegularExpressions;

namespace HackerNews.Api.Thumbnails;

/// <summary>Reads what a page offers for link previews: a picture and a description of itself.</summary>
public static partial class PageMetadata
{
    // Both patterns run over a stranger's page, so they use the engine that cannot backtrack.
    [GeneratedRegex(@"<meta\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex MetaTag();

    [GeneratedRegex(
        """([\w:-]+)\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s"'>]+))""",
        RegexOptions.NonBacktracking)]
    private static partial Regex Attribute();

    /// <summary>The preview image named by <paramref name="html"/>, or <c>null</c> when it names none that can be fetched.</summary>
    public static Uri? FindImageUrl(string html, Uri pageUrl)
    {
        foreach (var candidate in Preferred(html, ImagePreference, 5))
        {
            if (Uri.TryCreate(pageUrl, candidate, out var url) &&
                (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps))
            {
                return url;
            }
        }

        return null;
    }

    /// <summary>The description <paramref name="html"/> gives of itself, as the page wrote it, or <c>null</c>.</summary>
    public static string? FindDescription(string html) => Preferred(html, DescriptionPreference, 3).FirstOrDefault();

    // The contents of the meta tags that "preference" ranks, most preferred first.
    private static IEnumerable<string> Preferred(string html, Func<string, int?> preference, int ranks)
    {
        var candidates = new string?[ranks];

        foreach (Match tag in MetaTag().Matches(html))
        {
            string? key = null;
            string? content = null;

            foreach (Match attribute in Attribute().Matches(tag.Value))
            {
                var value = attribute.Groups[2].Value + attribute.Groups[3].Value + attribute.Groups[4].Value;

                switch (attribute.Groups[1].Value.ToLowerInvariant())
                {
                    case "property" or "name":
                        key ??= value.Trim();
                        break;
                    case "content":
                        content = WebUtility.HtmlDecode(value).Trim();
                        break;
                }
            }

            if (key is not null && !string.IsNullOrEmpty(content) && preference(key) is { } rank)
            {
                candidates[rank] ??= content;
            }
        }

        return candidates.OfType<string>();
    }

    // Most to least preferred. Sites that set several usually point them at the same picture.
    private static int? ImagePreference(string key) => key.ToLowerInvariant() switch
    {
        "og:image:secure_url" => 0,
        "og:image" => 1,
        "og:image:url" => 2,
        "twitter:image" => 3,
        "twitter:image:src" => 4,
        _ => null,
    };

    // The plain "description" comes last: it is written for search engines and is often stale.
    private static int? DescriptionPreference(string key) => key.ToLowerInvariant() switch
    {
        "og:description" => 0,
        "twitter:description" => 1,
        "description" => 2,
        _ => null,
    };
}
