using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Live;
using soft.square.net.ModularBlazor.BlzWebClient.Services.Live;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>
/// The channel restarting for a new identity (acting as another member, or returning), over a fake hub that behaves like
/// SignalR's: a start goes through Connecting, a cancelled start only gives up when its attempt ends, a stopped connection
/// reports its close late, and invoking a hub method throws unless connected. The channel must never say Connected while a
/// subscription is not joined on a live connection.
/// </summary>
public sealed class LiveChannelRestartTests
{
    private readonly HubLike _hub = new();
    private readonly LiveChannel _channel;
    private readonly List<LiveResync> _resyncs = [];

    public LiveChannelRestartTests()
    {
        _channel = new LiveChannel(_hub, NullLogger<LiveChannel>.Instance,
            new LiveChannelOptions { RetryDelays = [TimeSpan.Zero, TimeSpan.FromMilliseconds(10)] });
        _channel.Resync += r => { lock (_resyncs) _resyncs.Add(r); return Task.CompletedTask; };
    }

    private async Task<IAsyncDisposable> ConnectedWithPostAsync()
    {
        await _channel.StartAsync();
        await _channel.Connecting;
        var subscription = await _channel.SubscribeAsync("content:post:35", _ => Task.CompletedTask, fromSequence: 7);
        _channel.State.ShouldBe(LiveState.Connected);
        _hub.Joined.ShouldBe(["content:post:35"]);
        _hub.Joined.Clear();
        lock (_resyncs) _resyncs.Clear();
        return subscription;
    }

    /// <summary>Waits until the channel's newest connection round has ended (rounds may follow one another).</summary>
    private async Task SettledAsync()
    {
        for (var i = 0; i < 100; i++)
        {
            var loop = _channel.Connecting;
            await loop;
            await Task.Delay(20);
            if (ReferenceEquals(loop, _channel.Connecting) && loop.IsCompleted) return;
        }
        throw new TimeoutException("The channel kept reconnecting.");
    }

    [Fact(Timeout = 15000)]
    public async Task The_old_connections_late_close_while_the_new_one_connects_does_not_lose_the_join()
    {
        await using var post = await ConnectedWithPostAsync();

        // The identity changes: LiveChannelExtensions stops and starts the channel.
        _hub.HoldStarts();
        await _channel.StopAsync();
        await _channel.StartAsync();
        await _hub.ConnectingAsync(); // the new connection is Connecting

        await _hub.RaiseLateCloseAsync(); // the stopped connection's close arrives now
        // Give a second connection round (if the close started one) time to find the hub still Connecting.
        await Task.WhenAny(_channel.Connecting, Task.Delay(300));
        await Task.Delay(50);
        _hub.ReleaseStarts();
        await SettledAsync();

        _channel.State.ShouldBe(LiveState.Connected);
        _hub.IsConnected.ShouldBeTrue();
        _hub.Joined.ShouldBe(["content:post:35"]);
        lock (_resyncs) _resyncs.ShouldBe([new LiveResync("content:post:35", 7, LiveResyncReason.Reconnected)]);
    }

    [Fact(Timeout = 15000)]
    public async Task The_old_connections_late_close_after_the_new_one_is_up_joins_again()
    {
        await using var post = await ConnectedWithPostAsync();

        await _channel.StopAsync();
        await _channel.StartAsync();
        await SettledAsync();
        _hub.Joined.ShouldBe(["content:post:35"]);
        _hub.Joined.Clear();

        await _hub.RaiseLateCloseAsync(); // arrives after the new connection joined
        await SettledAsync();

        _channel.State.ShouldBe(LiveState.Connected);
        _hub.IsConnected.ShouldBeTrue();
        // Either ignored, or taken as a drop and joined again: never left unjoined.
        _hub.ServerTopics.ShouldBe(["content:post:35"]);
    }

    [Fact(Timeout = 15000)]
    public async Task A_join_that_throws_while_connecting_is_retried_not_reported_as_connected()
    {
        await _channel.SubscribeAsync("content:post:35", _ => Task.CompletedTask, fromSequence: 7);
        _hub.FailJoins = 1; // the connection went away between the start and the join, with no close

        await _channel.StartAsync();
        await SettledAsync();

        _channel.State.ShouldBe(LiveState.Connected);
        _hub.Starts.ShouldBe(2);
        _hub.ServerTopics.ShouldBe(["content:post:35"]);
        lock (_resyncs) _resyncs.ShouldBe([new LiveResync("content:post:35", 7, LiveResyncReason.Subscribed)]);
    }

    [Fact(Timeout = 15000)]
    public async Task A_subscription_whose_join_throws_on_a_dead_connection_reconnects_and_joins()
    {
        await _channel.StartAsync();
        await SettledAsync();
        _hub.DieSilently(); // no close comes (as after a start that was cancelled behind the channel's back)

        await using var post = await _channel.SubscribeAsync("content:post:35", _ => Task.CompletedTask, fromSequence: 7);
        await SettledAsync();

        _channel.State.ShouldBe(LiveState.Connected);
        _hub.ServerTopics.ShouldBe(["content:post:35"]);
        lock (_resyncs) _resyncs.ShouldContain(r => r.Topic == "content:post:35");
    }

    [Fact(Timeout = 15000)]
    public async Task Restarting_many_times_in_a_row_ends_connected_and_joined()
    {
        await using var post = await ConnectedWithPostAsync();

        for (var i = 0; i < 20; i++)
        {
            await _channel.StopAsync();
            _ = _hub.RaiseLateCloseAsync(); // races with the start below
            await _channel.StartAsync();
        }
        await _hub.RaiseLateCloseAsync();
        await SettledAsync();

        _channel.State.ShouldBe(LiveState.Connected);
        _hub.IsConnected.ShouldBeTrue();
        _hub.ServerTopics.ShouldBe(["content:post:35"]);
    }

    [Fact(Timeout = 15000)]
    public async Task A_subscription_says_when_it_is_joined_and_is_told_on_every_join()
    {
        var joins = 0;
        var subscription = (ILiveSubscription)await _channel.SubscribeAsync("user:alice", _ => Task.CompletedTask,
            options: new LiveSubscribeOptions { OnJoined = () => { Interlocked.Increment(ref joins); return Task.CompletedTask; } });
        subscription.IsJoined.ShouldBeFalse();
        var whenJoined = subscription.WhenJoinedAsync();
        whenJoined.IsCompleted.ShouldBeFalse();

        await _channel.StartAsync();
        await whenJoined;
        subscription.IsJoined.ShouldBeTrue();
        await SettledAsync(); // OnJoined runs after the round says Connected
        joins.ShouldBe(1); // a first join without a sequence raises no resync, but OnJoined comes

        // Restart for a new identity: not joined meanwhile, joined again after, told again.
        await _channel.StopAsync();
        subscription.IsJoined.ShouldBeFalse();
        var again = subscription.WhenJoinedAsync();
        again.IsCompleted.ShouldBeFalse();
        await _channel.StartAsync();
        await again;
        await SettledAsync();
        joins.ShouldBe(2);
        _hub.ServerTopics.ShouldBe(["user:alice"]);

        await subscription.DisposeAsync();
        subscription.IsJoined.ShouldBeFalse();
    }

    [Fact(Timeout = 15000)]
    public async Task Waiting_for_a_refused_subscription_fails_with_the_reason()
    {
        await _channel.StartAsync();
        await SettledAsync();
        var subscription = (ILiveSubscription)await _channel.SubscribeAsync("content:post:35", _ => Task.CompletedTask);
        await _hub.RevokeAsync("content:post:35");

        var error = await Should.ThrowAsync<LiveSubscriptionException>(() => subscription.WhenJoinedAsync());
        error.Error.ShouldBe("revoked");
        subscription.IsJoined.ShouldBeFalse();
    }

    /// <summary>
    /// A transport that behaves like a SignalR <c>HubConnection</c> used the way the old <see cref="HubLiveTransport"/> did:
    /// a start of a hub that is not Disconnected returns at once, a cancelled start leaves the hub Connecting until the
    /// attempt ends (then Disconnected), a stop raises <see cref="Closed"/> later, and hub calls throw unless Connected.
    /// </summary>
    private sealed class HubLike : ILiveTransport
    {
        private enum HubState { Disconnected, Connecting, Connected }

        private readonly object _lock = new();
        private HubState _state;
        private TaskCompletionSource? _hold;
        private int _lateCloses;

        public Func<Exception?, Task>? Closed { get; set; }
        public Func<LiveMessage, Task>? Received { get; set; }
        public Func<string, Task>? Revoked { get; set; }

        public bool IsConnected { get { lock (_lock) return _state == HubState.Connected; } }
        public int Starts { get; private set; }
        public int FailJoins { get; set; }
        public List<string> Joined { get; } = [];

        /// <summary>What the server has joined on the current connection.</summary>
        public List<string> ServerTopics { get; } = [];

        /// <summary>Waits until a start is Connecting.</summary>
        public async Task ConnectingAsync()
        {
            for (var i = 0; i < 500; i++)
            {
                lock (_lock) if (_state == HubState.Connecting) return;
                await Task.Delay(10);
            }
            throw new TimeoutException("No start began.");
        }

        public void HoldStarts() { lock (_lock) _hold = new(TaskCreationOptions.RunContinuationsAsynchronously); }

        public void ReleaseStarts()
        {
            TaskCompletionSource? hold;
            lock (_lock) { hold = _hold; _hold = null; }
            hold?.TrySetResult();
        }

        public async Task StartAsync(CancellationToken ct)
        {
            Task wait;
            lock (_lock)
            {
                if (_state != HubState.Disconnected) return; // SignalR's hub: already starting or started
                Starts++;
                _state = HubState.Connecting;
                ServerTopics.Clear();
                wait = _hold?.Task ?? Task.CompletedTask;
            }
            await wait; // the attempt runs to its end even when the caller gives up
            lock (_lock)
            {
                if (ct.IsCancellationRequested)
                {
                    _state = HubState.Disconnected;
                    throw new OperationCanceledException(ct);
                }
                _state = HubState.Connected;
            }
        }

        public Task StopAsync(CancellationToken ct)
        {
            lock (_lock)
            {
                if (_state == HubState.Disconnected) return Task.CompletedTask;
                _state = HubState.Disconnected;
                ServerTopics.Clear();
                _lateCloses++; // SignalR raises Closed on its own, after the stop returned
            }
            return Task.CompletedTask;
        }

        public Task RaiseLateCloseAsync()
        {
            lock (_lock)
            {
                if (_lateCloses == 0) return Task.CompletedTask;
                _lateCloses--;
            }
            return Closed?.Invoke(null) ?? Task.CompletedTask;
        }

        public void DieSilently()
        {
            lock (_lock)
            {
                _state = HubState.Disconnected;
                ServerTopics.Clear();
            }
        }

        public Task<LiveJoinResult> SubscribeAsync(string topic, CancellationToken ct)
        {
            lock (_lock)
            {
                if (FailJoins > 0)
                {
                    FailJoins--;
                    _state = HubState.Disconnected;
                    ServerTopics.Clear();
                    throw new InvalidOperationException("The 'InvokeCoreAsync' method cannot be called if the connection is not active");
                }
                if (_state != HubState.Connected)
                    throw new InvalidOperationException("The 'InvokeCoreAsync' method cannot be called if the connection is not active");
                Joined.Add(topic);
                ServerTopics.Add(topic);
            }
            return Task.FromResult(new LiveJoinResult(true));
        }

        public Task RevokeAsync(string topic) => Revoked!(topic);

        public Task UnsubscribeAsync(string topic, CancellationToken ct)
        {
            lock (_lock) ServerTopics.Remove(topic);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
