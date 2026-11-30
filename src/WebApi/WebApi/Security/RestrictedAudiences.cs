using Microsoft.AspNetCore.Authentication.JwtBearer;
using soft.square.net.WebApi.Contracts.Runs;

namespace soft.square.net.WebApi.Security;

/// <summary>
/// Token audiences this host accepts on some addresses only: a client meant for one thing gets tokens that are good
/// for nothing else. A token for the host's own audience (<c>Auth:Audience</c>) is not affected. A token without it is
/// accepted only when it has a restricted audience <b>and</b> the request is one that audience is for; anywhere else it
/// is no sign-in at all (401), whatever its user may do with another token.
/// <para>
/// Built in: <see cref="ElsaViewerAudience"/> (Elsa Studio opened to look at a run). It is accepted on Elsa's own API,
/// where the module lets such a token read a run and nothing else, and on one request outside it: Content's run check
/// (<see cref="IRunRecordAccess"/>, GET only, that exact address), which Elsa's press filter asks with the caller's
/// token and which answers yes or no.
/// </para>
/// </summary>
public static class RestrictedAudiences
{
    /// <summary>The audience of the identity service's <c>elsa.view</c> scope (keep in step with it).</summary>
    public const string ElsaViewerAudience = "modular-elsa-viewer";

    /// <summary>The module's private pipeline serves Elsa's API here; its other routes are not.</summary>
    public const string ElsaApiPath = "/api/elsa/elsa/api";

    private static readonly IReadOnlyDictionary<string, Func<string, PathString, bool>> Requests =
        new Dictionary<string, Func<string, PathString, bool>>(StringComparer.Ordinal)
        {
            [ElsaViewerAudience] = (method, path) =>
                path.StartsWithSegments(ElsaApiPath, StringComparison.OrdinalIgnoreCase) || IsContentRunCheck(method, path)
        };

    public static void Apply(JwtBearerOptions options, string audience)
    {
        options.Audience = null;
        options.TokenValidationParameters.ValidAudiences = [audience, .. Requests.Keys];
        var next = options.Events?.OnTokenValidated;
        options.Events ??= new JwtBearerEvents();
        options.Events.OnTokenValidated = async context =>
        {
            var audiences = context.Principal?.FindAll("aud").Select(c => c.Value).ToArray() ?? [];
            if (!Allowed(audiences, audience, context.Request.Method, context.Request.PathBase.Add(context.Request.Path)))
                context.Fail("This token is not accepted here.");
            else if (next is not null) await next(context);
        };
    }

    /// <summary>Whether a token with these audiences is accepted on this request (its path base included).</summary>
    internal static bool Allowed(IReadOnlyCollection<string> audiences, string own, string method, PathString path)
    {
        if (audiences.Contains(own, StringComparer.Ordinal))
            // Both at once would make the restriction depend on the order they are read in: refused.
            return !audiences.Any(Requests.ContainsKey);
        return audiences.Count == 1 && Requests.TryGetValue(audiences.First(), out var allows) && allows(method, path);
    }

    /// <summary>
    /// <c>GET /api/content/run-records/{type}/{id}/runs/{runId}</c> and nothing like it: the method, every segment, no
    /// segment more or less, no trailing slash. The three values are ones a run record's address may hold, so none of
    /// them can carry an encoded slash or lead elsewhere.
    /// </summary>
    private static bool IsContentRunCheck(string method, PathString path) =>
        HttpMethods.IsGet(method) &&
        path.Value?.Split('/') is ["", var api, var module, var records, var type, var id, var runs, var run] &&
        Is(api, "api") && Is(module, ContentModule) && Is(records, "run-records") && Is(runs, "runs") &&
        new RunRecordRef(ContentModule, type, id).IsValid && RunRecordRef.IsSafeId(run);

    private const string ContentModule = "content";

    private static bool Is(string segment, string value) => segment.Equals(value, StringComparison.OrdinalIgnoreCase);
}
