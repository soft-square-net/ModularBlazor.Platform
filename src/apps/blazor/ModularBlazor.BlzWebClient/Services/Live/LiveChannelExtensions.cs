using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.ModularBlazor.Abstractions.Live;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services.Live;

public static class LiveChannelExtensions
{
    /// <summary><see cref="ILiveChannel"/> for modules, on the gateway's live hub.</summary>
    public static IServiceCollection AddLiveChannel(this IServiceCollection services, string gatewayBaseUrl)
    {
        var gateway = new Uri(gatewayBaseUrl.EndsWith('/') ? gatewayBaseUrl : gatewayBaseUrl + "/");
        // Scoped like the token provider it uses (WebAssembly has one scope for the whole app).
        services.AddScoped(sp => new LiveChannel(
            new HubLiveTransport(gateway, AccessToken(sp.GetRequiredService<IAccessTokenProvider>())),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<LiveChannel>>()));
        services.AddScoped<ILiveChannel>(sp => sp.GetRequiredService<LiveChannel>());
        return services;
    }

    private static Func<Task<string?>> AccessToken(IAccessTokenProvider tokens) => async () =>
        (await tokens.RequestAccessToken()).TryGetToken(out var token) ? token.Value : null;

    /// <summary>
    /// Connects while the user is signed in: now if they are, and on every sign-in and sign-out after that. A switch of
    /// identity (acting as another member, returning) reconnects.
    /// </summary>
    public static async Task StartLiveChannelAsync(this IServiceProvider services)
    {
        var channel = services.GetRequiredService<LiveChannel>();
        var authentication = services.GetRequiredService<AuthenticationStateProvider>();

        // Who the connection is for. When it changes while connected (acting as another member, or returning), the
        // connection is closed and opened again with the new token; subscriptions are kept and joined again.
        string? connectedAs = null;
        var gate = new SemaphoreSlim(1, 1);

        async Task FollowAsync(Task<AuthenticationState> state)
        {
            await gate.WaitAsync();
            try
            {
                var user = (await state).User;
                if (user.Identity?.IsAuthenticated == true)
                {
                    var caller = $"{user.FindFirst("sub")?.Value}|{user.FindFirst("tenant")?.Value}|{user.FindFirst("imp_sid")?.Value}";
                    if (connectedAs is not null && connectedAs != caller) await channel.StopAsync();
                    connectedAs = caller;
                    await channel.StartAsync();
                }
                else
                {
                    connectedAs = null;
                    await channel.StopAsync();
                }
            }
            catch (Exception) { /* the channel logs its own failures; signing in must never fail on it */ }
            finally { gate.Release(); }
        }

        authentication.AuthenticationStateChanged += state => _ = FollowAsync(state);
        await FollowAsync(authentication.GetAuthenticationStateAsync());
    }
}
