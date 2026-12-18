using Microsoft.AspNetCore.Mvc;
using soft.square.net.WebApi.Identity.Server.Data;

namespace soft.square.net.WebApi.Identity.Server.Pages.Account;

/// <summary>Where an account page may send the person back to.</summary>
public static class ReturnLinks
{
    /// <summary><paramref name="url"/> when it points into this service or one of the app's own origins; otherwise null.</summary>
    public static string? Safe(IUrlHelper helper, IdentityServerOptions options, string? url) =>
        helper.IsLocalUrl(url) || IsAppUrl(options, url) ? url : null;

    private static bool IsAppUrl(IdentityServerOptions options, string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var target)
        && options.BlazorClient.RedirectUris.Any(r => Uri.TryCreate(r, UriKind.Absolute, out var app)
            && string.Equals(app.GetLeftPart(UriPartial.Authority), target.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase));
}
