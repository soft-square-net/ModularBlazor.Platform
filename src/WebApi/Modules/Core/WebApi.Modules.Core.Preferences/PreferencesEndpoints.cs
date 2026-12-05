using System.Security.Claims;
using System.Text.Json;
using Carter;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using soft.square.net.WebApi.Contracts.Security;

namespace soft.square.net.WebApi.Modules.Core.Preferences;

/// <summary>A module's values for the caller (<c>GET /api/preferences/{module}</c>).</summary>
public sealed record PreferenceList(string Module, IReadOnlyDictionary<string, JsonElement> Values);

/// <summary>
/// /api/preferences: the caller's own preferences in the request's tenant. No permission is needed, and no route takes a
/// user: the owner is the token's issuer and subject. While acting as another member, reads show that member's values
/// and writes are refused (403): the actor must not change the person's settings.
/// </summary>
public sealed class PreferencesEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("{module}", async (string module, ClaimsPrincipal user, PreferenceStore store, CancellationToken ct) =>
            {
                if (Owner(user) is not { } owner) return Results.Unauthorized();
                if (!PreferenceRules.IsValidModule(module)) return BadModule(module);
                return Results.Ok(new PreferenceList(module, await store.ListAsync(owner, module, ct)));
            })
            .RequireAuthorization()
            .Produces<PreferenceList>()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("Preferences_List")
            .WithSummary("The caller's preferences of a module, by key.");

        app.MapGet("{module}/{**key}", async (string module, string key, ClaimsPrincipal user, PreferenceStore store, CancellationToken ct) =>
            {
                if (Owner(user) is not { } owner) return Results.Unauthorized();
                if (Check(module, key) is { } bad) return bad;
                return await store.GetAsync(owner, module, key, ct) is { } value ? Results.Ok(value) : Results.NotFound();
            })
            .RequireAuthorization()
            .Produces<JsonElement>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("Preferences_Get")
            .WithSummary("One of the caller's preferences; 404 when unset.");

        app.MapPut("{module}/{**key}", async (string module, string key, HttpRequest request, ClaimsPrincipal user, IAccessScopes access,
                PreferenceStore store, CancellationToken ct) =>
            {
                if (Owner(user) is not { } owner) return Results.Unauthorized();
                if (Check(module, key) is { } bad) return bad;
                if (access.IsActing) return Acting();
                var (value, problem) = await ReadValueAsync(request, ct);
                if (problem is not null) return problem;
                return await store.SetAsync(owner, module, key, value, ct) == PreferenceWrite.Saved
                    ? Results.NoContent()
                    : Results.Problem($"At most {PreferenceRules.MaxEntries} preferences can be kept; remove some first.",
                        statusCode: StatusCodes.Status409Conflict, title: "Too many preferences");
            })
            .RequireAuthorization()
            .Accepts<JsonElement>("application/json")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .WithName("Preferences_Set")
            .WithSummary($"Sets one of the caller's preferences to the JSON body (at most 16 KiB; at most 500 values per user and tenant).");

        app.MapDelete("{module}/{**key}", async (string module, string key, ClaimsPrincipal user, IAccessScopes access, PreferenceStore store,
                CancellationToken ct) =>
            {
                if (Owner(user) is not { } owner) return Results.Unauthorized();
                if (Check(module, key) is { } bad) return bad;
                if (access.IsActing) return Acting();
                await store.RemoveAsync(owner, module, key, ct);
                return Results.NoContent();
            })
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("Preferences_Remove")
            .WithSummary("Removes one of the caller's preferences (204 whether or not it was set).");
    }

    /// <summary>The caller, by the issuer and subject of their token; null when the token has no subject.</summary>
    public static PreferenceOwner? Owner(ClaimsPrincipal user)
    {
        if (user.FindFirst(PlatformClaims.Subject) is not { Value.Length: > 0 } subject) return null;
        var issuer = user.FindFirst("iss")?.Value is { Length: > 0 } iss ? iss : subject.Issuer;
        return new PreferenceOwner(issuer, subject.Value);
    }

    /// <summary>Reads the body as one JSON value of at most <see cref="PreferenceRules.MaxValueBytes"/> bytes.</summary>
    public static async Task<(JsonElement Value, IResult? Problem)> ReadValueAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > PreferenceRules.MaxValueBytes) return (default, TooLarge());
        var buffer = new byte[PreferenceRules.MaxValueBytes + 1];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await request.Body.ReadAsync(buffer.AsMemory(read), ct);
            if (n == 0) break;
            read += n;
        }

        if (read > PreferenceRules.MaxValueBytes) return (default, TooLarge());
        try
        {
            using var document = JsonDocument.Parse(buffer.AsMemory(0, read));
            return (document.RootElement.Clone(), null);
        }
        catch (JsonException)
        {
            return (default, Results.Problem("The body must be one JSON value.", statusCode: StatusCodes.Status400BadRequest, title: "Not JSON"));
        }
    }

    private static IResult? Check(string module, string key) =>
        !PreferenceRules.IsValidModule(module) ? BadModule(module)
        : !PreferenceRules.IsValidKey(key)
            ? Results.Problem($"A key has letters, digits, '.', '_', ':', '/', '-' and starts with a letter or digit (at most {PreferenceRules.MaxKeyLength}).",
                statusCode: StatusCodes.Status400BadRequest, title: "Bad key")
            : null;

    private static IResult BadModule(string module) =>
        Results.Problem($"A module has lower case letters, digits, '.', '-' and starts with a letter or digit (at most {PreferenceRules.MaxModuleLength}).",
            statusCode: StatusCodes.Status400BadRequest, title: "Bad module");

    private static IResult TooLarge() =>
        Results.Problem($"A preference value may be at most {PreferenceRules.MaxValueBytes / 1024} KiB of JSON.",
            statusCode: StatusCodes.Status413PayloadTooLarge, title: "Too large");

    private static IResult Acting() =>
        Results.Problem("Preferences are not saved while acting as another member: they are that member's own.",
            statusCode: StatusCodes.Status403Forbidden, title: "Acting as another member");
}
