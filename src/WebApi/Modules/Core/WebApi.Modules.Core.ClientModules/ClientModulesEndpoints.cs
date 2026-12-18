using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using Carter;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.Core.ClientModules;

/// <summary>
/// /api/client-modules: the client manifest and files (anonymous or signed in, filtered per caller), and the admin API
/// (<see cref="PlatformPermissions.ModulesManage"/>: a client module is code every user's browser runs).
/// Endpoint names are the OpenAPI operation ids: "ClientModules_Upload" becomes ClientModulesClient.UploadAsync in
/// WebApi.Modules.Core.ClientModules.Client.
/// </summary>
public sealed class ClientModulesEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var root = app.MapGroup("")
            .TenantOptional()
            .AddEndpointFilter(async (context, next) =>
            {
                try { return await next(context); }
                catch (ClientModuleException e) { return Results.Problem(e.Message, statusCode: e.StatusCode); }
            });

        MapClient(root);
        MapAdmin(root.MapGroup("").RequirePermission(PlatformPermissions.ModulesManage));
    }

    // ---------------------------------------------------------------- the client app

    /// <summary>
    /// The caller's permissions in the request's tenant (grants and platform roles); none when anonymous, or when the
    /// tenant's grants cannot be read (no database yet): the manifest is then served without permission-gated entries.
    /// </summary>
    private static async Task<IReadOnlySet<string>> PermissionsAsync(HttpContext http, IAccessScopes access, CancellationToken ct)
    {
        if (http.User.Identity?.IsAuthenticated != true) return new HashSet<string>();
        try
        {
            return (await access.PermissionsAsync(ct)).ToHashSet(StringComparer.Ordinal);
        }
        catch (InvalidOperationException)
        {
            return new HashSet<string>();
        }
    }

    /// <summary>
    /// Of the server modules whose menus the caller would lose for holding none of their permissions, those whose own data
    /// gives them rights (<see cref="IModuleAccessCheck"/>). A check that does not answer counts as rights: hiding a menu
    /// only tidies it, and a user with rights must not lose it because a service was slow or down.
    /// </summary>
    internal static async Task<IReadOnlySet<string>> OwnRightsAsync(ClaimsPrincipal user, IReadOnlySet<string> permissions,
        IReadOnlyList<ModulePermissionSet> serverModules, IModuleAccessChecks? checks, CancellationToken ct)
    {
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (checks is null || !ClientModuleCatalog.IsOrdinaryUser(user, permissions)) return allowed;
        var lacking = serverModules.Where(m => !m.Permissions.Any(p => permissions.Contains(p.Name))).Select(m => m.ModuleId).ToList();
        if (lacking.Count == 0) return allowed;
        allowed.UnionWith((await checks.AskAsync(lacking, ct)).Where(a => a.Result?.HasAccess ?? true).Select(a => a.Module));
        return allowed;
    }

    private static void MapClient(RouteGroupBuilder root)
    {
        root.MapGet("/manifest", async (HttpContext http, ClientModuleCatalog catalog, ServerModulePermissions serverModules,
                ITenantContext tenant, IAccessScopes access, [FromServices] IModuleAccessChecks? checks, CancellationToken ct) =>
            {
                // Menu entries and shell contributions that name permissions go only to users holding one of them, and a
                // module's whole menu only to those holding one of its permissions or whom its own data gives rights. The
                // filtered list is what the ETag hashes, so a grant that starts or ends changes it.
                var permissions = await PermissionsAsync(http, access, ct);
                var modules = await serverModules.ListAsync(ct);
                var manifest = catalog.Manifest(http.User, tenant.TenantId, permissions, modules,
                    await OwnRightsAsync(http.User, permissions, modules, checks, ct));
                var etag = $"\"{manifest.ETag}\"";
                http.Response.Headers.ETag = etag;
                http.Response.Headers.CacheControl = "private, no-cache"; // revalidate every time: a 304 is cheap
                http.Response.Headers.Vary = "Authorization, X-Tenant";
                var known = http.Request.Headers.IfNoneMatch.SelectMany(v => (v ?? "").Split(',')).Select(t => t.Trim());
                if (known.Any(t => t == etag || t == "W/" + etag || t == "*"))
                    return Results.StatusCode(StatusCodes.Status304NotModified);
                return Results.Ok(manifest);
            })
            .AllowAnonymous()
            .Produces<ClientModuleManifest>()
            .Produces(StatusCodes.Status304NotModified)
            .WithName("ClientModules_GetManifest")
            .WithSummary("The client modules the caller may use (anonymous: the public ones, such as layouts), startup modules first, " +
                         "with their dependencies. Sends an ETag; If-None-Match answers 304 when nothing changed.");

        root.MapGet("/files/{id}/{version}/{file}", (string id, string version, string file, HttpContext http, ClientModuleCatalog catalog, ITenantContext tenant) =>
            {
                if (catalog.ResolveFile(http.User, tenant.TenantId, id, version, file) is not { } found)
                    return Results.NotFound();
                // The URL carries the file's SHA-256, so a copy is valid for good.
                http.Response.Headers.CacheControl = $"{(found.Public ? "public" : "private")}, max-age=31536000, immutable";
                return Results.File(found.Path, "application/octet-stream", entityTag: new EntityTagHeaderValue($"\"{found.File.Sha256}\""));
            })
            .AllowAnonymous()
            // Not in the document: clients download the URLs the manifest lists (they carry the hash), not a generated call.
            .ExcludeFromDescription()
            .WithName("ClientModules_GetFile");

        // A module's static files (css, js and its chunks, fonts...) from the URL the manifest gives (assetBase + path).
        // Without the user's token: browsers import() scripts and load stylesheets with plain requests. The token in
        // the path changes with the files, so a copy is valid for good.
        root.MapGet("/files/{id}/{version}/{token}/{**path}", (string id, string version, string token, string path, HttpContext http, ClientModuleCatalog catalog) =>
            {
                if (catalog.ResolveAsset(id, version, token, path) is not { } found)
                    return Results.NotFound();
                http.Response.Headers.CacheControl = $"{(found.Public ? "public" : "private")}, max-age=31536000, immutable";
                http.Response.Headers.XContentTypeOptions = "nosniff";
                return Results.File(found.Path, ClientModuleAssets.ContentType(found.Asset.Path),
                    entityTag: new EntityTagHeaderValue($"\"{found.Asset.Sha256}\""));
            })
            .AllowAnonymous()
            .ExcludeFromDescription()
            .WithName("ClientModules_GetAsset");

        // A public module's files at the address Razor class libraries use, for pages rendered outside the Blazor client
        // (the Content Designer's public pages link MudTail's stylesheets so). The host rewrites /_content/{packageId}/**
        // to this route. Always the active version: the names carry no hash, so browsers revalidate (304 while the
        // file is the same) and an upgrade or rollback shows at once, on every replica (they share the catalog).
        root.MapMethods("/content/{packageId}/{**path}", [HttpMethods.Get, HttpMethods.Head], (string packageId, string? path, HttpContext http, ClientModuleCatalog catalog) =>
            {
                if (path is null || catalog.ResolveContent(packageId, path) is not { } found)
                    return Results.NotFound();
                http.Response.Headers.CacheControl = "public, no-cache";
                http.Response.Headers.XContentTypeOptions = "nosniff";
                return Results.File(found.Path, ClientModuleAssets.ContentType(found.Asset.Path),
                    entityTag: new EntityTagHeaderValue($"\"{found.Asset.Sha256}\""));
            })
            .AllowAnonymous()
            .ExcludeFromDescription()
            .WithName("ClientModules_GetContent");

        // Development only, with ClientModules:Local (404 otherwise): Server-Sent Events for the client app's dev reload.
        // "hello" on connect (the client checks the manifest: it may have missed a change), then "changed" with the ids of
        // the local client modules installed again after a rebuild. The stream ends after a few minutes; the client
        // reconnects, so a long-lived request never pins this module's code.
        root.MapGet("/dev/events", (ClientModuleCatalog catalog, LocalClientModuleChanges changes, CancellationToken ct) =>
                catalog.LocalReloadEnabled ? Results.ServerSentEvents(DevEvents(changes, ct)) : Results.NotFound())
            .AllowAnonymous()
            .ExcludeFromDescription()
            .WithName("ClientModules_DevEvents");
    }

    private static async IAsyncEnumerable<SseItem<string>> DevEvents(LocalClientModuleChanges changes,
        [EnumeratorCancellation] CancellationToken ct)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lifetime.CancelAfter(TimeSpan.FromMinutes(5));
        yield return new SseItem<string>("", "hello");
        while (true)
        {
            string[] ids;
            try { ids = await changes.NextAsync(lifetime.Token); }
            catch (OperationCanceledException) { yield break; }
            yield return new SseItem<string>(string.Join(',', ids), "changed");
        }
    }

    // ---------------------------------------------------------------- admin

    private static void MapAdmin(RouteGroupBuilder admin)
    {
        admin.MapGet("/modules", (ClientModuleCatalog catalog) => catalog.List())
            .WithName("ClientModules_List")
            .WithSummary("Every client module with its settings and versions.");

        admin.MapGet("/modules/{id}", (string id, ClientModuleCatalog catalog) => catalog.Get(id))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ClientModules_Get");

        admin.MapPost("/uploads", async (IFormFile package, HttpContext http, ClientModuleCatalog catalog, CancellationToken ct) =>
            {
                await using var content = package.OpenReadStream();
                var upload = await catalog.UploadAsync(package.FileName, content, UserOf(http), ct);
                return Results.Created($"uploads/{upload.Token}", upload);
            })
            .DisableAntiforgery()
            .Produces<ClientModuleUpload>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .WithName("ClientModules_Upload")
            .WithSummary("Step 1: upload a .dll, .nupkg or .zip. It is checked (read as metadata, never run) and kept for an hour as a " +
                         "draft: id, version, detected settings, pages, layouts, warnings, and how it compares with what is installed.");

        admin.MapGet("/uploads/{token}", (string token, ClientModuleCatalog catalog) => catalog.GetUpload(token))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ClientModules_GetUpload");

        admin.MapPost("/uploads/{token}/install", (string token, InstallClientModule request, HttpContext http, ClientModuleCatalog catalog, CancellationToken ct) =>
                catalog.InstallAsync(token, request, UserOf(http), ct))
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("ClientModules_Install")
            .WithSummary("Step 2: install the upload. A new module gets the settings sent (or the detected ones); an installed one keeps " +
                         "its settings unless others are sent. 409 when the version exists with other files (replace = true overwrites).");

        admin.MapDelete("/uploads/{token}", (string token, ClientModuleCatalog catalog) =>
            {
                catalog.DiscardUpload(token);
                return Results.NoContent();
            })
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ClientModules_DiscardUpload");

        admin.MapPut("/modules/{id}/settings", (string id, ClientModuleSettings settings, HttpContext http, ClientModuleCatalog catalog, CancellationToken ct) =>
                catalog.UpdateSettingsAsync(id, settings, UserOf(http), ct))
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ClientModules_UpdateSettings")
            .WithSummary("Replaces the module's settings: who gets it, when it loads, routes, layout, dependencies, menu entries.");

        admin.MapPost("/modules/{id}/enable", (string id, HttpContext http, ClientModuleCatalog catalog, CancellationToken ct) =>
                catalog.SetEnabledAsync(id, true, UserOf(http), ct))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ClientModules_Enable");

        admin.MapPost("/modules/{id}/disable", (string id, HttpContext http, ClientModuleCatalog catalog, CancellationToken ct) =>
                catalog.SetEnabledAsync(id, false, UserOf(http), ct))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ClientModules_Disable")
            .WithSummary("Leaves the module out of every manifest (clients drop it on their next manifest check). Files are kept.");

        admin.MapPost("/modules/{id}/versions/{version}/activate", (string id, string version, HttpContext http, ClientModuleCatalog catalog, CancellationToken ct) =>
                catalog.ActivateVersionAsync(id, version, UserOf(http), ct))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ClientModules_ActivateVersion")
            .WithSummary("Makes this installed version the one the manifest hands out (upgrade or rollback).");

        admin.MapDelete("/modules/{id}/versions/{version}", (string id, string version, HttpContext http, ClientModuleCatalog catalog, CancellationToken ct) =>
                catalog.DeleteVersionAsync(id, version, UserOf(http), ct))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("ClientModules_DeleteVersion")
            .WithSummary("Deletes a version that is not the active one.");

        admin.MapDelete("/modules/{id}", async (string id, ClientModuleCatalog catalog, CancellationToken ct) =>
            {
                await catalog.DeleteAsync(id, ct);
                return Results.NoContent();
            })
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("ClientModules_Delete")
            .WithSummary("Deletes the module and its files. 409 for core modules (disable them) and when other modules depend on it.");
    }

    private static string? UserOf(HttpContext http) =>
        http.User.FindFirst(PlatformClaims.Subject)?.Value ?? http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? http.User.Identity?.Name;
}
