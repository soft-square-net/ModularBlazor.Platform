using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using soft.square.net.ModularBlazor.BlzWebClient.Auth;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The "mail" core module (<c>/api/mail</c>) with the signed-in user's token, for the tenant of that token: the server's
/// status, the tenant's settings, a test message, a message to members and the log. Each route checks its own
/// permission (<c>mail.settings.manage</c>, <c>mail.send</c>, <c>mail.log.read</c>).
/// </summary>
public sealed class MailApi(IHttpClientFactory httpClients)
{
  public const string SendPermission = "mail.send";
  public const string LogReadPermission = "mail.log.read";
  public const string SettingsPermission = "mail.settings.manage";

  public static readonly string[] AnyPermission = [SendPermission, LogReadPermission, SettingsPermission];

  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

  public sealed record Status(bool Configured, bool AddressesAvailable, string? FromAddress, string? FromName, List<string> AllowedFromDomains);

  public sealed record Settings(bool Enabled, string? FromName, string? FromAddress, string? ReplyTo, string Language,
      DateTimeOffset? UpdatedAt = null, string? UpdatedBy = null);

  public sealed record Skip(string UserId, string Reason);

  public sealed record QueueResult(int Queued, int Skipped, List<Skip> Skips);

  public sealed record LogItem(Guid Id, string Kind, string Source, string UserId, string? ToAddress, string? ToName, string Subject,
      string Status, string? Error, int Attempts, DateTimeOffset CreatedAt, DateTimeOffset? SentAt, DateTimeOffset? NextAttemptAt, string? RequestedBy);

  public sealed record LogPage(List<LogItem> Items, int Total, Dictionary<string, int> Counts);

  public Task<Status> StatusAsync() => SendAsync<Status>(HttpMethod.Get, "status", null);

  public Task<Settings> SettingsAsync() => SendAsync<Settings>(HttpMethod.Get, "settings", null);

  public Task<Settings> SaveSettingsAsync(Settings settings) => SendAsync<Settings>(HttpMethod.Put, "settings", settings);

  public Task<QueueResult> TestAsync() => SendAsync<QueueResult>(HttpMethod.Post, "test", null);

  public Task<QueueResult> SendMailAsync(IReadOnlyList<string> userIds, string subject, string body, string? buttonText, string? buttonUrl) =>
      SendAsync<QueueResult>(HttpMethod.Post, "send", new { userIds, subject, body, buttonText, buttonUrl });

  public Task<LogPage> LogAsync(string? status, string? q, int skip, int take) =>
      SendAsync<LogPage>(HttpMethod.Get,
          $"messages?skip={skip}&take={take}" + (string.IsNullOrEmpty(status) ? "" : $"&status={Uri.EscapeDataString(status)}")
          + (string.IsNullOrWhiteSpace(q) ? "" : $"&q={Uri.EscapeDataString(q.Trim())}"), null);

  private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body)
  {
    var http = httpClients.CreateClient(AuthServiceExtensions.WebApiClient);
    using var request = new HttpRequestMessage(method, $"api/mail/{path}")
    {
      Content = body is null ? null : JsonContent.Create(body, options: Json)
    };
    using var response = await http.SendAsync(request);
    if (response.IsSuccessStatusCode)
      return await response.Content.ReadFromJsonAsync<T>(Json) ?? throw new MailApiException(response.StatusCode, null);
    string? detail = null;
    try
    {
      var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
      if (problem.ValueKind == JsonValueKind.Object && problem.TryGetProperty("detail", out var d)) detail = d.GetString();
    }
    catch (Exception e) when (e is JsonException or NotSupportedException) { }
    throw new MailApiException(response.StatusCode, detail);
  }
}

public sealed class MailApiException(HttpStatusCode status, string? detail) : Exception(detail ?? $"HTTP {(int)status}")
{
  public HttpStatusCode Status { get; } = status;
}
