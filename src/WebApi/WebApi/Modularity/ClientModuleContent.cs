using Microsoft.Extensions.Options;

namespace soft.square.net.WebApi.Modularity;

/// <summary>
/// <c>GET/HEAD /_content/{packageId}/{**path}</c>: the static web assets of public client modules at the address a
/// Razor class library's files have in an ASP.NET app, so pages rendered outside the Blazor client (the Content
/// Designer's public pages) can link a module's stylesheets by plain URL. The request is handed to the client-modules
/// core module (<c>/api/client-modules/content/{packageId}/{**path}</c>), which serves the active version from its
/// catalog; the host only rewrites the path, it never references the module (it lives in its own load context).
/// Without that module the path matches nothing.
/// </summary>
public static class ClientModuleContent
{
    public const string Prefix = "/_content/";

    /// <summary>The core module's route prefix (its manifest), under <see cref="ModuleRuntimeOptions.RoutePrefix"/>.</summary>
    private const string ModulePrefix = "client-modules";

    /// <summary>Before UseRouting, so the rewritten path is the one routed.</summary>
    public static IApplicationBuilder UseClientModuleContent(this IApplicationBuilder app)
    {
        var routeBase = "/" + app.ApplicationServices.GetRequiredService<IOptions<ModuleRuntimeOptions>>().Value.RoutePrefix.Trim('/');
        return app.Use((http, next) =>
        {
            if (Rewrite(http.Request.Method, http.Request.Path, routeBase) is { } path) http.Request.Path = path;
            return next(http);
        });
    }

    /// <summary>The module's path for a <c>/_content/...</c> request, or null to leave the request alone.</summary>
    public static PathString? Rewrite(string method, PathString path, string routeBase)
    {
        if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method)) return null;
        if (path.Value is not { } value || !value.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;
        return new PathString($"{routeBase.TrimEnd('/')}/{ModulePrefix}/content/{value[Prefix.Length..]}");
    }
}
