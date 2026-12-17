using System.Net;
using System.Text.RegularExpressions;

namespace HackerNews.Api.Stories;

public static partial class StoryExcerpt
{
    public const int MaxLength = 280;

    /// <summary>
    /// Turns the HTML a story's author wrote into a short run of plain text, or <c>null</c> when
    /// nothing readable is left. No markup survives, so a page can show the result as text and
    /// never has to decide which HTML from another site is safe.
    /// </summary>
    public static string? From(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        // Tags go before entities are decoded, so an escaped "&lt;b&gt;" the author typed
        // stays as the visible text "<b>" instead of being mistaken for markup.
        var text = Tag().Replace(html, match => BreaksText(match.Groups["name"].ValueSpan) ? " " : "");
        return FromText(WebUtility.HtmlDecode(text));
    }

    /// <summary>
    /// A short run of <paramref name="text"/> that is plain text already, or <c>null</c> when it is empty.
    /// Nothing is removed as markup, so the result must be shown as text, never as HTML.
    /// </summary>
    public static string? FromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        text = Whitespace().Replace(text, " ").Trim();

        return text.Length == 0 ? null : Shorten(text);
    }

    /// <summary>
    /// The paragraphs of the HTML a comment's author wrote, as plain text, and whether they were
    /// cut to keep within <paramref name="maxLength"/> characters in all. No markup survives.
    /// </summary>
    public static (IReadOnlyList<string> Paragraphs, bool Truncated) Paragraphs(string? html, int maxLength)
    {
        List<string> paragraphs = [];
        var room = maxLength;

        // Hacker News separates paragraphs with a bare <p> and never closes it.
        foreach (var part in (html ?? "").Split("<p>"))
        {
            var text = Tag().Replace(part, match => BreaksText(match.Groups["name"].ValueSpan) ? " " : "");
            text = Whitespace().Replace(WebUtility.HtmlDecode(text), " ").Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (text.Length > room)
            {
                paragraphs.Add(Shorten(text, room));
                return (paragraphs, true);
            }

            paragraphs.Add(text);
            room -= text.Length;
            if (room == 0)
            {
                break;
            }
        }

        return (paragraphs, false);
    }

    private static bool BreaksText(ReadOnlySpan<char> tagName) =>
        tagName.Equals("p", StringComparison.OrdinalIgnoreCase) ||
        tagName.Equals("br", StringComparison.OrdinalIgnoreCase) ||
        tagName.Equals("pre", StringComparison.OrdinalIgnoreCase);

    private static string Shorten(string text, int maxLength = MaxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        var end = Math.Max(1, maxLength - 1);
        var lastSpace = text.LastIndexOf(' ', end);
        if (lastSpace >= maxLength / 2)
        {
            // Stop at the end of a word, unless that would throw away half the excerpt.
            end = lastSpace;
        }
        else if (char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }

        return string.Concat(text.AsSpan(0, end).TrimEnd(" ,;:-"), "…");
    }

    [GeneratedRegex(@"</?(?<name>[a-zA-Z][a-zA-Z0-9]*)[^>]*>", RegexOptions.NonBacktracking)]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+", RegexOptions.NonBacktracking)]
    private static partial Regex Whitespace();
}
