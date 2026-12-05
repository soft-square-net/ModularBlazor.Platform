using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using soft.square.net.ModularBlazor.BlzWebClient.Auth;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The WebApi host's configuration packs (<c>/api/admin/packs</c>) with the signed-in user's token, for the tenant of that
/// token. Written by hand: a pack goes back and forth as the JSON it is.
/// </summary>
public sealed class PacksApi(IHttpClientFactory httpClients)
{
  /// <summary>The largest pack file the page reads (the server's own limit).</summary>
  public const long MaxFileSize = 8 * 1024 * 1024;

  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

  public sealed record Item(string Module, string Id, string Type, string Key, string Action, string? Detail, bool Replaceable, bool Blocks);

  public sealed record Report(bool CanInstall, bool Installed, string Stamp, List<Item> Items, bool Stale = false);

  public sealed record CatalogItem(string Type, string Key, string Title, string? Detail);

  public sealed record ModuleCatalog(string Module, List<CatalogItem> Items, string? Problem);

  public sealed record Selection(string Type, string Key);

  public sealed record ExportSpec(string Id, int Version, Dictionary<string, string> Name, List<Selection> Selection,
      Dictionary<string, string>? Description);

  public sealed record ExportResult(JsonElement? Pack, List<string> Warnings);

  public Task<List<ModuleCatalog>> CatalogAsync() => SendAsync<List<ModuleCatalog>>(HttpMethod.Get, "catalog", null);

  public Task<ExportResult> ExportAsync(ExportSpec spec) => SendAsync<ExportResult>(HttpMethod.Post, "export", spec);

  public Task<Report> PreviewAsync(JsonElement pack, IReadOnlyCollection<string> replace) =>
      SendAsync<Report>(HttpMethod.Post, "preview", new { pack, replace });

  /// <summary>Installs as previewed; a stale preview answers a report with <see cref="Report.Stale"/>.</summary>
  public Task<Report> InstallAsync(JsonElement pack, IReadOnlyCollection<string> replace, string stamp) =>
      SendAsync<Report>(HttpMethod.Post, "install", new { pack, replace, stamp });

  private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body)
  {
    var http = httpClients.CreateClient(AuthServiceExtensions.WebApiClient);
    using var request = new HttpRequestMessage(method, $"api/admin/packs/{path}")
    {
      Content = body is null ? null : JsonContent.Create(body, options: Json)
    };
    using var response = await http.SendAsync(request);
    // 409 on install carries the report that says the preview is stale.
    if (response.IsSuccessStatusCode || (response.StatusCode == HttpStatusCode.Conflict && path == "install"))
      return await response.Content.ReadFromJsonAsync<T>(Json)
             ?? throw new PacksApiException(response.StatusCode, null);
    string? detail = null;
    try
    {
      var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
      if (problem.ValueKind == JsonValueKind.Object && problem.TryGetProperty("detail", out var d)) detail = d.GetString();
    }
    catch (Exception e) when (e is JsonException or NotSupportedException) { }
    throw new PacksApiException(response.StatusCode, detail);
  }
}

public sealed class PacksApiException(HttpStatusCode status, string? detail) : Exception(detail ?? $"HTTP {(int)status}")
{
  public HttpStatusCode Status { get; } = status;

  public string? Detail { get; } = detail;
}
