using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Live;
using soft.square.net.ModularBlazor.BlzWebClient.Services.Live;

namespace soft.square.net.WebApi.Tests.Live;

/// <summary>
/// The Blazor client's channel and SignalR transport against a real hub (one replica, no broker), restarted for a new
/// identity the way <c>LiveChannelExtensions</c> does it (stop, then start at once, with the next user's token): acting as
/// another member and returning. Each time, the post's subscription must be joined on the new connection, and a message
/// published after it must arrive. Before the fix the stopped connection's late close started a second round over a hub
/// that was still connecting, and the channel said Connected with the topic not joined.
/// </summary>
public sealed class LiveRestartTests : IAsyncLifetime
{
    private LiveTestHost _host = null!;

    public async ValueTask InitializeAsync() => _host = await LiveTestHost.StartAsync();

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Restarting_for_another_identity_joins_the_topic_again_each_time()
    {
        await _host.GrantAsync("acme", "admin", "content.view", "post:35");
        await _host.GrantAsync("acme", "writer", "content.view", "post:35");
        var tokens = new[] { LiveTestHost.Token("admin", "acme"), LiveTestHost.Token("writer", "acme") };
        var current = 0;

        await using var channel = new LiveChannel(
            new HubLiveTransport(new Uri(_host.Url + "/"), () => Task.FromResult<string?>(tokens[Volatile.Read(ref current) % 2])),
            NullLogger<LiveChannel>.Instance,
            new LiveChannelOptions { RetryDelays = [TimeSpan.Zero, TimeSpan.FromMilliseconds(100)] });
        var received = new List<long>();
        var joins = 0;
        await channel.StartAsync();
        var subscription = (ILiveSubscription)await channel.SubscribeAsync("content:post:35",
            m => { lock (received) received.Add(m.Sequence!.Value); return Task.CompletedTask; },
            fromSequence: 0,
            new LiveSubscribeOptions { OnJoined = () => { Interlocked.Increment(ref joins); return Task.CompletedTask; } });
        await subscription.WhenJoinedAsync().WaitAsync(TimeSpan.FromSeconds(15));

        for (var round = 1; round <= 8; round++)
        {
            Interlocked.Increment(ref current); // Act as, or return
            await channel.StopAsync();
            await channel.StartAsync();

            await subscription.WhenJoinedAsync().WaitAsync(TimeSpan.FromSeconds(15));
            await WaitAsync(() => channel.State == LiveState.Connected && Volatile.Read(ref joins) == round + 1);
            await Task.Delay(300); // a late close of the stopped connection would land here

            channel.State.ShouldBe(LiveState.Connected);
            subscription.IsJoined.ShouldBeTrue();
            var sequence = round;
            await _host.PublishAsync("acme", n => n.PublishAsync("content:post:35", "post.changed", sequence: sequence));
            await WaitAsync(() => { lock (received) return received.Contains(sequence); });
        }
    }

    private static async Task WaitAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        var until = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        while (!condition())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException("The condition was not met in time.");
            await Task.Delay(50);
        }
    }
}
