using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace soft.square.net.WebApi.Mail;

/// <summary>
/// Postmark's HTTP API (<c>POST /email</c>): a relay with its own reputation, which reports each message's delivery,
/// bounce or spam complaint to a webhook (the mail module's <c>/api/mail/webhooks/postmark</c>). The message carries the
/// kind as its tag and <see cref="OutgoingMail.Metadata"/> as Postmark metadata, which the webhook sends back.
/// </summary>
public sealed class PostmarkMailTransport(IHttpClientFactory clients, IOptionsMonitor<MailOptions> options, ILogger<PostmarkMailTransport> logger) : IMailTransport
{
    /// <summary>The named HttpClient it sends with.</summary>
    public const string ClientName = "postmark";

    private static readonly System.Text.Json.JsonSerializerOptions Json = new() { PropertyNamingPolicy = null };

    public bool IsConfigured => options.CurrentValue.IsConfigured;

    public string Name => "postmark";

    public bool ReportsDelivery => true;

    public async Task<MailSendResult> SendAsync(OutgoingMail mail, CancellationToken ct = default)
    {
        var o = options.CurrentValue;
        if (!o.IsConfigured) throw new InvalidOperationException("Mail is not configured (the Postmark server token and Mail:FromAddress).");

        var fromAddress = mail.FromAddress ?? o.FromAddress!;
        var body = new PostmarkEmail(
            From: new MailboxAddress(mail.FromName ?? o.FromName ?? fromAddress, fromAddress).ToString(),
            To: new MailboxAddress(mail.ToName ?? mail.To, mail.To).ToString(),
            Subject: mail.Subject,
            HtmlBody: mail.HtmlBody,
            TextBody: mail.TextBody,
            ReplyTo: string.IsNullOrWhiteSpace(mail.ReplyTo) ? null : mail.ReplyTo,
            Tag: mail.Kind,
            Metadata: mail.Metadata,
            Headers: mail.UnsubscribeUrl is { Length: > 0 } unsubscribe ? [new PostmarkHeader("List-Unsubscribe", "<" + unsubscribe + ">")] : null,
            MessageStream: o.Postmark.MessageStream,
            TrackOpens: false,
            TrackLinks: "None");

        using var request = new HttpRequestMessage(HttpMethod.Post, o.Postmark.BaseUrl.TrimEnd('/') + "/email")
        {
            Content = JsonContent.Create(body, options: Json), // Postmark's names are PascalCase
        };
        request.Headers.Add("X-Postmark-Server-Token", o.PostmarkToken);
        request.Headers.Accept.ParseAdd("application/json");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(o.Timeout);
        using var http = clients.CreateClient(ClientName);
        using var response = await http.SendAsync(request, timeout.Token);
        var answer = response.Content.Headers.ContentLength == 0 ? null
            : await response.Content.ReadFromJsonAsync<PostmarkAnswer>(timeout.Token);
        if (!response.IsSuccessStatusCode || answer is null || answer.ErrorCode != 0)
            throw new MailRelayException($"Postmark refused the message ({(int)response.StatusCode}, error {answer?.ErrorCode}): {answer?.Message}",
                answer?.ErrorCode ?? 0, permanent: answer?.ErrorCode is 300 or 406);
        logger.LogInformation("Mail '{Subject}' sent to {To} through Postmark ({MessageId}).", mail.Subject, mail.To, answer.MessageID);
        return new MailSendResult(answer.MessageID, answer.Message);
    }

    private sealed record PostmarkEmail(string From, string To, string Subject, string HtmlBody, string TextBody,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReplyTo,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Tag,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? Metadata,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PostmarkHeader>? Headers,
        string MessageStream, bool TrackOpens, string TrackLinks);

    private sealed record PostmarkHeader(string Name, string Value);

    private sealed record PostmarkAnswer(int ErrorCode, string? Message, string? MessageID);
}

/// <summary>A relay refused a message.</summary>
/// <param name="permanent">Sending it again can't work (e.g. Postmark 406: the address is on its inactive list).</param>
public sealed class MailRelayException(string message, int errorCode, bool permanent) : Exception(message)
{
    public int ErrorCode { get; } = errorCode;
    public bool Permanent { get; } = permanent;
}
