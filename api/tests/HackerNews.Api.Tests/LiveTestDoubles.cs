using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Net;
using System.Text;

namespace HackerNews.Api.Tests;

/// <summary>Stands in for Hacker News' change streams. Each path is a stream a test writes events to.</summary>
internal sealed class StubStreamHandler : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, Pipe> _streams = new();
    private readonly ConcurrentQueue<HttpRequestMessage> _requests = new();

    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;

    /// <summary>How many requests fail before one is answered.</summary>
    public int FailuresBeforeAnswering { get; set; }

    public IReadOnlyCollection<HttpRequestMessage> Requests => _requests;

    public HttpClient CreateClient() => new(this) { BaseAddress = StubHackerNewsHandler.BaseAddress };

    public async Task SendAsync(string path, string eventType, string data)
    {
        var writer = _streams.GetOrAdd(path, _ => new Pipe()).Writer;
        await writer.WriteAsync(Encoding.UTF8.GetBytes($"event: {eventType}\ndata: {data}\n\n"));
    }

    public Task PutAsync(string path, string data) => SendAsync(path, "put", $$"""{"path":"/","data":{{data}}}""");

    public void Close(string path) => _streams.GetOrAdd(path, _ => new Pipe()).Writer.Complete();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _requests.Enqueue(request);

        if (FailuresBeforeAnswering > 0)
        {
            FailuresBeforeAnswering--;
            throw new HttpRequestException("Connection refused");
        }

        var pipe = _streams.GetOrAdd(request.RequestUri!.AbsolutePath, _ => new Pipe());
        var content = new StreamContent(pipe.Reader.AsStream());
        content.Headers.ContentType = new("text/event-stream");
        return Task.FromResult(new HttpResponseMessage(StatusCode) { Content = content });
    }
}
