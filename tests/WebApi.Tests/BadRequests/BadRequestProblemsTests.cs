using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.BadRequests;
using soft.square.net.WebApi.Localization;

namespace soft.square.net.WebApi.Tests.BadRequestHandling;

/// <summary>
/// Requests the endpoints cannot read, on a real host with the WebApi's localization and bad-request handling: a
/// ProblemDetails that names the parameter, in the request's language, never a stack trace. Development (where the
/// developer exception page used to print the BadHttpRequestException) and Production (where the answer was an empty 400).
/// </summary>
public abstract class BadRequestProblemsTests(string environment) : IAsyncLifetime
{
    private WebApplication _app = null!;
    private HttpClient _http = null!;

    public sealed record Item(string Name, int Count);

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddPlatformLocalization(builder.Configuration);
        builder.Services.AddPlatformBadRequests();

        _app = builder.Build();
        _app.UsePlatformLocalization();
        _app.UsePlatformBadRequests();
        _app.MapDelete("/posts/{id}/design", (int id, int version) => Results.NoContent());
        _app.MapGet("/items/{id}", (int id) => Results.Ok(id));
        _app.MapGet("/search", (int page) => Results.Ok(page));
        _app.MapGet("/keyed", ([FromHeader(Name = "X-Key")] string key) => Results.Ok(key));
        _app.MapPost("/items", (Item item) => Results.Ok(item));
        _app.MapGet("/boom", (HttpContext _) => { throw new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge); });
        await _app.StartAsync();
        _http = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
        _http.DefaultRequestHeaders.AcceptLanguage.Add(new StringWithQualityHeaderValue("en"));
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
    }

    private static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode status)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain("BadHttpRequestException");
        body.ShouldNotContain(" at Microsoft.");
        var problem = JsonDocument.Parse(body).RootElement;
        problem.GetProperty("status").GetInt32().ShouldBe((int)status);
        problem.GetProperty("title").GetString().ShouldBe("The request is not valid.");
        return problem;
    }

    [Fact]
    public async Task A_missing_query_parameter_is_named()
    {
        var problem = await Problem(await _http.DeleteAsync("/posts/36/design"), HttpStatusCode.BadRequest);
        problem.GetProperty("detail").GetString().ShouldBe("The required query parameter 'version' is missing.");
        problem.GetProperty("parameter").GetString().ShouldBe("version");
        problem.GetProperty("source").GetString().ShouldBe("query");
    }

    [Fact]
    public async Task The_endpoint_still_runs_when_the_request_is_valid()
    {
        (await _http.DeleteAsync("/posts/36/design?version=0")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_route_value_of_the_wrong_type_is_named_with_its_value()
    {
        var problem = await Problem(await _http.GetAsync("/items/abc"), HttpStatusCode.BadRequest);
        problem.GetProperty("detail").GetString().ShouldBe("The value 'abc' is not valid for the parameter 'id'.");
        problem.GetProperty("parameter").GetString().ShouldBe("id");
    }

    [Fact]
    public async Task A_query_value_of_the_wrong_type_is_named()
    {
        var problem = await Problem(await _http.GetAsync("/search?page=two"), HttpStatusCode.BadRequest);
        problem.GetProperty("parameter").GetString().ShouldBe("page");
    }

    [Fact]
    public async Task A_missing_header_is_named()
    {
        var problem = await Problem(await _http.GetAsync("/keyed"), HttpStatusCode.BadRequest);
        problem.GetProperty("detail").GetString().ShouldBe("The required header 'key' is missing.");
        problem.GetProperty("source").GetString().ShouldBe("header");
    }

    [Fact]
    public async Task Malformed_json_names_where_it_broke()
    {
        using var content = new StringContent("""{"name":"x","count":"many"}""", Encoding.UTF8, "application/json");
        var problem = await Problem(await _http.PostAsync("/items", content), HttpStatusCode.BadRequest);
        problem.GetProperty("parameter").GetString().ShouldBe("item");
        problem.GetProperty("path").GetString().ShouldBe("$.count");
        problem.GetProperty("detail").GetString().ShouldBe("The request body is not valid JSON at '$.count'.");
    }

    [Fact]
    public async Task Truncated_json_is_a_bad_request()
    {
        using var content = new StringContent("""{"name":""", Encoding.UTF8, "application/json");
        var problem = await Problem(await _http.PostAsync("/items", content), HttpStatusCode.BadRequest);
        problem.GetProperty("parameter").GetString().ShouldBe("item");
    }

    [Fact]
    public async Task A_missing_body_is_a_bad_request()
    {
        using var content = new StringContent("", Encoding.UTF8, "application/json");
        var problem = await Problem(await _http.PostAsync("/items", content), HttpStatusCode.BadRequest);
        problem.GetProperty("detail").GetString().ShouldBe("The request body is required.");
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_415()
    {
        using var content = new StringContent("name=x", Encoding.UTF8, "text/plain");
        var problem = await Problem(await _http.PostAsync("/items", content), HttpStatusCode.UnsupportedMediaType);
        problem.GetProperty("detail").GetString().ShouldBe("Send the request body as JSON (Content-Type: application/json).");
    }

    [Fact]
    public async Task Other_bad_requests_keep_their_status_and_text()
    {
        var problem = await Problem(await _http.GetAsync("/boom"), HttpStatusCode.RequestEntityTooLarge);
        problem.GetProperty("detail").GetString().ShouldBe("Request body too large.");
    }

    [Fact]
    public async Task The_texts_are_in_the_request_language()
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/posts/36/design");
        request.Headers.AcceptLanguage.Clear();
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("ar"));
        var response = await _http.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        problem.GetProperty("title").GetString().ShouldBe("الطلب غير صالح.");
        problem.GetProperty("detail").GetString().ShouldBe("المعامل المطلوب 'version' غير موجود في عنوان الطلب.");
        problem.GetProperty("parameter").GetString().ShouldBe("version");
    }
}

public sealed class BadRequestProblemsDevelopmentTests() : BadRequestProblemsTests(Environments.Development);

public sealed class BadRequestProblemsProductionTests() : BadRequestProblemsTests(Environments.Production);
