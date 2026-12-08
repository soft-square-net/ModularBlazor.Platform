using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Carter;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Mail;

namespace soft.square.net.WebApi.Modules.Core.Mail;

public enum MailDeliveryOutcome { Delivered, Bounced, Complained }

/// <summary>What a relay reported about one message it took.</summary>
/// <param name="TenantId">From the message's metadata (<see cref="MailMetadata.Tenant"/>).</param>
/// <param name="MessageId">The mail module's id, from the metadata (<see cref="MailMetadata.Message"/>).</param>
/// <param name="ProviderId">The relay's id; it must be the one the relay answered when it took the message.</param>
/// <param name="Suppress">The address can't receive mail (a hard bounce, a complaint): the tenant stops sending to it.</param>
public sealed record MailDeliveryReport(string TenantId, Guid MessageId, string ProviderId, MailDeliveryOutcome Outcome, string? Detail,
    bool Suppress, DateTimeOffset? At);

/// <summary>
/// Applies relays' delivery reports to the tenants' logs (a singleton, outside requests' tenants: a report names its
/// tenant in its metadata). A delivery marks a sent message Delivered; a bounce or a complaint marks it Bounced or
/// Complained and, when the address is dead or its owner complained, puts the address on the tenant's suppression list.
/// </summary>
public sealed class MailDeliveryReports(IServiceProvider services, ITenantDirectory directory, TimeProvider time, ILogger<MailDeliveryReports> log)
{
    /// <summary>Applies the report; false when no message of the tenant matches it (another deployment's, or deleted).</summary>
    public async Task<bool> ApplyAsync(MailDeliveryReport report, CancellationToken ct)
    {
        if (directory.Find(report.TenantId) is not { } tenant) return false;
        await using var scope = services.CreateTenantScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<MailDb>();
        var message = await db.Messages.FirstOrDefaultAsync(m => m.Id == report.MessageId, ct);
        if (message is null || message.ProviderId is null || !string.Equals(message.ProviderId, report.ProviderId, StringComparison.Ordinal))
            return false;

        var at = report.At ?? time.GetUtcNow();
        switch (report.Outcome)
        {
            case MailDeliveryOutcome.Delivered:
                // A late delivery report never hides a bounce or a complaint.
                if (message.Status == MailStatus.Sent) message.Status = MailStatus.Delivered;
                break;
            case MailDeliveryOutcome.Bounced:
                if (message.Status != MailStatus.Complained) message.Status = MailStatus.Bounced;
                message.LastError = Cut(report.Detail, MailMessage.MaxError);
                break;
            case MailDeliveryOutcome.Complained:
                message.Status = MailStatus.Complained;
                message.LastError = Cut(report.Detail, MailMessage.MaxError);
                break;
        }
        message.ReportedAt = at;
        message.Stamp = Guid.NewGuid();

        if (report.Suppress && message.ToAddress is { } to)
        {
            var address = to.Trim().ToLowerInvariant();
            if (!await db.Suppressions.AnyAsync(s => s.Address == address, ct))
            {
                db.Suppressions.Add(new MailSuppression
                {
                    TenantId = tenant.Id,
                    Address = address,
                    Reason = report.Outcome == MailDeliveryOutcome.Complained ? MailSuppressionReasons.Complaint : MailSuppressionReasons.Bounce,
                    Detail = Cut(report.Detail, MailMessage.MaxError),
                    MessageId = message.Id,
                    CreatedAt = at,
                });
                log.LogInformation("Mail address of message {Id} suppressed for tenant {Tenant} ({Outcome})", message.Id, tenant.Id, report.Outcome);
            }
        }
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// A Postmark webhook body as a report: RecordType Delivery, Bounce or SpamComplaint, with the metadata the mail module
    /// sent. Null for other records (opens, clicks, subscription changes) and for messages the module did not send.
    /// </summary>
    public static MailDeliveryReport? FromPostmark(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object) return null;
        if (!body.TryGetProperty("Metadata", out var metadata) || metadata.ValueKind != JsonValueKind.Object) return null;
        var tenant = Text(metadata, MailMetadata.Tenant);
        if (tenant is null || !Guid.TryParse(Text(metadata, MailMetadata.Message), out var messageId)) return null;
        if (Text(body, "MessageID") is not { } providerId) return null;

        switch (Text(body, "RecordType"))
        {
            case "Delivery":
                return new(tenant, messageId, providerId, MailDeliveryOutcome.Delivered, Text(body, "Details"), false, Time(body, "DeliveredAt"));
            case "Bounce":
                var type = Text(body, "Type") ?? "Bounce";
                var inactive = body.TryGetProperty("Inactive", out var i) && i.ValueKind == JsonValueKind.True;
                var dead = inactive || type is "HardBounce" or "BadEmailAddress" or "ManuallyDeactivated";
                var detail = Text(body, "Description") is { } description ? $"{type}: {description}" : type;
                return new(tenant, messageId, providerId, MailDeliveryOutcome.Bounced, detail, dead, Time(body, "BouncedAt"));
            case "SpamComplaint":
                return new(tenant, messageId, providerId, MailDeliveryOutcome.Complained, "SpamComplaint", true, Time(body, "BouncedAt"));
            default:
                return null;
        }
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private static DateTimeOffset? Time(JsonElement e, string name) =>
        Text(e, name) is { } s && DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    private static string? Cut(string? value, int max) => value is null ? null : value.Length <= max ? value : value[..max];
}

public sealed record MailSuppressionDto(string Address, string Reason, string? Detail, Guid? MessageId, DateTimeOffset CreatedAt, string? CreatedBy);

public sealed record AddSuppressionInput(string Address, string? Detail = null);

/// <summary>
/// The relay's delivery webhook, and the tenant's suppression list (addresses it no longer sends to).
/// </summary>
public sealed class MailDeliveryEndpoints : ICarterModule
{
    public const int MaxSuppressionsListed = 500;

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        // Postmark posts here for every server event. Set the webhook URL to https://anything:{Mail:WebhookSecret}@{host}/api/mail/webhooks/postmark
        // with the Delivery, Bounce and Spam Complaint events. The tenant comes from the message's metadata, not the request.
        app.MapPost("webhooks/postmark", async (HttpRequest http, MailDeliveryReports reports, IOptionsMonitor<MailOptions> options, CancellationToken ct) =>
            {
                if (options.CurrentValue.WebhookSecret is not { Length: > 0 } secret) return Results.NotFound();
                if (!Authorized(http, secret)) return Results.Unauthorized();
                JsonElement body;
                try { body = await JsonSerializer.DeserializeAsync<JsonElement>(http.Body, cancellationToken: ct); }
                catch (JsonException) { return Results.BadRequest(); }
                // Unknown or not ours: 200 all the same, or the relay retries it for hours.
                if (MailDeliveryReports.FromPostmark(body) is { } report) await reports.ApplyAsync(report, ct);
                return Results.Ok();
            })
            .TenantOptional()
            .AllowAnonymous()
            .ExcludeFromDescription()
            .WithName("Mail_PostmarkWebhook");

        app.MapGet("suppressions", async (string? q, MailDb db, CancellationToken ct) =>
            {
                var query = db.Suppressions.AsNoTracking();
                if (q?.Trim().ToLowerInvariant() is { Length: > 0 } needle) query = query.Where(s => s.Address.Contains(needle));
                var rows = await query.OrderBy(s => s.Address).Take(MaxSuppressionsListed).ToListAsync(ct);
                return rows.Select(ToDto).ToList();
            })
            .RequirePermission(MailPermissions.LogRead)
            .WithName("Mail_Suppressions")
            .WithSummary($"Addresses the tenant no longer sends to (bounced, complained, or added by hand); at most {MaxSuppressionsListed}, by address.");

        app.MapPost("suppressions", async (AddSuppressionInput input, MailDb db, ITenantContext tenant, IAccessScopes access, TimeProvider time,
                CancellationToken ct) =>
            {
                var address = input.Address?.Trim().ToLowerInvariant() ?? "";
                if (address.Length > MailMessage.MaxAddress || !MailAddress.TryCreate(address, out var parsed) || parsed.Address != address)
                    return Results.Problem("Not an email address.", statusCode: StatusCodes.Status400BadRequest, title: "Bad address");
                if (input.Detail?.Length > MailMessage.MaxError)
                    return Results.Problem($"The note has at most {MailMessage.MaxError} characters.", statusCode: StatusCodes.Status400BadRequest, title: "Bad note");
                var row = await db.Suppressions.FirstOrDefaultAsync(s => s.Address == address, ct);
                if (row is null)
                {
                    db.Suppressions.Add(row = new MailSuppression
                    {
                        TenantId = tenant.Required.Id,
                        Address = address,
                        Reason = MailSuppressionReasons.Manual,
                        Detail = string.IsNullOrWhiteSpace(input.Detail) ? null : input.Detail.Trim(),
                        CreatedAt = time.GetUtcNow(),
                        CreatedBy = access.UserId,
                    });
                    await db.SaveChangesAsync(ct);
                }
                return Results.Ok(ToDto(row));
            })
            .RequirePermission(MailPermissions.SettingsManage)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("Mail_AddSuppression")
            .WithSummary("Stops sending to an address.");

        app.MapDelete("suppressions/{address}", async (string address, MailDb db, CancellationToken ct) =>
            {
                var key = address.Trim().ToLowerInvariant();
                return await db.Suppressions.Where(s => s.Address == key).ExecuteDeleteAsync(ct) > 0 ? Results.NoContent() : Results.NotFound();
            })
            .RequirePermission(MailPermissions.SettingsManage)
            .WithName("Mail_RemoveSuppression")
            .WithSummary("Sends to an address again (after its owner fixed their mailbox).");
    }

    /// <summary>HTTP basic authentication whose password is the secret (any user name), compared in constant time.</summary>
    public static bool Authorized(HttpRequest http, string secret)
    {
        var header = http.Headers.Authorization.ToString();
        if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)) return false;
        string decoded;
        try { decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header["Basic ".Length..].Trim())); }
        catch (FormatException) { return false; }
        var colon = decoded.IndexOf(':');
        if (colon < 0) return false;
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(decoded[(colon + 1)..])), SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    }

    private static MailSuppressionDto ToDto(MailSuppression s) => new(s.Address, s.Reason, s.Detail, s.MessageId, s.CreatedAt, s.CreatedBy);
}
