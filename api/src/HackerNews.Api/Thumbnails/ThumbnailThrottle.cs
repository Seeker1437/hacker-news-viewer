using Microsoft.Extensions.Options;

namespace HackerNews.Api.Thumbnails;

/// <summary>
/// One page asks for twenty thumbnails at once. This bounds how many articles are being
/// fetched and decoded at a time, across every request, so memory use stays predictable.
/// </summary>
public sealed class ThumbnailThrottle(IOptions<ThumbnailOptions> options) : IDisposable
{
    private readonly SemaphoreSlim _slots = new(options.Value.MaxConcurrentLoads);

    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> load, CancellationToken cancellationToken)
    {
        await _slots.WaitAsync(cancellationToken);

        try
        {
            return await load(cancellationToken);
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose() => _slots.Dispose();
}
