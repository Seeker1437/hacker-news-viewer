namespace HackerNews.Api.Client;

public sealed class HackerNewsUnavailableException(string message, Exception innerException)
    : Exception(message, innerException);
