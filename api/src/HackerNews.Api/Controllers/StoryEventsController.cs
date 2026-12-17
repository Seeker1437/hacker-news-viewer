using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HackerNews.Api.Live;
using Microsoft.AspNetCore.Mvc;

namespace HackerNews.Api.Controllers;

[ApiController]
[Route("api/stories/events")]
public sealed class StoryEventsController(FeedBroadcaster broadcaster) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// A server-sent event stream of changes to the feed: <c>newest</c> when a story arrives,
    /// <c>story</c> when a score or comment count changes, <c>summary</c> when an article's
    /// description is learned, and <c>ping</c> to keep the connection open.
    /// </summary>
    [HttpGet]
    [Produces("text/event-stream")]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public IResult Get(CancellationToken cancellationToken)
    {
        if (broadcaster.Subscribe(cancellationToken) is not { } events)
        {
            // Every place is taken. The page keeps working without live updates and asks again later.
            Response.Headers.RetryAfter = "30";
            return TypedResults.Problem(
                title: "Too many open live-update streams.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return TypedResults.ServerSentEvents(EventsAsync(events, cancellationToken));
    }

    private static async IAsyncEnumerable<SseItem<string>> EventsAsync(
        IAsyncEnumerable<FeedEvent> events,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Sent at once so the response starts and the page knows the stream is open.
        yield return Message(new Heartbeat());

        await foreach (var feedEvent in events.WithCancellation(cancellationToken))
        {
            yield return Message(feedEvent);
        }
    }

    private static SseItem<string> Message(FeedEvent feedEvent) =>
        new(JsonSerializer.Serialize(feedEvent, feedEvent.GetType(), Json), feedEvent.Name);
}
