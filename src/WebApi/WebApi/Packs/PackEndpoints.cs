using Carter;
using soft.square.net.WebApi.Contracts.Packs;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Packs;

/// <summary>The body of a preview or an install.</summary>
public sealed record PackInstallBody(ConfigurationPack? Pack, IReadOnlyList<string>? Replace = null, string? Stamp = null);

/// <summary>
/// Configuration packs of the caller's tenant, built into the host: what can be exported, a new pack, what installing one
/// would do, and installing it. For the tenant's admins (<see cref="PlatformPermissions.GrantsManage"/>); each module
/// also checks the caller's own rights on what it reads and writes.
/// </summary>
public sealed class PackEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var packs = app.MapGroup("/api/admin/packs")
            .WithTags("Configuration packs")
            .RequirePermission(PlatformPermissions.GrantsManage)
            .ExcludeFromDescription()
            .AddEndpointFilter(async (context, next) =>
            {
                if (context.HttpContext.RequestServices.GetRequiredService<ITenantContext>().Tenant is null)
                    return Results.Problem("Configuration packs belong to a tenant: name one.", statusCode: StatusCodes.Status400BadRequest);
                try { return await next(context); }
                catch (ArgumentException e) { return Results.Problem(e.Message.Split(" (Parameter")[0], statusCode: StatusCodes.Status400BadRequest); }
            });

        packs.MapGet("/catalog", (PackOrchestrator orchestrator, CancellationToken ct) => orchestrator.CatalogAsync(ct));

        packs.MapPost("/export", (PackExportSpec spec, PackOrchestrator orchestrator, CancellationToken ct) => orchestrator.ExportAsync(spec, ct));

        packs.MapPost("/preview", async (PackInstallBody body, PackOrchestrator orchestrator, CancellationToken ct) =>
                body.Pack is null
                    ? Results.Problem("Send the pack.", statusCode: StatusCodes.Status400BadRequest)
                    : Results.Ok(await orchestrator.PlanAsync(body.Pack, body.Replace ?? [], system: false, ct)))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(ConfigurationPack.MaxLength));

        packs.MapPost("/install", async (PackInstallBody body, PackOrchestrator orchestrator, CancellationToken ct) =>
            {
                if (body.Pack is null || string.IsNullOrEmpty(body.Stamp))
                    return Results.Problem("Send the pack and the preview's stamp.", statusCode: StatusCodes.Status400BadRequest);
                var report = await orchestrator.InstallAsync(body.Pack, body.Replace ?? [], body.Stamp, system: false, ct);
                return report.Stale
                    ? Results.Json(report, statusCode: StatusCodes.Status409Conflict)
                    : Results.Ok(report);
            })
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(ConfigurationPack.MaxLength));
    }
}
