using HackerNews.Api.Live;

namespace HackerNews.Api.Tests.Live;

public class FeedBroadcasterTests
{
    private readonly FeedBroadcaster _broadcaster = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<List<FeedEvent>> TakeAsync(IAsyncEnumerable<FeedEvent> events, int count)
    {
        List<FeedEvent> taken = [];
        await foreach (var feedEvent in events)
        {
            taken.Add(feedEvent);
            if (taken.Count == count)
            {
                break;
            }
        }

        return taken;
    }

    [Fact]
    public async Task Gives_every_subscriber_every_event_in_order()
    {
        var first = _broadcaster.Subscribe(Token)!;
        var second = _broadcaster.Subscribe(Token)!;

        _broadcaster.Publish(new NewestChanged(7));
        _broadcaster.Publish(new StoryChanged(7, 2, 1));

        FeedEvent[] expected = [new NewestChanged(7), new StoryChanged(7, 2, 1)];
        Assert.Equal(expected, await TakeAsync(first, 2));
        Assert.Equal(expected, await TakeAsync(second, 2));
    }

    [Fact]
    public async Task A_subscriber_hears_nothing_from_before_it_subscribed()
    {
        _broadcaster.Publish(new NewestChanged(1));
        var events = _broadcaster.Subscribe(Token)!;
        _broadcaster.Publish(new NewestChanged(2));

        Assert.Equal([new NewestChanged(2)], await TakeAsync(events, 1));
    }

    [Fact]
    public async Task Forgets_a_subscriber_that_stops_listening()
    {
        var events = _broadcaster.Subscribe(Token)!;
        Assert.Equal(1, _broadcaster.SubscriberCount);
        _broadcaster.Publish(new Heartbeat());

        await TakeAsync(events, 1);

        Assert.Equal(0, _broadcaster.SubscriberCount);
    }

    [Fact]
    public async Task Forgets_a_subscriber_whose_request_is_cancelled()
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var reading = TakeAsync(_broadcaster.Subscribe(request.Token)!, 1);

        await request.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
        Assert.Equal(0, _broadcaster.SubscriberCount);
    }

    [Fact]
    public void Forgets_a_subscriber_whose_request_ends_before_anything_reads()
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _broadcaster.Subscribe(request.Token);
        Assert.Equal(1, _broadcaster.SubscriberCount);

        request.Cancel();

        Assert.Equal(0, _broadcaster.SubscriberCount);
    }

    [Fact]
    public async Task Ends_the_stream_of_a_subscriber_that_falls_too_far_behind()
    {
        var events = _broadcaster.Subscribe(Token)!;

        for (var id = 1; id <= 300; id++)
        {
            _broadcaster.Publish(new NewestChanged(id));
        }

        // It is not thinned: it gets what it was sent in order, then the stream ends so the page reconnects.
        List<FeedEvent> heard = [];
        await foreach (var feedEvent in events)
        {
            heard.Add(feedEvent);
        }

        Assert.Equal(256, heard.Count);
        Assert.Equal(new NewestChanged(1), heard[0]);
        Assert.Equal(new NewestChanged(256), heard[^1]);
        Assert.Equal(0, _broadcaster.SubscriberCount);
    }

    [Fact]
    public void Turns_a_subscriber_away_when_every_place_is_taken()
    {
        var broadcaster = new FeedBroadcaster(maxSubscribers: 2);
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(Token);

        Assert.NotNull(broadcaster.Subscribe(leaving.Token));
        Assert.NotNull(broadcaster.Subscribe(Token));
        Assert.Null(broadcaster.Subscribe(Token));

        leaving.Cancel();

        Assert.NotNull(broadcaster.Subscribe(Token));
    }

    [Fact]
    public void Publishing_to_nobody_is_harmless()
    {
        _broadcaster.Publish(new Heartbeat());

        Assert.Equal(0, _broadcaster.SubscriberCount);
    }
}
