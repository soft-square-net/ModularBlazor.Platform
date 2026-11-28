using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Data;

namespace soft.square.net.WebApi.Modules.Core.MyWork;

/// <summary>
/// Core module "mywork" (ships with every WebApi release): each person's list of work, whichever module owns it.
/// <list type="bullet">
/// <item>It reads every module's work-item events (assigned, state changed, removed) into a table per tenant. It knows no
/// module's types: what a type's page is and which states are closed come from the owner's manifest
/// (<see cref="ModuleManifest.WorkItemTypes"/>), read when the list is read.</item>
/// <item><c>GET /api/my-work</c> lists the caller's items: assigned to them, or to a shift they are checked in to, which
/// it works out from their own grants (never from anything the client sends). Items assigned to a role or a unit are
/// not listed: the platform cannot tell who belongs to either.</item>
/// <item>Whoever's list changed gets the live message <see cref="MyWorkLive.MessageType"/> on their <c>user:</c> topic.</item>
/// </list>
/// Only events published while the module runs are in the list: it has no way to ask a module for older items.
/// </summary>
public sealed class MyWorkModule : IRuntimeModule
{
    public const string Id = "mywork";

    /// <summary>Shifts' attendance events: what is "mine" changes with them (only the user id is read).</summary>
    public const string CheckedIn = "shifts.checked-in.v1";
    public const string CheckedOut = "shifts.checked-out.v1";

    public ModuleManifest Manifest { get; } = new(Id, "My work", "1.0.0", "my-work")
    {
        Description = "Core module: each person's work items from every module (assigned to them or to a shift they work), kept current from events.",
        Subscriptions = [WorkItemEvents.AnyAssigned, WorkItemEvents.AnyStateChanged, WorkItemEvents.AnyRemoved, CheckedIn, CheckedOut]
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings)
    {
        services.AddTenantDbContext<MyWorkDb>();
        services.AddIntegrationEvents<MyWorkDb>();
        services.AddMyWorkLive();
        services.AddScoped<WorkItemProjector>();
        services.AddScoped<MyWorkQuery>();
        services.AddIntegrationHandler<WorkItemAssignedHandler>(WorkItemEvents.AnyAssigned);
        services.AddIntegrationHandler<WorkItemStateChangedHandler>(WorkItemEvents.AnyStateChanged);
        services.AddIntegrationHandler<WorkItemRemovedHandler>(WorkItemEvents.AnyRemoved);
        services.AddIntegrationHandler<ShiftAttendanceHandler>(CheckedIn);
        services.AddIntegrationHandler<ShiftAttendanceHandler>(CheckedOut);
    }
}
