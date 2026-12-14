---
title: Mail
description: The platform's outgoing mail. Modules mail members by user id through the queued mail core module, or send one message to one address at once with ITransactionalMail. Transports (SMTP, Postmark), delivery reports, suppression, templates, members' choices, routes and permissions.
sidebar:
  order: 36
---

Modules never handle SMTP. The platform offers two ways to send mail, and both are in the contracts package
(`WebApi.Contracts.Mail`):

| | Mail members (`MailRequest`) | One message to one address (`ITransactionalMail`) |
| --- | --- | --- |
| Addressed by | 1 to 200 member **user ids** | An **email address**, member or not |
| Sent | Queued, by the `mail` core module's worker | **At once**, by the host |
| Kept | The body until sent, a log row 90 days | **Nothing**: no address, subject or link, in the database or logs |
| Retries, suppression, members' choices | Yes | No: the caller owns them |
| One-time secrets in links | Not allowed (the body is stored) | Allowed |
| Example | "A task was assigned to you" | A newsletter's confirmation link ([Audience](/modules/audience/)) |

## Mailing members (`MailRequest`)

Publish a `MailRequest` with `IIntegrationEvents.RequestMail(request, subject)`. It is the integration event
`mail.requested.v1`, so it goes out only when the module's own changes commit.

- A request names 1 to 200 members, a **kind** (`{module}.{what}`, for example `content.task-assigned`) and the text by
  language as plain text: subject, paragraphs, at most one button with an absolute http(s) URL, small print.
  `MailRequest.Problem()` says what is wrong with one before it is published.
- `Essential: true` is only for what members must get (security notices); such mail ignores their choices.

The `mail` module (`Modules/Core/WebApi.Modules.Core.Mail`) then:

1. **Looks the members up** on the identity service (`IMemberAddresses`, which needs `Auth:Members:ClientSecret`).
2. **Picks the text** in the tenant's mail language (else Arabic, else English) and lays it out with the tenant's name,
   accent colour and footer (`MailLayout`: inline styles, right to left for Arabic, a plain-text copy), plus the tenant's
   template for the kind, if any.
3. **Queues one row per member.** Unknown members, members without an address, suspended members, members who turned
   the kind off (`opted-out`), suppressed addresses, and everything while the tenant's mail is off or the deployment has
   no server are logged as `Skipped` with the reason.
4. **Sends.** A hosted worker on every replica that loads the module takes each active tenant's due messages every 5 s,
   claims each one (so replicas share the work and a message goes out once) and sends it with the host's transport. A
   failure is retried after 30 s, doubling up to an hour, 10 attempts in all, then `Failed`. Bodies are dropped once a
   message is sent or given up; log rows stay 90 days. The timing is in the module settings `Worker:Interval`,
   `Worker:BatchSize`, `Worker:MaxAttempts`, `Worker:Lock` and `Worker:Retention`.

The identity service sends its own messages (invitations, password links) from its own outbox.

In the HTML part of every platform mail, each `http(s)://` address in the small print (notes) is a clickable link
(since preview.36); trailing punctuation stays outside it and the rest of the text is still HTML-encoded. The
plain-text copy is unchanged.

## One message to one address (`ITransactionalMail`)

For mail to someone who is not a member, which the queue cannot carry:

```csharp
public sealed record TransactionalMail(string ToAddress, string Kind, string Language, MailContent Content,
    string? UnsubscribeUrl = null);

public interface ITransactionalMail
{
    Task SendAsync(TransactionalMail mail, CancellationToken ct = default);
}
```

- The host registers it (scoped). It checks the address and content, lays the message out like the rest under the
  tenant's name, and sends it **at once** through the transport. It keeps and logs nothing.
- The button's URL **may carry a one-time secret**, because nothing is stored.
- It throws `MailNotConfiguredException` when the deployment has no mail server or sender, `ArgumentException` for an
  invalid message, and another exception when the server refuses or cannot be reached. The caller decides what to do.
- `UnsubscribeUrl` (optional, since preview.36) is sent as the `List-Unsubscribe: <url>` header, over SMTP and with
  Postmark, so a mail client can offer "Unsubscribe". It must be an absolute http(s) URL without whitespace or `<>`,
  else `ArgumentException`. There is **no one-click** unsubscribe (`List-Unsubscribe-Post`): the address is a page the
  reader opens. Queued `MailRequest` mail has no such property.
- No queue, retries, suppression list or opt-outs: the caller owns those.
- It is absent in a test host. Resolve it optionally, as [Audience](/modules/audience/#mail) does: with it the module
  sends real mail, without it a logging fake.

Added in Platform 1.0.0-preview.35 (PR #167).

## Transports and sender

The transport is chosen at startup (`WebApi.Mail`), from the `Mail` settings or `ConnectionStrings:mail`:

| Transport | Configure |
| --- | --- |
| **SMTP** (Mailpit, Mailu, any relay's SMTP endpoint such as Amazon SES) | `smtp://` or `smtps://` in `ConnectionStrings:mail` |
| **Postmark** HTTP API | `postmark://api.postmarkapp.com`; the server token in `Mail:Password` or `Mail:Postmark:ServerToken`; `Mail:Postmark:MessageStream` = `outbound` |

Each message carries its kind (a Postmark tag, an `X-Mail-Kind` header) and the tenant and message id (Postmark
metadata, `X-Mail-Tenant` and `X-Mail-Message` headers), never personal data.

**Sender:** the deployment's `Mail:FromAddress`, under the tenant's name (or its own sender name). A tenant may send from
its own address only in one of `Mail:AllowedFromDomains` (domains the server may send for: SPF, DKIM). It can also set a
reply-to address and turn its mail off.

## Delivery reports and suppression

With Postmark and `Mail:WebhookSecret` set, add a Postmark webhook to
`https://any:{secret}@{gateway}/api/mail/webhooks/postmark` with the Delivery, Bounce and Spam Complaint events. The log
then shows `Delivered`, `Bounced` (with the reason) or `Complained`. A hard bounce, an address Postmark deactivated, or
a complaint puts the address on the tenant's **suppression list**, and nothing more is sent to it until it is removed.
SMTP servers report nothing: their messages stay `Sent`.

In a deployment of several pools, point the webhook at a pool that holds every tenant that sends.

## Wording, look and members' choices

- **Look:** the settings hold an accent colour (`#rrggbb`) and a footer (plain text, up to 500 characters).
- **Templates** (per kind and language) replace the subject and/or add an intro paragraph before the module's text, with
  the placeholders `{subject}`, `{name}` and `{tenant}`. The module's own text always follows.
- **Members' choices** (`/mail/preferences`, in the user menu): each kind of mail that is not essential can be turned
  off, or all of them. Test messages and essential mail are always sent.

## Routes and permissions (`/api/mail`)

| Route | Permission |
| --- | --- |
| `GET status`: whether the deployment has a server, its sender, the allowed domains | any of the three below |
| `GET`/`PUT settings`: on/off, sender name and address, reply-to, language, accent colour, footer | `mail.settings.manage` |
| `GET`/`PUT templates`, `DELETE templates/{kind}/{language}`, `POST templates/preview` | `mail.settings.manage` |
| `GET suppressions?q=` | `mail.log.read` |
| `POST suppressions`, `DELETE suppressions/{address}` | `mail.settings.manage` |
| `GET`/`PUT preferences`: the caller's own choices | signed in |
| `POST webhooks/postmark` | basic auth, `Mail:WebhookSecret` |
| `POST test`: a test message to the caller | `mail.settings.manage` |
| `POST send` `{ userIds, subject, body, buttonText?, buttonUrl? }` | `mail.send` |
| `GET messages?status=&q=&skip=&take=`: the log, newest first, never bodies | `mail.log.read` |

`mail.send` and `mail.settings.manage` are never held while [acting as another member](/backend/impersonation/). The
Blazor client's **Mail** page (`/mail`) shows the parts the user may use.

:::caution[Not verified]
An Audience confirmation sent through Mailpit (SMTP) is what led to the clickable links and `List-Unsubscribe` above.
The header and links have unit tests; no send through a real Postmark account has been checked.
:::
