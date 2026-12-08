using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Localization;

namespace soft.square.net.WebApi.BadRequests;

/// <summary>
/// Requests the endpoints cannot read (a required query, route or header value missing, a value of the wrong type, a
/// body that is not JSON, the wrong content type) answer 400 (or 415, 413, ...) with a ProblemDetails (RFC 7807) in the
/// request's language, naming the parameter, on every environment and for every endpoint: the host's, Carter's and
/// runtime modules'. Never a stack trace (the developer exception page used to print one on Development).
/// <para>
/// Minimal APIs throw <see cref="BadHttpRequestException"/> for these only when
/// <see cref="RouteHandlerOptions.ThrowOnBadRequest"/> is on (by default only on Development; elsewhere they answered
/// an empty 400), so <see cref="AddPlatformBadRequests"/> turns it on everywhere and the middleware answers it.
/// Kestrel's own <see cref="BadHttpRequestException"/>s (a body over the size limit, ...) keep their status code, and the
/// empty 415 minimal APIs answer for a body that is not JSON gets a ProblemDetails too.
/// </para>
/// </summary>
public static class BadRequestProblems
{
    public static IServiceCollection AddPlatformBadRequests(this IServiceCollection services)
    {
        services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
        return services;
    }

    /// <summary>After <c>UsePlatformLocalization</c> (the texts are in the request's culture), before everything else.</summary>
    public static IApplicationBuilder UsePlatformBadRequests(this IApplicationBuilder app) => app.UseMiddleware<BadRequestProblemsMiddleware>();

    // The messages of RequestDelegateFactory (Microsoft.AspNetCore.Http.Extensions). A parameter's type may contain
    // spaces (Dictionary<string, int>), its name never does.
    private static readonly Regex Required = new(@"^Required parameter ""(?<type>.+) (?<name>[^\s""]+)"" was not provided from (?<source>.+)\.$", RegexOptions.CultureInvariant);
    private static readonly Regex BindFailed = new(@"^Failed to bind parameter ""(?<type>.+) (?<name>[^\s""]+)"" from ""(?<value>.*)""\.$", RegexOptions.CultureInvariant | RegexOptions.Singleline);
    private static readonly Regex BodyNotRead = new(@"^Failed to read parameter ""(?<type>.+) (?<name>[^\s""]+)"" from the request body as (?<format>JSON|form)\.$", RegexOptions.CultureInvariant);
    private static readonly Regex ImplicitBody = new(@"^Implicit body inferred for parameter ""(?<name>[^\s""]+)"" but no body was provided", RegexOptions.CultureInvariant);
    private static readonly Regex MediaType = new(@"^Expected a supported (?<format>JSON|form) media type but got ""(?<type>.*)""\.$", RegexOptions.CultureInvariant);

    /// <summary>The ProblemDetails for <paramref name="e"/>, its texts from <paramref name="texts"/> (keys are the English texts).</summary>
    public static IResult ToProblem(BadHttpRequestException e, IStringLocalizer texts)
    {
        var status = e.StatusCode is >= 400 and < 500 ? e.StatusCode : StatusCodes.Status400BadRequest;
        string? parameter = null;
        string detail;
        var extensions = new Dictionary<string, object?>();

        if (Required.Match(e.Message) is { Success: true } required)
        {
            parameter = required.Groups["name"].Value;
            var source = required.Groups["source"].Value;
            extensions["source"] = Source(source);
            detail = Source(source) switch
            {
                "body" => texts["The request body is required."],
                "query" => texts["The required query parameter '{0}' is missing.", parameter],
                "route" => texts["The required route value '{0}' is missing.", parameter],
                "header" => texts["The required header '{0}' is missing.", parameter],
                "form" => texts["The required form field '{0}' is missing.", parameter],
                _ => texts["The required parameter '{0}' is missing.", parameter],
            };
        }
        else if (BindFailed.Match(e.Message) is { Success: true } bind)
        {
            parameter = bind.Groups["name"].Value;
            detail = texts["The value '{0}' is not valid for the parameter '{1}'.", bind.Groups["value"].Value, parameter];
        }
        else if (BodyNotRead.Match(e.Message) is { Success: true } body)
        {
            parameter = body.Groups["name"].Value;
            extensions["source"] = "body";
            if (e.InnerException is JsonException { Path: { Length: > 0 } path })
            {
                extensions["path"] = path;
                detail = texts["The request body is not valid JSON at '{0}'.", path];
            }
            else
            {
                detail = body.Groups["format"].Value == "JSON"
                    ? texts["The request body is not valid JSON."]
                    : texts["The request body is not a valid form."];
            }
        }
        else if (ImplicitBody.Match(e.Message) is { Success: true } implicitBody)
        {
            parameter = implicitBody.Groups["name"].Value;
            extensions["source"] = "body";
            detail = texts["The request body is required."];
        }
        else if (MediaType.Match(e.Message) is { Success: true } media)
        {
            detail = media.Groups["format"].Value == "JSON"
                ? texts["Send the request body as JSON (Content-Type: application/json)."]
                : texts["Send the request body as a form."];
        }
        else
        {
            // Kestrel's and other framework texts (no stack, no internals): as they are.
            detail = e.Message;
        }

        if (parameter is not null) extensions["parameter"] = parameter;
        return Results.Problem(detail, statusCode: status, title: texts["The request is not valid."], extensions: extensions);
    }

    private static string Source(string source) => source switch
    {
        "query string" => "query",
        "route" => "route",
        "header" => "header",
        "form" => "form",
        "body" => "body",
        _ => source,
    };
}

internal sealed class BadRequestProblemsMiddleware(RequestDelegate next, IStringLocalizer<BadRequestProblemsMiddleware> texts, ILogger<BadRequestProblemsMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
            // A body of a content type the endpoint does not accept: routing answers with its own empty 415 endpoint.
            if (context.Response is { StatusCode: StatusCodes.Status415UnsupportedMediaType, HasStarted: false }
                && context.GetEndpoint() is not null)
            {
                await Results.Problem(texts["Send the request body as JSON (Content-Type: application/json)."],
                    statusCode: StatusCodes.Status415UnsupportedMediaType, title: texts["The request is not valid."]).ExecuteAsync(context);
            }
        }
        catch (BadHttpRequestException e) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
        {
            logger.LogDebug(e, "Bad request {Method} {Path}: {Message}", context.Request.Method, context.Request.Path, e.Message);
            context.Response.Clear();
            await BadRequestProblems.ToProblem(e, texts).ExecuteAsync(context);
        }
    }
}
