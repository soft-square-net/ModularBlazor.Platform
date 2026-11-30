using Carter;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using soft.square.net.WebApi.Contracts.Security;

namespace soft.square.net.WebApi.Modules.Core.MyWork;

/// <summary>
/// /api/my-work: the caller's own list in the request's tenant. No permission is needed, and there is no way to ask for
/// someone else's: the user comes from the token, their shifts from their grants and their units from the host.
/// </summary>
public sealed class MyWorkEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app) =>
        app.MapGet("", async (bool? includeClosed, int? skip, int? take, IAccessScopes access, MyWorkQuery query, CancellationToken ct) =>
                access.UserId is { } userId
                    ? Results.Ok(await query.ListAsync(userId, includeClosed ?? false, skip ?? 0, take ?? MyWorkQuery.DefaultTake, ct,
                        access.ActorId))
                    : Results.Unauthorized())
            .RequireAuthorization()
            .Produces<MyWorkList>()
            .Produces(StatusCodes.Status401Unauthorized)
            .WithName("MyWork_List")
            .WithSummary("The caller's work items, newest change first: assigned to them, to a shift they are checked in to or to a unit they are a member of. " +
                         "Without closed ones unless includeClosed=true. take is at most 500 (100 by default).");
}
