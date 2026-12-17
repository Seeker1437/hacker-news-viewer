using System.ComponentModel.DataAnnotations;
using HackerNews.Api.Stories;
using Microsoft.AspNetCore.Mvc;

namespace HackerNews.Api.Controllers;

[ApiController]
[Route("api/stories/{id:int}/comments")]
[Produces("application/json")]
public sealed class StoryCommentsController(StoryComments comments) : ControllerBase
{
    /// <summary>
    /// Returns the first comment threads of a story in Hacker News' ranking, each with a few
    /// replies nested under it. Replies that are not included are counted.
    /// </summary>
    /// <param name="id">A story on the newest list or the front page.</param>
    /// <param name="threads">How many threads to return.</param>
    [HttpGet]
    [ProducesResponseType<CommentPage>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CommentPage>> Get(
        int id,
        [FromQuery, Range(1, StoryComments.MaxThreads)] int threads = StoryComments.DefaultThreads,
        CancellationToken cancellationToken = default)
    {
        var page = await comments.GetAsync(id, threads, cancellationToken);

        return page is null ? NotFound() : page;
    }
}
