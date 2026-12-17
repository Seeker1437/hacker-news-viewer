namespace HackerNews.Api.Client;

public sealed record HackerNewsItem(
    int Id,
    string? Type = null,
    string? Title = null,
    string? Url = null,
    string? By = null,
    long Time = 0,
    bool Deleted = false,
    bool Dead = false,
    int Score = 0,
    int Descendants = 0,
    string? Text = null,
    IReadOnlyList<int>? Kids = null);
