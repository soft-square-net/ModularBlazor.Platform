using System.Net.Http.Headers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;

namespace soft.square.net.ModularBlazor.BlzWebClient.Auth;

/// <summary>
/// Puts the bearer token on requests to the given origins, asking the app's <see cref="IAccessTokenProvider"/> on
/// every request. It is used instead of the framework's <see cref="AuthorizationMessageHandler"/>. That handler keeps
/// the last token until five minutes before it expires, and HttpClientFactory keeps a handler for two minutes. So after
/// the identity switch starts acting, calls would still go out as the person themself, unaudited and with their own
/// rights. The OIDC library caches tokens itself, so asking every time is cheap. Without a token the request fails with
/// <see cref="AccessTokenNotAvailableException"/>, like the framework's handler.
/// </summary>
public sealed class AccessTokenHandler(IAccessTokenProvider tokens, NavigationManager navigation, IReadOnlyList<Uri> authorizedUrls)
    : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is { } uri && authorizedUrls.Any(baseUri => baseUri.IsBaseOf(uri)))
        {
            var result = await tokens.RequestAccessToken();
            if (!result.TryGetToken(out var token))
                throw new AccessTokenNotAvailableException(navigation, result, null);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
        }
        return await base.SendAsync(request, cancellationToken);
    }
}
