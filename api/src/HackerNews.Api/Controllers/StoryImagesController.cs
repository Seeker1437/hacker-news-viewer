using HackerNews.Api.Thumbnails;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Controllers;

[ApiController]
[Route("api/stories/{id:int}/image")]
public sealed class StoryImagesController(StoryThumbnails thumbnails, IOptions<ThumbnailOptions> options) : ControllerBase
{
    /// <summary>Returns a small preview image for a story's article, when the article offers one.</summary>
    [HttpGet]
    [Produces("image/webp")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var webp = await thumbnails.GetAsync(id, cancellationToken);

        // "No image" is cached by the browser as well, so scrolling back does not ask again.
        Response.Headers.CacheControl = $"public, max-age={(int)options.Value.CacheDuration.TotalSeconds}";

        return webp is null ? NotFound() : File(webp, "image/webp");
    }
}
