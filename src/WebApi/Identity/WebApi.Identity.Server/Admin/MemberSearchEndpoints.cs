using System.Security.Claims;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using soft.square.net.WebApi.Identity.Server.Auth;
using soft.square.net.WebApi.Identity.Server.Data;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Identity.Server.Admin;

/// <summary>
/// The member search behind the platform's user picker (<see cref="Memberships.SearchAsync"/>), on two routes:
/// <list type="bullet">
/// <item><c>POST /api/tenants/{tenant}/member-search</c>: with a member's own token (or one acting as a member), like the
/// member names. Names only:
/// <see cref="MemberSearchInput.IncludeEmails"/> is ignored, so a member can never ask for addresses here.</item>
/// <item><c>POST /api/service/tenants/{tenant}/member-search</c>: for the WebApi host's members client only (client
/// credentials of <c>Identity:MembersClient</c>, scope <c>identity.members</c>, audience <c>modular-identity</c>).
/// The host checks the caller's <c>users.email.read</c> permission before it calls, and this route trusts it for that.</item>
/// </list>
/// </summary>
public static class MemberSearchEndpoints
{
    public const string ServicePolicy = "identity-members";

    public static void AddMemberSearch(this IServiceCollection services) =>
        services.AddAuthorizationBuilder().AddPolicy(ServicePolicy, p => p
            .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context =>
            {
                var client = context.Resource is HttpContext http
                    ? http.RequestServices.GetRequiredService<IOptions<IdentityServerOptions>>().Value.MembersClient.ClientId
                    : null;
                var caller = context.User;
                return client is not null
                    && caller.HasScope(IdentityClaims.MembersScope)
                    && caller.HasAudience(IdentityClaims.IdentityAudience)
                    && string.Equals(caller.GetClaim(Claims.Subject), client, StringComparison.Ordinal);
            }));

    public static void MapMemberSearch(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/tenants/{tenant}/member-search", MembersAsync)
            .RequireAuthorization(MembershipAdminEndpoints.NamesPolicy)
            .WithTags("Member names");

        app.MapPost("/api/service/tenants/{tenant}/member-search", ServiceAsync)
            .RequireAuthorization(ServicePolicy)
            .WithTags("Member names");
    }

    private static async Task<IResult> MembersAsync(string tenant, MemberSearchInput input, ClaimsPrincipal caller, Memberships members,
        CancellationToken ct)
    {
        if (!await MembershipAdminEndpoints.CanSeeNamesAsync(caller, tenant, members, ct))
            return Results.Problem("Requires an active membership in this tenant (token for the same tenant).", statusCode: StatusCodes.Status403Forbidden);
        return await SearchAsync(tenant, input, includeEmails: false, members, ct);
    }

    private static Task<IResult> ServiceAsync(string tenant, MemberSearchInput input, Memberships members, CancellationToken ct) =>
        SearchAsync(tenant, input, input.IncludeEmails, members, ct);

    private static async Task<IResult> SearchAsync(string tenant, MemberSearchInput input, bool includeEmails, Memberships members, CancellationToken ct)
    {
        try { return Results.Ok(await members.SearchAsync(tenant, input, includeEmails, ct)); }
        catch (ArgumentException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status400BadRequest); }
    }
}
