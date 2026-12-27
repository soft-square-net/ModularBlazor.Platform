using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using soft.square.net.ModularBlazor.BlzWebClient.Auth;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The WebApi's OpenAPI documents (<c>/openapi</c> and the documents it lists) through the gateway. They are public where
/// they are enabled (development, or <c>OpenApi:Enabled</c>) and absent otherwise: <see cref="DocumentsAsync"/> answers null then.
/// </summary>
public sealed class OpenApiDocsApi(IHttpClientFactory httpClients, IConfiguration configuration)
{
  public sealed record Document(string Name, string Title, string Url, bool IsDefault);

  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

  /// <summary>Pools the gateway exposes under /pools/{pool} (wwwroot/appsettings.json "WebApi:Pools").</summary>
  public IReadOnlyList<string> Pools { get; } = configuration.GetSection("WebApi:Pools").Get<string[]>() ?? [];

  /// <summary>The documents of a pool (the core pool when none is named); null when the API serves none.</summary>
  public async Task<IReadOnlyList<Document>?> DocumentsAsync(string? pool = null)
  {
    using var response = await Http(pool).GetAsync("openapi");
    if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed) return null;
    response.EnsureSuccessStatusCode();
    return await response.Content.ReadFromJsonAsync<List<Document>>(Json) ?? [];
  }

  /// <summary>One document, by the address <see cref="DocumentsAsync"/> gave (it already carries the gateway prefix the API saw).</summary>
  public async Task<JsonElement> ReadAsync(Document document)
  {
    using var response = await httpClients.CreateClient(AuthServiceExtensions.WebApiClient).GetAsync(document.Url);
    response.EnsureSuccessStatusCode();
    return await response.Content.ReadFromJsonAsync<JsonElement>(Json);
  }

  private HttpClient Http(string? pool)
  {
    var http = httpClients.CreateClient(AuthServiceExtensions.WebApiClient);
    if (!string.IsNullOrWhiteSpace(pool)) http.BaseAddress = new Uri(http.BaseAddress!, $"pools/{Uri.EscapeDataString(pool)}/");
    return http;
  }
}
