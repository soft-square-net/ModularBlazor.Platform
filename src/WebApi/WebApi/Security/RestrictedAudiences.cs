using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace soft.square.net.WebApi.Security;

/// <summary>
/// Token audiences this host accepts on some addresses only: a client meant for one thing gets tokens that are good
/// for nothing else. A token for the host's own audience (<c>Auth:Audience</c>) is not affected. A token without it is
/// accepted only when it has a restricted audience <b>and</b> the request's path is under one of that audience's path
/// prefixes; anywhere else it is no sign-in at all (401), whatever its user may do with another token.
/// <para>
/// Built in: <see cref="ElsaViewerAudience"/> (Elsa Studio opened to look at a run), accepted on Elsa's own API only,
/// where the module lets such a token read a run and nothing else.
/// </para>
/// </summary>
public static class RestrictedAudiences
{
    /// <summary>The audience of the identity service's <c>elsa.view</c> scope (keep in step with it).</summary>
    public const string ElsaViewerAudience = "modular-elsa-viewer";

    /// <summary>The module's private pipeline serves Elsa's API here; its other routes are not.</summary>
    public const string ElsaApiPath = "/api/elsa/elsa/api";

    private static readonly IReadOnlyDictionary<string, string> Paths = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [ElsaViewerAudience] = ElsaApiPath
    };

    public static void Apply(JwtBearerOptions options, string audience)
    {
        options.Audience = null;
        options.TokenValidationParameters.ValidAudiences = [audience, .. Paths.Keys];
        var next = options.Events?.OnTokenValidated;
        options.Events ??= new JwtBearerEvents();
        options.Events.OnTokenValidated = async context =>
        {
            var audiences = context.Principal?.FindAll("aud").Select(c => c.Value).ToArray() ?? [];
            if (!Allowed(audiences, audience, context.Request.PathBase.Add(context.Request.Path)))
                context.Fail("This token is not accepted here.");
            else if (next is not null) await next(context);
        };
    }

    /// <summary>Whether a token with these audiences is accepted on this path (the request's path base included).</summary>
    internal static bool Allowed(IReadOnlyCollection<string> audiences, string own, PathString path)
    {
        if (audiences.Contains(own, StringComparer.Ordinal))
            // Both at once would make the restriction depend on the order they are read in: refused.
            return !audiences.Any(Paths.ContainsKey);
        return audiences.Count == 1 && Paths.TryGetValue(audiences.First(), out var prefix) &&
               path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
