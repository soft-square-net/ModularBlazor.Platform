using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using soft.square.net.ModularBlazor.BlzWebClient.Auth;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The "mail" core module (<c>/api/mail</c>) with the signed-in user's token, for the tenant of that token: the server's
/// status, the tenant's settings, templates and suppression list, a test message, a message to members and the log
/// (each route checks its own permission: <c>mail.settings.manage</c>, <c>mail.send</c>, <c>mail.log.read</c>), and
/// the caller's own mail choices (any signed-in member).
/// </summary>
public sealed class MailApi(IHttpClientFactory httpClients)
{
  public const string SendPermission = "mail.send";
  public const string LogReadPermission = "mail.log.read";
  public const string SettingsPermission = "mail.settings.manage";

  public static readonly string[] AnyPermission = [SendPermission, LogReadPermission, SettingsPermission];

  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

  public sealed record Status(bool Configured, bool AddressesAvailable, string? FromAddress, string? FromName, List<string> AllowedFromDomains,
      string Transport = "smtp", bool ReportsDelivery = false);

  public sealed record Settings(bool Enabled, string? FromName, string? FromAddress, string? ReplyTo, string Language,
      DateTimeOffset? UpdatedAt = null, string? UpdatedBy = null, string? AccentColor = null, string? Footer = null);

  public sealed record Template(string Kind, string Language, string? Subject, string? Intro, DateTimeOffset? UpdatedAt = null, string? UpdatedBy = null);

  public sealed record TemplateList(List<Template> Templates, List<string> Kinds);

  public sealed record Preview(string Subject, string Html);

  public sealed record Suppression(string Address, string Reason, string? Detail, Guid? MessageId, DateTimeOffset CreatedAt, string? CreatedBy);

  public sealed record KindChoice(string Kind, bool Off);

  public sealed record Preferences(bool AllOff, List<KindChoice> Kinds);

  public sealed record Skip(string UserId, string Reason);

  public sealed record QueueResult(int Queued, int Skipped, List<Skip> Skips);

  public sealed record LogItem(Guid Id, string Kind, string Source, string UserId, string? ToAddress, string? ToName, string Subject,
      string Status, string? Error, int Attempts, DateTimeOffset CreatedAt, DateTimeOffset? SentAt, DateTimeOffset? NextAttemptAt, string? RequestedBy,
      bool Essential = false, string? ServerResponse = null, DateTimeOffset? ReportedAt = null);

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

  public Task<TemplateList> TemplatesAsync() => SendAsync<TemplateList>(HttpMethod.Get, "templates", null);

  /// <summary>Saves a wording; null when both parts were empty (the module's own wording again).</summary>
  public Task<Template?> SaveTemplateAsync(Template template) => SendAsync<Template?>(HttpMethod.Put, "templates", template);

  public Task RemoveTemplateAsync(string kind, string language) =>
      SendAsync<object?>(HttpMethod.Delete, $"templates/{Uri.EscapeDataString(kind)}/{Uri.EscapeDataString(language)}", null);

  public Task<Preview> PreviewTemplateAsync(Template template) => SendAsync<Preview>(HttpMethod.Post, "templates/preview", template);

  public Task<List<Suppression>> SuppressionsAsync(string? q) =>
      SendAsync<List<Suppression>>(HttpMethod.Get, "suppressions" + (string.IsNullOrWhiteSpace(q) ? "" : $"?q={Uri.EscapeDataString(q.Trim())}"), null);

  public Task<Suppression> AddSuppressionAsync(string address, string? detail) =>
      SendAsync<Suppression>(HttpMethod.Post, "suppressions", new { address, detail });

  public Task RemoveSuppressionAsync(string address) => SendAsync<object?>(HttpMethod.Delete, $"suppressions/{Uri.EscapeDataString(address)}", null);

  public Task<Preferences> PreferencesAsync() => SendAsync<Preferences>(HttpMethod.Get, "preferences", null);

  public Task<Preferences> SavePreferencesAsync(Preferences preferences) => SendAsync<Preferences>(HttpMethod.Put, "preferences", preferences);

  private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body)
  {
    var http = httpClients.CreateClient(AuthServiceExtensions.WebApiClient);
    using var request = new HttpRequestMessage(method, $"api/mail/{path}")
    {
      Content = body is null ? null : JsonContent.Create(body, options: Json)
    };
    using var response = await http.SendAsync(request);
    if (response.StatusCode == HttpStatusCode.NoContent && default(T) is null) return default!;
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
