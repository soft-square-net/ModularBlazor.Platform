using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.ModularBlazor.Abstractions.Auth;
using soft.square.net.ModularBlazor.BlzWebClient.Auth.Acting;

namespace soft.square.net.ModularBlazor.BlzWebClient.Auth;

public static class AuthServiceExtensions
{
    /// <summary>Named HttpClient for the YARP gateway, with the user's access token attached.</summary>
    public const string WebApiClient = soft.square.net.ModularBlazor.Abstractions.HttpClientNames.WebApi;

    /// <summary>
    /// OpenID Connect against the OpenIddict identity service (section "Oidc" of wwwroot/appsettings.json):
    /// Authorization Code + PKCE, the "api" scope for the WebApi audience, roles from the "role" claim.
    /// </summary>
    public static IServiceCollection AddOpenIddictAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOidcAuthentication(options =>
        {
            configuration.Bind("Oidc", options.ProviderOptions);
            options.ProviderOptions.ResponseType = "code";
            options.UserOptions.NameClaim = UserInfo.NameClaimType;
            options.UserOptions.RoleClaim = UserInfo.RoleClaimType;
        }).AddAccountClaimsPrincipalFactory<OidcClaimsPrincipalFactory>();
        AddIdentitySwitch(services, configuration);

        // Scoped like the AuthenticationStateProvider the OIDC services register (one scope per app in WebAssembly).
        services.AddScoped<OidcAuthenticationService>();
        services.AddScoped<IAuthenticationService>(sp => sp.GetRequiredService<OidcAuthenticationService>());
        services.AddScoped<ICurrentUserService, CurrentUserService>();

        services.AddAuthorizationCore();
        services.AddCascadingAuthenticationState();

        // The identity service's own admin API (memberships), called with the same access token. The token is only
        // attached to requests for the authority.
        var authority = configuration["Oidc:Authority"];
        if (!string.IsNullOrWhiteSpace(authority))
        {
            var identity = new Uri(authority.EndsWith('/') ? authority : authority + "/");
            services.AddHttpClient(IdentityClient, client => client.BaseAddress = identity)
                .AddHttpMessageHandler(sp => TokenHandler(sp, identity));
            // The impersonation token exchange: no token handler, the person's own token goes in the form.
            services.AddHttpClient(ActingOptions.ExchangeClient, client => client.BaseAddress = identity);
        }
        return services;
    }

    /// <summary>
    /// Acting as another member (<see cref="IIdentitySwitch"/>). The OIDC library registers one service as the
    /// authentication state provider, the token provider and the remote authentication service. That service is kept,
    /// registered as itself, for sign-in and for the person's own token; the app's <see cref="AuthenticationStateProvider"/>
    /// and <see cref="IAccessTokenProvider"/> become the acting ones, which hand out the impersonated user while acting.
    /// </summary>
    internal static void AddIdentitySwitch(IServiceCollection services, IConfiguration configuration)
    {
        var registered = services.LastOrDefault(d => d.ServiceType == typeof(AuthenticationStateProvider) && d.ImplementationType is not null)
            ?? throw new InvalidOperationException("AddOidcAuthentication did not register its authentication state provider as a type.");
        var own = registered.ImplementationType!;
        if (!typeof(IAccessTokenProvider).IsAssignableFrom(own))
            throw new InvalidOperationException($"{own} is not the OIDC token provider this app expects.");

        foreach (var descriptor in services.Where(d => d.ServiceType == typeof(AuthenticationStateProvider) || d.ServiceType == typeof(IAccessTokenProvider)
                     || (d.ServiceType.IsGenericType && d.ServiceType.GetGenericTypeDefinition() == typeof(IRemoteAuthenticationService<>))).ToList())
        {
            services.Remove(descriptor);
            // The remote authentication service (sign-in pages) stays the OIDC library's own.
            if (descriptor.ServiceType.IsGenericType)
                services.Add(new ServiceDescriptor(descriptor.ServiceType, sp => sp.GetRequiredService(own), descriptor.Lifetime));
        }
        services.AddScoped(own);

        services.AddSingleton(new ActingOptions
        {
            ClientId = configuration["Oidc:ClientId"] is { Length: > 0 } clientId ? clientId : "blazor-client",
            OwnProviderType = own,
        });
        services.AddSingleton<IActingBackend, HttpActingBackend>();
        services.AddSingleton<IActingStorage, SessionStorageActingStorage>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IdentitySwitch>();
        services.AddSingleton<IIdentitySwitch>(sp => sp.GetRequiredService<IdentitySwitch>());

        services.AddScoped(sp => new ActingAuthenticationStateProvider((AuthenticationStateProvider)sp.GetRequiredService(own),
            (IAccessTokenProvider)sp.GetRequiredService(own), sp.GetRequiredService<IdentitySwitch>()));
        services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<ActingAuthenticationStateProvider>());
        services.AddScoped<IAccessTokenProvider>(sp => new ActingAccessTokenProvider((IAccessTokenProvider)sp.GetRequiredService(own),
            sp.GetRequiredService<IdentitySwitch>()));
    }

    /// <summary>Named HttpClient for the identity service (Oidc:Authority), with the user's access token attached.</summary>
    public const string IdentityClient = soft.square.net.ModularBlazor.Abstractions.HttpClientNames.Identity;

    /// <summary>
    /// The gateway's HttpClient ("WebApi"): base address WebApi:BaseUrl, bearer token from the identity service on
    /// every request to that origin. Modules can use it too: IHttpClientFactory.CreateClient("WebApi").
    /// </summary>
    public static IServiceCollection AddWebApiClient(this IServiceCollection services, string gatewayBaseUrl)
    {
        var baseAddress = new Uri(gatewayBaseUrl.EndsWith('/') ? gatewayBaseUrl : gatewayBaseUrl + "/");
        services.AddHttpClient(WebApiClient, client => client.BaseAddress = baseAddress)
            .AddHttpMessageHandler(sp => TokenHandler(sp, baseAddress));
        // Same gateway, no token: the anonymous client manifest and public module files (before sign-in, the
        // token handler would throw for want of a token).
        services.AddHttpClient(WebApiPublicClient, client => client.BaseAddress = baseAddress);
        // Same gateway for the identity switch's own calls (tickets, ending a session): it adds the person's own token.
        services.AddHttpClient(ActingOptions.SelfClient, client => client.BaseAddress = baseAddress);
        return services;
    }

    /// <summary>
    /// The token handler of the authorized clients: it asks the app's token provider on every request, so a switch of
    /// identity (acting as another member, or returning) applies to the very next call.
    /// </summary>
    private static AccessTokenHandler TokenHandler(IServiceProvider sp, Uri authorized) =>
        new(sp.GetRequiredService<IAccessTokenProvider>(), sp.GetRequiredService<NavigationManager>(), [authorized]);

    /// <summary>Named HttpClient for the gateway without a token (anonymous endpoints).</summary>
    public const string WebApiPublicClient = "WebApi.Public";
}
