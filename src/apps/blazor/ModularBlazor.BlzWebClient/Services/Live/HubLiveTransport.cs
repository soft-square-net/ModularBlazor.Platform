using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using soft.square.net.ModularBlazor.Abstractions.Live;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services.Live;

/// <summary>
/// The live hub through the gateway (<c>{WebApi:BaseUrl}hubs/live</c>): WebSockets only, negotiation skipped (one request
/// to one replica, no sticky sessions), the access token in the query string because browsers cannot set headers on a
/// WebSocket. The tenant is the token's. Reconnecting is <see cref="LiveChannel"/>'s job, not SignalR's.
/// <para>Each start opens a new <see cref="HubConnection"/> (and drops the previous one, whatever its state), and only the
/// current connection's events are passed on. So a stopped connection's close, which SignalR raises after
/// <c>StopAsync</c> returns, never reaches the channel as if the new connection dropped; and a start never finds a hub
/// still connecting from an abandoned attempt (SignalR cannot start a hub that is not disconnected).</para>
/// </summary>
public sealed class HubLiveTransport : ILiveTransport
{
    private readonly Uri _url;
    private readonly Func<Task<string?>> _accessToken;
    private readonly object _lock = new();
    private HubConnection? _hub;

    /// <param name="accessToken">The user's current access token (null: none, the hub refuses the connection).</param>
    public HubLiveTransport(Uri gateway, Func<Task<string?>> accessToken)
    {
        _url = new Uri(gateway, "hubs/live");
        _accessToken = accessToken;
    }

    public Func<Exception?, Task>? Closed { get; set; }
    public Func<LiveMessage, Task>? Received { get; set; }
    public Func<string, Task>? Revoked { get; set; }

    public bool IsConnected => Current?.State == HubConnectionState.Connected;

    private HubConnection? Current
    {
        get { lock (_lock) return _hub; }
    }

    public async Task StartAsync(CancellationToken ct)
    {
        var hub = Build();
        HubConnection? previous;
        lock (_lock)
        {
            previous = _hub;
            _hub = hub;
        }
        if (previous is not null) _ = DropAsync(previous); // in the background: a start it is still in must not hold this one up
        await hub.StartAsync(ct);
    }

    public async Task StopAsync(CancellationToken ct)
    {
        HubConnection? hub;
        lock (_lock)
        {
            hub = _hub;
            _hub = null; // its close (raised later) is no longer passed on
        }
        if (hub is not null) await DropAsync(hub);
    }

    public Task<LiveJoinResult> SubscribeAsync(string topic, CancellationToken ct) =>
        (Current ?? throw new InvalidOperationException("The live connection is not started."))
            .InvokeAsync<LiveJoinResult>("Subscribe", topic, ct);

    public Task UnsubscribeAsync(string topic, CancellationToken ct) =>
        (Current ?? throw new InvalidOperationException("The live connection is not started."))
            .InvokeAsync("Unsubscribe", topic, ct);

    public ValueTask DisposeAsync() => new(StopAsync(CancellationToken.None));

    private HubConnection Build()
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(_url, options =>
            {
                options.SkipNegotiation = true;
                options.Transports = HttpTransportType.WebSockets;
                options.AccessTokenProvider = _accessToken;
            })
            .Build();
        hub.Closed += error => IsCurrent(hub) ? Closed?.Invoke(error) ?? Task.CompletedTask : Task.CompletedTask;
        hub.On<LiveMessage>("Message", message => IsCurrent(hub) ? Received?.Invoke(message) ?? Task.CompletedTask : Task.CompletedTask);
        hub.On<string>("Revoked", topic => IsCurrent(hub) ? Revoked?.Invoke(topic) ?? Task.CompletedTask : Task.CompletedTask);
        return hub;
    }

    private bool IsCurrent(HubConnection hub)
    {
        lock (_lock) return ReferenceEquals(_hub, hub);
    }

    private static async Task DropAsync(HubConnection hub)
    {
        try { await hub.DisposeAsync(); } // stops it, whatever its state
        catch (Exception) { /* a connection being left: nothing to do */ }
    }
}
