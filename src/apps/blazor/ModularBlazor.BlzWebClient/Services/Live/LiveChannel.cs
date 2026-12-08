using Microsoft.Extensions.Logging;
using soft.square.net.ModularBlazor.Abstractions.Live;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services.Live;

/// <summary>The wire to the live hub (SignalR in the app, a fake in tests).</summary>
public interface ILiveTransport : IAsyncDisposable
{
    /// <summary>
    /// The current connection dropped. Not raised by a failed start, nor by <see cref="StopAsync"/>, nor for a connection
    /// that is no longer the current one (a transport may still do so late; the channel ignores a close while it is not
    /// connected, and checks <see cref="IsConnected"/> itself before it says it is).
    /// </summary>
    Func<Exception?, Task>? Closed { get; set; }

    Func<LiveMessage, Task>? Received { get; set; }

    /// <summary>The server dropped a topic: the user lost the right.</summary>
    Func<string, Task>? Revoked { get; set; }

    /// <summary>The current connection is up: hub methods can be invoked on it.</summary>
    bool IsConnected { get; }

    /// <summary>Opens a new connection, whatever state an earlier one is in (it is dropped).</summary>
    Task StartAsync(CancellationToken ct);

    Task StopAsync(CancellationToken ct);

    /// <returns>The server's answer: <c>Error</c> is set when it refused.</returns>
    Task<LiveJoinResult> SubscribeAsync(string topic, CancellationToken ct);

    Task UnsubscribeAsync(string topic, CancellationToken ct);
}

public sealed record LiveJoinResult(bool Ok, string? Error = null);

public sealed class LiveChannelOptions
{
    /// <summary>Waits before each connection attempt; the last one repeats.</summary>
    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } =
        [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];
}

/// <summary>
/// <see cref="ILiveChannel"/> over an <see cref="ILiveTransport"/>: subscriptions are kept here and joined on the
/// server whenever the transport connects; the connection is retried (<see cref="LiveChannelOptions.RetryDelays"/>)
/// for as long as the channel is started (the user is signed in). Sequences are tracked per subscription: duplicates
/// are dropped, a gap or a reconnect raises a resync.
/// <para>A connection round says <see cref="LiveState.Connected"/> only when every topic's join went through and the
/// transport is still connected; a join that throws ends the round (the connection is dropped and tried again). Each round
/// has a generation: a round that a newer one (or a stop) replaced changes nothing. A close while the channel is not
/// connected is ignored: it belongs to a connection the channel already left (a restart for a new identity stops the old
/// connection, and SignalR reports that close late), or to a round that checks the connection itself.</para>
/// </summary>
public sealed class LiveChannel : ILiveChannel, IAsyncDisposable
{
    private readonly ILiveTransport _transport;
    private readonly ILogger<LiveChannel> _log;
    private readonly LiveChannelOptions _options;
    private readonly Dictionary<string, TopicState> _topics = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1); // joins, leaves and (re)connects, one at a time
    private readonly object _rounds = new(); // _started, _generation, _run, _loop, State
    private CancellationTokenSource? _run;
    private Task _loop = Task.CompletedTask;
    private int _generation;
    private bool _started;
    private bool _connected; // under _gate
    private bool _everConnected; // under _gate

    public LiveChannel(ILiveTransport transport, ILogger<LiveChannel> log, LiveChannelOptions? options = null)
    {
        _transport = transport;
        _log = log;
        _options = options ?? new LiveChannelOptions();
        _transport.Received = OnReceivedAsync;
        _transport.Revoked = OnRevokedAsync;
        _transport.Closed = OnClosedAsync;
    }

    public LiveState State { get; private set; } = LiveState.Offline;

    public event Action<LiveState>? StateChanged;

    public event Func<LiveResync, Task>? Resync;

    /// <summary>The current connection loop (tests wait on it).</summary>
    internal Task Connecting
    {
        get { lock (_rounds) return _loop; }
    }

    /// <summary>Connects (and keeps reconnecting) until <see cref="StopAsync"/>. Call when the user signs in.</summary>
    public Task StartAsync()
    {
        lock (_rounds)
        {
            if (_started) return Task.CompletedTask;
            _started = true;
            NewRound();
        }
        return Task.CompletedTask;
    }

    /// <summary>Disconnects and stays offline (the user signed out). Subscriptions are kept for the next start.</summary>
    public async Task StopAsync()
    {
        CancellationTokenSource? run;
        Task loop;
        int generation;
        lock (_rounds)
        {
            if (!_started) return;
            _started = false;
            generation = ++_generation; // whatever round is running is no longer current
            run = _run;
            _run = null;
            loop = _loop;
        }
        run?.Cancel();
        try { await loop; }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log.LogDebug(e, "The live connection loop failed while stopping"); }

        await _gate.WaitAsync();
        try
        {
            MarkDisconnected();
            try { await _transport.StopAsync(CancellationToken.None); }
            catch (Exception e) { _log.LogDebug(e, "Stopping the live connection failed"); }
        }
        finally { _gate.Release(); }
        SetState(LiveState.Offline, generation);
    }

    public async Task<IAsyncDisposable> SubscribeAsync(string topic, Func<LiveMessage, Task> handler, long? fromSequence = null,
        LiveSubscribeOptions? options = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);
        ArgumentNullException.ThrowIfNull(handler);
        var subscription = new Subscription(this, topic, handler, options ?? new LiveSubscribeOptions()) { Last = fromSequence };

        var joined = false;
        var reconnect = false;
        await _gate.WaitAsync(ct);
        try
        {
            if (!_topics.TryGetValue(topic, out var state))
            {
                state = new TopicState();
                _topics[topic] = state;
            }
            state.Subscriptions.Add(subscription);

            if (_connected && !state.Joined)
            {
                LiveJoinResult? result = null;
                try { result = await _transport.SubscribeAsync(topic, ct); }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // The connection is not what the channel thought (it dropped, or a start was abandoned behind it, and no
                    // close came): connect again; the new round joins this topic with the others.
                    _log.LogInformation("Joining live topic {Topic} failed ({Error}); connecting again", topic, e.Message);
                    MarkDisconnected();
                    try { await _transport.StopAsync(CancellationToken.None); }
                    catch (Exception stop) { _log.LogDebug(stop, "Stopping the live connection failed"); }
                    reconnect = true;
                }
                if (result is { Ok: false })
                {
                    _topics.Remove(topic);
                    subscription.Fail(result.Error ?? "refused");
                    throw new LiveSubscriptionException(topic, result.Error ?? "refused");
                }
                if (result is { Ok: true }) state.Joined = true;
            }

            if (_connected && state.Joined)
            {
                subscription.EverJoined = true;
                subscription.SetJoined(true);
                joined = true;
            }
        }
        finally { _gate.Release(); }

        if (reconnect) Reconnect();
        if (joined) await RaiseJoinedAsync(subscription, fromSequence is not null ? LiveResyncReason.Subscribed : null);
        return subscription;
    }

    /// <summary>Starts a new connection round, replacing (cancelling) the current one. Called under <see cref="_rounds"/>.</summary>
    private void NewRound()
    {
        _run?.Cancel();
        _run = new CancellationTokenSource();
        var token = _run.Token;
        var generation = ++_generation;
        _loop = Task.Run(() => ConnectLoopAsync(generation, token), CancellationToken.None);
    }

    private void Reconnect()
    {
        int generation;
        lock (_rounds)
        {
            if (!_started) return;
            NewRound();
            generation = _generation;
        }
        SetState(LiveState.Reconnecting, generation);
    }

    private bool IsCurrent(int generation)
    {
        lock (_rounds) return _started && generation == _generation;
    }

    private async Task ConnectLoopAsync(int generation, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            if (ct.IsCancellationRequested || !IsCurrent(generation)) return;
            SetState(LiveState.Reconnecting, generation);
            var delay = _options.RetryDelays.Count == 0 ? TimeSpan.Zero : _options.RetryDelays[Math.Min(attempt, _options.RetryDelays.Count - 1)];
            try
            {
                if (delay > TimeSpan.Zero) await Task.Delay(delay, ct);
                // A reconnect over a connection that still looks up (a close that was not this connection's): a fresh one.
                if (_transport.IsConnected) await _transport.StopAsync(ct);
                await _transport.StartAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                _log.LogInformation("Live connection attempt {Attempt} failed: {Error}", attempt + 1, e.Message);
                continue;
            }

            var joined = new List<(Subscription Subscription, LiveResyncReason? Reason)>();
            try { await _gate.WaitAsync(ct); }
            catch (OperationCanceledException) { return; }
            bool ok;
            try
            {
                if (ct.IsCancellationRequested || !IsCurrent(generation)) return; // a newer round (or a stop) took over
                ok = await JoinAllAsync(joined, ct);
            }
            finally { _gate.Release(); }

            if (!ok) continue; // the connection is not usable: drop it and try again after the next delay
            if (!SetState(LiveState.Connected, generation)) return;
            foreach (var (subscription, reason) in joined) await RaiseJoinedAsync(subscription, reason);
            return;
        }
    }

    /// <summary>
    /// Joins every topic on the connection just opened. False (and disconnected again) when a join threw or the connection
    /// is gone by the end: the round failed. Called under <see cref="_gate"/>.
    /// </summary>
    private async Task<bool> JoinAllAsync(List<(Subscription, LiveResyncReason?)> joined, CancellationToken ct)
    {
        _connected = true;
        var reconnected = _everConnected;
        var failed = false;
        foreach (var (topic, state) in _topics.ToArray())
        {
            LiveJoinResult result;
            try { result = await _transport.SubscribeAsync(topic, ct); }
            catch (Exception e)
            {
                if (e is not OperationCanceledException)
                    _log.LogInformation("Joining live topic {Topic} failed ({Error}); connecting again", topic, e.Message);
                failed = true;
                break;
            }
            if (!result.Ok)
            {
                _topics.Remove(topic);
                _ = ReportRevokedAsync(state, result.Error ?? "refused");
                continue;
            }
            state.Joined = true;
        }

        if (!failed && !_transport.IsConnected)
        {
            _log.LogInformation("The live connection closed while its topics were joined; connecting again");
            failed = true;
        }
        if (failed)
        {
            MarkDisconnected();
            try { await _transport.StopAsync(CancellationToken.None); }
            catch (Exception e) { _log.LogDebug(e, "Stopping the live connection failed"); }
            return false;
        }

        _everConnected = true;
        foreach (var state in _topics.Values)
        {
            if (!state.Joined) continue;
            foreach (var subscription in state.Subscriptions)
            {
                // Joined before: anything may have been missed while away. New: catch up from the page's sequence.
                LiveResyncReason? reason = subscription.EverJoined || reconnected ? LiveResyncReason.Reconnected
                    : subscription.Last is not null ? LiveResyncReason.Subscribed
                    : null;
                subscription.EverJoined = true;
                subscription.SetJoined(true);
                joined.Add((subscription, reason));
            }
        }
        return true;
    }

    /// <summary>Nothing is joined any more. Called under <see cref="_gate"/>.</summary>
    private void MarkDisconnected()
    {
        _connected = false;
        foreach (var state in _topics.Values)
        {
            state.Joined = false;
            foreach (var subscription in state.Subscriptions) subscription.SetJoined(false);
        }
    }

    private async Task OnClosedAsync(Exception? error)
    {
        bool wasConnected;
        await _gate.WaitAsync();
        try
        {
            wasConnected = _connected;
            if (wasConnected) MarkDisconnected();
        }
        finally { _gate.Release(); }

        if (!wasConnected)
        {
            // An earlier connection's close (the channel already left it), or one during a round, which checks the
            // connection itself before it says Connected. Starting another round here would abandon the one connecting.
            _log.LogDebug("Ignored a live connection close while not connected ({Error})", error?.Message ?? "no error");
            return;
        }
        _log.LogInformation("Live connection closed ({Error}); reconnecting", error?.Message ?? "no error");
        Reconnect();
    }

    private async Task OnReceivedAsync(LiveMessage message)
    {
        if (!_topics.TryGetValue(message.Topic, out var state)) return;
        foreach (var subscription in state.Subscriptions.ToArray())
        {
            if (subscription.Disposed) continue;
            if (message.Sequence is { } sequence && subscription.Last is { } last)
            {
                if (sequence <= last) continue; // already seen
                if (sequence > last + 1)
                {
                    subscription.Last = sequence;
                    await RaiseResyncAsync(subscription, LiveResyncReason.Gap, last);
                    continue; // the catch-up from `last` includes this one
                }
            }
            if (message.Sequence is not null) subscription.Last = message.Sequence;

            try { await subscription.Handler(message); }
            catch (Exception e) { _log.LogWarning(e, "A live message handler of {Topic} failed", message.Topic); }
        }
    }

    private async Task OnRevokedAsync(string topic)
    {
        TopicState? state;
        await _gate.WaitAsync();
        try
        {
            if (!_topics.Remove(topic, out state)) return;
        }
        finally { _gate.Release(); }
        await ReportRevokedAsync(state, "revoked");
    }

    private async Task ReportRevokedAsync(TopicState state, string error)
    {
        foreach (var subscription in state.Subscriptions.ToArray())
        {
            subscription.Disposed = true;
            subscription.Fail(error);
            if (subscription.Options.OnRevoked is not { } revoked) continue;
            try { await revoked(error); }
            catch (Exception e) { _log.LogWarning(e, "A live revocation handler of {Topic} failed", subscription.Topic); }
        }
    }

    /// <summary>Tells a subscription it was joined (<see cref="LiveSubscribeOptions.OnJoined"/>), then raises its resync, if any.</summary>
    private async Task RaiseJoinedAsync(Subscription subscription, LiveResyncReason? reason)
    {
        if (subscription.Options.OnJoined is { } onJoined)
        {
            try { await onJoined(); }
            catch (Exception e) { _log.LogWarning(e, "A live join handler of {Topic} failed", subscription.Topic); }
        }
        if (reason is { } why) await RaiseResyncAsync(subscription, why);
    }

    private async Task RaiseResyncAsync(Subscription subscription, LiveResyncReason reason, long? from = null)
    {
        var resync = new LiveResync(subscription.Topic, reason == LiveResyncReason.Gap ? from : subscription.Last, reason);
        try
        {
            if (subscription.Options.OnResync is { } own) await own(resync);
            if (Resync is { } all)
                foreach (var handler in all.GetInvocationList().Cast<Func<LiveResync, Task>>())
                    await handler(resync);
        }
        catch (Exception e) { _log.LogWarning(e, "A live resync handler of {Topic} failed", subscription.Topic); }
    }

    private async Task LeaveAsync(Subscription subscription)
    {
        await _gate.WaitAsync();
        try
        {
            if (!_topics.TryGetValue(subscription.Topic, out var state) || !state.Subscriptions.Remove(subscription)) return;
            if (state.Subscriptions.Count > 0) return;
            _topics.Remove(subscription.Topic);
            if (!_connected || !state.Joined) return;
            try { await _transport.UnsubscribeAsync(subscription.Topic, CancellationToken.None); }
            catch (Exception e) { _log.LogDebug(e, "Leaving live topic {Topic} failed", subscription.Topic); }
        }
        finally { _gate.Release(); }
    }

    /// <summary>Sets the state when <paramref name="generation"/> is still the current round's; false when it is not.</summary>
    private bool SetState(LiveState state, int generation)
    {
        lock (_rounds)
        {
            if (generation != _generation) return false;
            if (State == state) return true;
            State = state;
        }
        try { StateChanged?.Invoke(state); }
        catch (Exception e) { _log.LogWarning(e, "A live state handler failed"); }
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        await _transport.DisposeAsync();
    }

    private sealed class TopicState
    {
        public List<Subscription> Subscriptions { get; } = [];

        /// <summary>Joined on the current connection.</summary>
        public bool Joined { get; set; }
    }

    private sealed class Subscription(LiveChannel channel, string topic, Func<LiveMessage, Task> handler, LiveSubscribeOptions options)
        : ILiveSubscription
    {
        private readonly object _sync = new();
        private TaskCompletionSource _whenJoined = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _joined;

        public string Topic { get; } = topic;
        public Func<LiveMessage, Task> Handler { get; } = handler;
        public LiveSubscribeOptions Options { get; } = options;
        public long? Last { get; set; }

        /// <summary>Joined on the server at least once (a later join is a reconnect).</summary>
        public bool EverJoined { get; set; }

        public bool Disposed { get; set; }

        public bool IsJoined
        {
            get { lock (_sync) return _joined; }
        }

        public Task WhenJoinedAsync(CancellationToken ct = default)
        {
            Task joined;
            lock (_sync) joined = _whenJoined.Task;
            return joined.WaitAsync(ct);
        }

        public void SetJoined(bool joined)
        {
            lock (_sync)
            {
                if (_joined == joined || (joined && Disposed)) return;
                _joined = joined;
                if (joined) _whenJoined.TrySetResult();
                else if (_whenJoined.Task.IsCompleted) _whenJoined = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        /// <summary>Refused or revoked: never joined again.</summary>
        public void Fail(string error)
        {
            lock (_sync)
            {
                _joined = false;
                if (_whenJoined.Task.IsCompleted) _whenJoined = new(TaskCreationOptions.RunContinuationsAsynchronously);
                _whenJoined.TrySetException(new LiveSubscriptionException(Topic, error));
                _ = _whenJoined.Task.Exception; // observed: nobody may be waiting
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Disposed) return;
            Disposed = true;
            lock (_sync)
            {
                _joined = false;
                _whenJoined.TrySetCanceled();
            }
            await channel.LeaveAsync(this);
        }
    }
}
