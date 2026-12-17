using System.ComponentModel.DataAnnotations;

namespace HackerNews.Api.Stories;

public sealed class StoryQuery
{
    public const int MaxPageSize = 100;

    /// <summary>Which list to read. Newest unless stated.</summary>
    [EnumDataType(typeof(StoryFeedKind))]
    public StoryFeedKind Feed { get; init; }

    [StringLength(100)]
    public string? Search { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; init; } = 20;

    /// <summary>
    /// The newest story id the reader's list started from. Stories newer than it are
    /// counted, not listed, so pages do not shift while the reader moves through them.
    /// Omit it to start from the newest story now.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int? Anchor { get; init; }
}
