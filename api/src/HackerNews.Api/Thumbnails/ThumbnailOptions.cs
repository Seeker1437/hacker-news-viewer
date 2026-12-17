using System.ComponentModel.DataAnnotations;

namespace HackerNews.Api.Thumbnails;

public sealed class ThumbnailOptions
{
    public const string SectionName = "Thumbnails";

    /// <summary>Pixel size of the served image. A card shows it at about half this width, so it stays sharp on dense screens.</summary>
    [Range(16, 1024)]
    public int Width { get; set; } = 640;

    [Range(16, 1024)]
    public int Height { get; set; } = 360;

    /// <summary>How much of an article is read. The tags that name its image sit in the head, near the start.</summary>
    [Range(1024, 4 * 1024 * 1024)]
    public int MaxPageBytes { get; set; } = 512 * 1024;

    [Range(1024, 32 * 1024 * 1024)]
    public int MaxImageBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>Time allowed for one article and its image together.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:01:00")]
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary>How many articles are being fetched and resized at once, across all requests.</summary>
    [Range(1, 32)]
    public int MaxConcurrentLoads { get; set; } = 4;

    /// <summary>How long a result is kept, whether an image was found or not.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// Read the articles of stories shown without a summary as soon as the list is served,
    /// not only when a browser asks for a thumbnail. Turn off to contact article sites less.
    /// </summary>
    public bool ReadSummariesAhead { get; set; } = true;
}
