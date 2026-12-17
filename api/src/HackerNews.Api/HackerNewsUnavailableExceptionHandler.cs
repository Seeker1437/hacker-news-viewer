using HackerNews.Api.Client;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace HackerNews.Api;

public sealed class HackerNewsUnavailableExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<HackerNewsUnavailableExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not HackerNewsUnavailableException)
        {
            return false;
        }

        logger.LogWarning(exception, "Hacker News is unavailable");

        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "Hacker News is unavailable",
                Detail = "The newest stories could not be loaded from Hacker News. Please try again shortly.",
            },
        });
    }
}
