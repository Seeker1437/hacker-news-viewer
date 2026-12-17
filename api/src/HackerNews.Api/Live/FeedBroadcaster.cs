using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace HackerNews.Api.Live;

/// <summary>Hands each feed event to every open page.</summary>
public sealed class FeedBroadcaster(int maxSubscribers = FeedBroadcaster.DefaultMaxSubscribers)
{
    public const int DefaultMaxSubscribers = 1000;

    // A page that stops reading must not hold memory for ever.
    private const int BacklogPerSubscriber = 256;

    private readonly ConcurrentDictionary<Channel<FeedEvent>, byte> _subscribers = new();

    public int SubscriberCount => _subscribers.Count;

    public void Publish(FeedEvent feedEvent)
    {
        foreach (var subscriber in _subscribers.Keys)
        {
            if (!subscriber.Writer.TryWrite(feedEvent))
            {
                // It has fallen too far behind to be told everything. Its stream is ended
                // instead of thinned, because a page that reconnects asks for the current
                // state, while a page that silently missed events would stay wrong.
                Forget(subscriber);
            }
        }
    }

    /// <summary>
    /// Every event published from now until <paramref name="cancellationToken"/> is cancelled or
    /// the subscriber falls too far behind, or <c>null</c> when no more subscribers fit.
    /// </summary>
    public IAsyncEnumerable<FeedEvent>? Subscribe(CancellationToken cancellationToken)
    {
        // Two requests at once can both pass this check. The limit guards memory, so being
        // over it by a handful for a moment does no harm.
        if (_subscribers.Count >= maxSubscribers)
        {
            return null;
        }

        var channel = Channel.CreateBounded<FeedEvent>(new BoundedChannelOptions(BacklogPerSubscriber)
        {
            SingleReader = true,
        });
        _subscribers.TryAdd(channel, 0);

        // A request can end before anything starts reading, so reading cannot be what cleans up.
        var cancelled = cancellationToken.UnsafeRegister(
            static (state, _) =>
            {
                var (broadcaster, subscriber) = ((FeedBroadcaster, Channel<FeedEvent>))state!;
                broadcaster.Forget(subscriber);
            },
            (this, channel));

        return ReadAsync(channel, cancelled, cancellationToken);
    }

    private void Forget(Channel<FeedEvent> subscriber)
    {
        _subscribers.TryRemove(subscriber, out _);
        subscriber.Writer.TryComplete();
    }

    private async IAsyncEnumerable<FeedEvent> ReadAsync(
        Channel<FeedEvent> channel,
        CancellationTokenRegistration cancelled,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var feedEvent in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return feedEvent;
            }
        }
        finally
        {
            Forget(channel);
            await cancelled.DisposeAsync();
        }
    }
}
