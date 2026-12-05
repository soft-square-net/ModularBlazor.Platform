namespace soft.square.net.WebApi.Indexing;

/// <summary>
/// Keeps the platform's own hosts out of search engines: the gateway, the API, Elsa Studio, the live hub. Only a
/// tenant's <b>site</b> hosts may be indexed, and those reach the Site module through host-matched gateway routes that
/// answer <c>/robots.txt</c> themselves (from the SEO policy or the indexable flag).
/// <para>
/// The gateway adds <see cref="HeaderValue"/> in <see cref="Header"/> to every answer on its non-site routes (see
/// <c>src/Aspire/Hybird/AppHost.cs</c>). YARP cannot write a body, so the robots.txt that disallows everything is served
/// here and reaches the gateway's host through its catch-all route. It does not depend on
/// <c>Indexing:Indexable</c>: these hosts are never indexed, in Production either.
/// </para>
/// </summary>
public static class NonSiteRobots
{
    public const string Path = "/robots.txt";
    public const string Body = "User-agent: *\nDisallow: /\n";
    public const string Header = "X-Robots-Tag";
    public const string HeaderValue = "noindex, nofollow";

    /// <summary>Maps <c>GET /robots.txt</c>, anonymous and for every tenant or none.</summary>
    public static IEndpointConventionBuilder MapNonSiteRobots(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(Path, Write).AllowAnonymous().ExcludeFromDescription();

    internal static Task Write(HttpContext http)
    {
        var response = http.Response;
        response.ContentType = "text/plain; charset=utf-8";
        response.Headers[Header] = HeaderValue;
        response.Headers.CacheControl = "public, max-age=86400";
        return response.WriteAsync(Body, http.RequestAborted);
    }
}
