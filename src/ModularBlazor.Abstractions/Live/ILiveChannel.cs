using System.Text.Json;

namespace soft.square.net.ModularBlazor.Abstractions.Live;

/// <summary>Where the live connection stands.</summary>
public enum LiveState
{
    /// <summary>Not connected: signed out, or not started yet. Subscriptions wait and join when it connects.</summary>
    Offline,

    /// <summary>Connecting, or the connection dropped and the channel is trying again. Messages may be missed meanwhile.</summary>
    Reconnecting,

    /// <summary>
    /// Connected; every subscription is joined. The channel says so only after each topic's join went through on this
    /// connection (a join that fails ends the round and the channel connects again).
    /// </summary>
    Connected
}

/// <summary>Why a subscription must catch up from its module's feed.</summary>
public enum LiveResyncReason
{
    /// <summary>The subscription was just joined with a known sequence: fetch what came after it meanwhile.</summary>
    Subscribed,

    /// <summary>The connection came back: anything may have been missed while it was down.</summary>
    Reconnected,

    /// <summary>A message skipped sequences: the ones in between were missed.</summary>
    Gap
}

/// <summary>
/// A live message. <see cref="Payload"/> is small JSON (an id, a version, a status); read the data itself through the
/// module's endpoints.
/// </summary>
/// <param name="Sequence">The topic's position in the module's feed, or null when the publisher gives none.</param>
public sealed record LiveMessage(string Topic, string Type, JsonElement? Payload, long? Sequence, DateTimeOffset At)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The payload as <typeparamref name="T"/> (web defaults: camelCase), or default when there is none.</summary>
    public T? Read<T>(JsonSerializerOptions? options = null) =>
        Payload is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } payload
            ? payload.Deserialize<T>(options ?? Web)
            : default;
}

/// <summary>
/// A subscription must catch up: fetch the module's feed after <paramref name="LastSequence"/> (<c>?after=</c>), or
/// reload when it is null.
/// </summary>
public sealed record LiveResync(string Topic, long? LastSequence, LiveResyncReason Reason);

/// <summary>
/// Options of one subscription. There are no scopes to send: the server authorizes a topic from its own data only (the
/// resource's scopes come from the declaring module), so a page cannot widen what it may receive.
/// </summary>
public sealed class LiveSubscribeOptions
{
    /// <summary>Called when this subscription must catch up (besides <see cref="ILiveChannel.Resync"/>).</summary>
    public Func<LiveResync, Task>? OnResync { get; init; }

    /// <summary>Called when the server refused or dropped the topic (the user lost the right), with the reason.</summary>
    public Func<string, Task>? OnRevoked { get; init; }

    /// <summary>
    /// Called each time the topic is joined on a connection: the first join, and every join again after a reconnect or a
    /// restart for a new identity (acting as another member, or returning). It comes before that join's resync, and it
    /// comes even when no resync does (a first join without <c>fromSequence</c>).
    /// </summary>
    public Func<Task>? OnJoined { get; init; }
}

/// <summary>
/// What <see cref="ILiveChannel.SubscribeAsync"/> returns (the platform's channel; cast the result to it). Dispose it to
/// leave the topic.
/// </summary>
public interface ILiveSubscription : IAsyncDisposable
{
    string Topic { get; }

    /// <summary>
    /// Joined on the server on the current connection: messages arrive. False while offline or reconnecting, and after the
    /// topic was refused or revoked.
    /// </summary>
    bool IsJoined { get; }

    /// <summary>Completes when the subscription is joined (at once if it is); faults when the topic is refused or revoked.</summary>
    Task WhenJoinedAsync(CancellationToken ct = default);
}

/// <summary>The server refused a subscription: <c>forbidden</c>, <c>unknown-topic</c>, <c>invalid-topic</c>, <c>too-many-topics</c>.</summary>
public sealed class LiveSubscriptionException(string topic, string error)
    : Exception($"The live topic '{topic}' was refused: {error}.")
{
    public string Topic { get; } = topic;
    public string Error { get; } = error;
}

/// <summary>
/// The platform's live channel (the WebApi's live hub, through the gateway), one per app. It connects while the user is
/// signed in, reconnects on its own and joins every subscription again; after a reconnect or a gap in the sequence it
/// raises <see cref="Resync"/> so the module catches up from its own feed.
/// <para>Topics (never naming the tenant: the token's tenant applies):</para>
/// <list type="bullet">
/// <item><c>user:{id}</c>: the signed-in user's own messages;</item>
/// <item><c>unit:{id}</c>: an organizational unit and everything below it (needs the Organization module, which
/// declares the permission and gives each unit's ancestors);</item>
/// <item><c>{moduleId}:{kind}:{key}</c>: a module's resource, e.g. <c>content:post:42</c> (the module declares the kind
/// and its permission in its manifest's <c>LiveTopics</c>).</item>
/// </list>
/// </summary>
/// <example>
/// <code>
/// _live = await Live.SubscribeAsync($"content:post:{Id}", OnMessageAsync, fromSequence: _post.Sequence,
///     new LiveSubscribeOptions { OnResync = r =&gt; CatchUpAsync(r.LastSequence) });
/// // ...and in DisposeAsync: await _live.DisposeAsync();
/// </code>
/// </example>
public interface ILiveChannel
{
    LiveState State { get; }

    /// <summary>Raised when <see cref="State"/> changes.</summary>
    event Action<LiveState>? StateChanged;

    /// <summary>Raised for every subscription that must catch up (see <see cref="LiveSubscribeOptions.OnResync"/>).</summary>
    event Func<LiveResync, Task>? Resync;

    /// <summary>
    /// Subscribes to a topic; dispose the result to leave it. Several subscriptions to a topic share one on the server.
    /// While the channel is offline the subscription waits and joins when it connects.
    /// </summary>
    /// <param name="handler">Called for each message, in order; duplicates (a sequence already seen) are dropped.</param>
    /// <param name="fromSequence">The sequence the page's data is at: the channel raises a resync from it once joined,
    /// and on a gap after it.</param>
    /// <exception cref="LiveSubscriptionException">The channel is connected and the server refused the topic.</exception>
    Task<IAsyncDisposable> SubscribeAsync(string topic, Func<LiveMessage, Task> handler, long? fromSequence = null,
        LiveSubscribeOptions? options = null, CancellationToken ct = default);
}
