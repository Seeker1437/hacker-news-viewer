using HackerNews.Api.Stories;
using HackerNews.Api.Thumbnails;
using Microsoft.AspNetCore.Mvc;

namespace HackerNews.Api.Controllers;

[ApiController]
[Route("api/stories")]
[Produces("application/json")]
public sealed class StoriesController(
    INewestStoriesProvider provider,
    ArticleSummaries summaries,
    SummaryReader reader) : ControllerBase
{
    /// <summary>Returns one page of the newest or the front-page Hacker News stories, optionally filtered by title.</summary>
    [HttpGet]
    [ProducesResponseType<StoryFeedPage>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<StoryFeedPage>> GetNewest(
        [FromQuery] StoryQuery query,
        CancellationToken cancellationToken)
    {
        var stories = query.Feed == StoryFeedKind.Top
            ? await provider.GetTopStoriesAsync(cancellationToken)
            : await provider.GetNewestStoriesAsync(cancellationToken);
        var page = StoryFeed.Page(stories, query);

        var items = summaries.Fill(page.Items);

        // What is still missing is read in the background and reaches the page as an event.
        reader.ReadAhead(items);

        return page with { Items = items };
    }
}
