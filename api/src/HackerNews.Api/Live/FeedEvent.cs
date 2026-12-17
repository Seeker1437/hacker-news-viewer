using System.Text.Json.Serialization;

namespace HackerNews.Api.Live;

/// <summary>Something a reader's open page should hear about. <paramref name="Name"/> is the event's name on the wire.</summary>
public abstract record FeedEvent([property: JsonIgnore] string Name);

/// <summary>A story newer than any seen before has arrived.</summary>
public sealed record NewestChanged(int Newest) : FeedEvent("newest");

/// <summary>A story already in the feed has a new score or comment count.</summary>
public sealed record StoryChanged(int Id, int Score, int Comments) : FeedEvent("story");

/// <summary>An article's own description has been read for a story whose author wrote none.</summary>
public sealed record SummaryFound(int Id, string Summary) : FeedEvent("summary");

/// <summary>Nothing happened. Sent so proxies keep an idle connection open.</summary>
public sealed record Heartbeat() : FeedEvent("ping");
