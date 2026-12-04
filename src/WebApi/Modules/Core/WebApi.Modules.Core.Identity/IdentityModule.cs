using System.Security.Claims;
using Carter;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.Core.Identity;

/// <summary>
/// Core module "identity" (ships with every WebApi release): who is calling (<c>/me</c>), the permission catalog, grant
/// admin and tenant members' display names. It keeps no users: accounts live in the identity service.
/// </summary>
public sealed class IdentityModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("identity", "Identity", "1.3.0", "identity")
    {
        Description = "Core module: the current principal with its permissions, the permission catalog, grant admin, tenant members' display names and the member search of user pickers.",
        Permissions =
        [
            new PermissionDefinition(UserPermissions.EmailRead, "See members' email addresses in user pickers, and find members by address.")
            {
                BlockedWhileActing = true
            }
        ]
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings)
    {
    }
}

public sealed record CurrentPrincipal(bool IsAuthenticated, string? UserId, string? Name, string? Tenant, string? AuthenticationType,
    IReadOnlyCollection<string> Permissions, IReadOnlyList<ClaimItem> Claims);

public sealed record ClaimItem(string Type, string Value);

public sealed class IdentityEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        // Platform-level endpoints: they work with or without a tenant.
        var platform = app.MapGroup("").TenantOptional();

        platform.MapGet("/me", async (HttpContext context, IAccessScopes access, ITenantContext tenant, CancellationToken ct) =>
            {
                var user = context.User;
                return new CurrentPrincipal(
                    user.Identity?.IsAuthenticated ?? false,
                    access.UserId,
                    user.Identity?.Name,
                    tenant.TenantId,
                    user.Identity?.AuthenticationType,
                    await access.PermissionsAsync(ct),
                    user.Claims.Select(c => new ClaimItem(c.Type, c.Value)).ToArray());
            })
            .AllowAnonymous()
            .WithSummary("The caller: token claims, the request's tenant and the permissions held there right now (grants and platform roles).");

        platform.MapGet("/permissions", (IPermissionCatalog catalog, CancellationToken ct) => catalog.ListAsync(ct))
            .RequirePermission(PlatformPermissions.GrantsManage)
            .WithSummary("The permission catalog: the platform's permissions and those declared by every installed module.");

        // Display names of the request's tenant members (tenant required), for pages that hold user ids.
        app.MapPost("/users/names", async (UserNamesRequest request, IUserNames names, CancellationToken ct) =>
            {
                try { return Results.Ok(await names.ResolveAsync(request.Ids ?? [], ct)); }
                catch (ArgumentException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status400BadRequest); }
                catch (UnauthorizedAccessException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status403Forbidden); }
                catch (UserNamesUnavailableException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status503ServiceUnavailable); }
            })
            .Produces<IReadOnlyList<UserDisplayName>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary($"Display names of members of this tenant, by user id (at most {IUserNames.MaxIds}), for its active members. " +
                         "Ids that are unknown, not members, or without a display name are absent.");

        // Members of the request's tenant for user pickers (tenant required): by name, a page at a time, or by ids.
        app.MapPost("/users/search", async (UserSearchRequest request, IUserSearch search, CancellationToken ct) =>
            {
                try { return Results.Ok(await search.SearchAsync(request, ct)); }
                catch (ArgumentException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status400BadRequest); }
                catch (UnauthorizedAccessException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status403Forbidden); }
                catch (UserNamesUnavailableException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status503ServiceUnavailable); }
            })
            .Produces<UserSearchPage>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary($"Members of this tenant for user pickers: by name (q, skip, take up to {UserSearchRequest.MaxTake}), or the members with these ids " +
                         $"(up to {UserSearchRequest.MaxIds}). Joined members only, suspended ones marked; email addresses only for callers who hold " +
                         $"'{UserPermissions.EmailRead}'.");

        // Grants of the request's tenant (tenant required). Shift grants are written by the shifts module, not here.
        var grants = app.MapGroup("/grants").RequirePermission(PlatformPermissions.GrantsManage);

        grants.MapGet("/", (string? userId, string? source, IGrantStore store, CancellationToken ct) => store.ListAsync(userId, source, ct))
            .WithSummary("Grants in this tenant, optionally of one user (?userId=) or one source (?source=standing, shift:...).");

        grants.MapPost("/", async (NewGrant grant, IGrantStore store, IPermissionCatalog catalog, CancellationToken ct) =>
            {
                if (UnknownPermission(grant.Permission, await catalog.ListAsync(ct)) is { } problem)
                    return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
                try
                {
                    var created = await store.AddAsync(grant, GrantSources.Standing, ct);
                    return Results.Created($"grants/{created.Id}", created);
                }
                catch (ArgumentException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status400BadRequest); }
            })
            .WithSummary("Grants a permission in a scope (\"tenant\", \"press:{id}\", \"category:{id}\"), optionally between validFrom and validTo.");

        grants.MapDelete("/{id:guid}", async (Guid id, IGrantStore store, CancellationToken ct) =>
                await store.RevokeAsync(id, ct) ? Results.NoContent() : Results.NotFound())
            .WithSummary("Revokes a grant; the user's rights change on every replica at once.");
    }

    /// <summary>
    /// Why a grant of this permission would grant nothing, or null. Checks compare names exactly, so only a permission
    /// the platform or an installed module declares is accepted: not a typo, and not a pattern such as <c>news.*</c>.
    /// Empty names are left to the grant store's own checks.
    /// </summary>
    public static string? UnknownPermission(string? permission, IReadOnlyList<ModulePermissionSet> catalog) =>
        string.IsNullOrWhiteSpace(permission) ? null
        : permission.Contains('*') ? $"'{permission}' is a pattern; grant each permission by name (see /api/identity/permissions)."
        : catalog.Any(m => m.Permissions.Any(p => p.Name == permission)) ? null
        : $"'{permission}' is not a permission of the platform or of any installed module (see /api/identity/permissions).";
}
