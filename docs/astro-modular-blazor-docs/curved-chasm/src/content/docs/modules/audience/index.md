---
title: Audience
description: The Audience module, a newsletter sign-up with double opt-in and a separate, optional consent to use the reader's email as an anonymous ad ID (UID2). What it stores and never stores, its routes, settings, admin pages, mail and the go-live checklist.
---

> **Status:** the module, its admin pages, the Site sign-up pages, the MudTail UID2 wiring, real confirmation mail
> (through the platform's [`ITransactionalMail`](/backend/mail/#one-message-to-one-address-itransactionalmail)), the
> consent retention setting and a browser lab (real pages and Prebid, fake UID2 operator, in the module's `lab/`) are
> merged in
> [`ModularBlazor.Module.Audience`](https://github.com/soft-square-net/ModularBlazor.Module.Audience),
> Module.Site and the Platform. The module is built against Platform 1.0.0-preview.36.

:::danger[The consent wording is a draft]
The texts readers agree to (`ConsentWording.cs`, Arabic and English) have **not** been reviewed by a lawyer or approved
by the data controller (EU/UK GDPR, Saudi PDPL, privacy policy, retention). Keep `Site:Audience:Enabled` off, and UID2
off in the Ads Server, until they are approved.
:::

Audience keeps a tenant's newsletter readers: an email, no password, no session. A reader signs up on the public site,
confirms by a link in a mail, and may, separately, let the email be used as an anonymous ad ID (UID2) for the
[Ads Server](/ads-server/user-ids/#uid2-from-the-readers-newsletter-sign-up). It holds this reader data as its own small
service, next to [Readers](/modules/readers/).

Module id, route prefix and database schema: `audience`. Permissions: `audience.read` and `audience.manage`.

## How a sign-up works

```mermaid
sequenceDiagram
  participant R as Reader's browser
  participant S as Module.Site (/newsletter)
  participant A as Audience
  participant M as Platform mail
  R->>S: Form: newsletter ☐, ad ID ☐ (neither ticked)
  S->>A: POST /api/audience/public/subscribe
  A->>M: ITransactionalMail: confirmation link
  A-->>R: 202 "check your email" (always the same answer)
  R->>S: /newsletter/confirm?token=…: presses the button
  S->>A: GET /api/audience/public/confirm?token=…
  A-->>R: confirmed, consents granted with the wording version
```

- **No consent is pre-ticked or granted by default.** Signing up grants nothing; the confirmation link grants exactly
  what the form asked for. The ad-ID consent can only be asked together with the newsletter.
- `/subscribe` **always answers `202` with the same body**, whether the address is new, known, confirmed, unsubscribed,
  rate-limited or the mail failed: it never reveals whether an address exists.
- The confirmation link is single use and lives 48 hours. The unsubscribe ("manage") link in every mail's footer never
  expires.

## What is stored

Per tenant, in the tenant's database (schema `audience`):

| Table | Holds |
| --- | --- |
| `subscribers` | The email (trimmed, Unicode NFC, lower case; unique per tenant), status (`pending`, `confirmed`, `unsubscribed`, `erased`), language (`ar`/`en`), the sign-up, confirmation, unsubscribe and erase times, the nonce and expiry of the confirmation link in force, the time of the last confirmation mail |
| `consents` | One row per consent record: kind (`newsletter` or `ad-id`), wording version shown, source (`signup-form`), requested time, **granted time** (set only by the confirmation link), withdrawn time. A row without a granted time is a request, not a consent |
| `consent_log` | Append-only: granted, withdrawn and erased events with kind, wording version, source and time. A reader is only an id here, never an email |

**Never stored:**

- **IP addresses, user agents or device data**, in the database or in logs. The per-client rate limit keeps a SHA-256
  hash of the address in memory for an hour, per replica.
- **The email in logs.** Logs name a reader by id.
- **A hash of the email.** The UID2 hash is made in the reader's browser and kept only there (`mudtail.audience.v1`).
- Tokens and the token key, in logs (except the development switch `Audience:LogMailLinks`, off by default).

## Retention and erase

- **Unconfirmed sign-ups are deleted after 7 days** (`Audience:UnconfirmedRetentionDays`) by a job that runs hourly in
  every active tenant (`Audience:SweepInterval`; `0` turns it off).
- **Unsubscribe** withdraws every consent but keeps the email, so the address stays suppressed, until an admin erases it
  or the retention period passes.
- **Erase is permanent** (`audience.manage`): the email becomes a placeholder, the language, tokens and consent records
  are dropped, and the row stays only as an anonymous count. The consent log keeps its rows (no email) plus one `erased`
  row. Old links stop working; the same address may sign up again as a new reader.
- **Consent retention** (`Audience:ConsentRetentionMonths`, default **24**): a reader who unsubscribed or was erased
  longer ago than this is deleted completely, with the consent records and every consent log line. A reader with a consent
  in force is never touched. `0` or less keeps everything. It runs in the same job as above and logs only counts. The
  24 months are a proposal: the data controller sets the period.
- **Dry run:** with `Audience:RetentionDryRun=true` the job only counts and logs. The **Overview** tab and
  `GET /retention` always show what the next run would delete. Read it before the first real run on a live tenant:
  deletion is permanent.

## Routes (under `/api/audience`)

Anonymous (the tenant comes from the host name or `X-Tenant`):

| Route | Does |
| --- | --- |
| `GET /public/wording?lang=` | The consent texts in force (draft) and their `version`, for the form. Cached 60 s |
| `POST /public/subscribe` `{ email, language, newsletter, adId, wordingVersion? }` | Starts the double opt-in. `newsletter` must be true; `adId` only with it. 400 for a malformed request, 429 past the per-client limit, 503 while `Audience:TokenKey` is not set, 409 when `wordingVersion` is older than the wording in force (nothing stored) |
| `GET /public/confirm?token=` | Confirms and records the consent time and wording version. `200 { language, newsletter, adId, wordingVersion }`; 400 for a bad, used or expired link |
| `POST /public/unsubscribe?token=` | Withdraws the newsletter and the ad-ID consent. `204` (also when repeated) |
| `POST /public/withdraw-ad-id?token=` | Withdraws only the ad-ID consent. `204` |

Signed in:

| Route | Permission | Does |
| --- | --- | --- |
| `GET /subscribers?search=&status=&page=&pageSize=` | `audience.read` | One page, newest first; erased rows are not listed |
| `GET /subscribers/export` | `audience.manage` | CSV of confirmed newsletter readers, one column: `email` |
| `DELETE /subscribers/{id}` | `audience.manage` | Erase for good |
| `GET /consent-log?subscriberId=&kind=&page=&pageSize=` | `audience.read` | The consent log, newest first |
| `GET /counts` | `audience.read` | Counts by status, erased count, consents in force |
| `GET /retention` | `audience.read` | Dry run of consent retention: `{ cutoff, subscribers, logEntries, dryRun }`; `cutoff` is null when it is off. Deletes nothing |

**Tokens** are `base64url(payload).base64url(HMAC-SHA256)`, with a key derived per tenant from `Audience:TokenKey`, so a
token of one tenant fails in another. **Rate limits**: per client address (10 an hour, then 429), per email (3 an hour,
then the same 202 and nothing sent), and a 5-minute cooldown per reader. They are kept in memory per replica.

## Mail

The confirmation mail and the footer with the unsubscribe link are Arabic (default) and English templates. When the
host registers the platform's `ITransactionalMail` (Platform 1.0.0-preview.35 and later, with a mail server configured),
Audience sends through it at once and keeps nothing. Without it the module falls back to `LoggingAudienceMailer`, a
development fake that logs the reader id and the subject and **sends nothing**. See [Mail](/backend/mail/).

The confirmation mail also sends its unsubscribe link as the `List-Unsubscribe` header, so a mail client can show an
unsubscribe link (Platform 1.0.0-preview.36). There is no one-click POST (`List-Unsubscribe-Post`).

Audience stores who may be mailed; it does not compose or send newsletters.

## Settings (section `Audience`)

| Key | Default | Meaning |
| --- | --- | --- |
| `TokenKey` | none | **Required.** At least 32 random characters, per environment; never logged. Empty: the public routes answer 503. Changing it invalidates every link already mailed |
| `ConfirmationHours` | 48 | Life of a confirmation link |
| `UnconfirmedRetentionDays` | 7 | |
| `ConsentRetentionMonths` | 24 | Months after unsubscribe or erase until the reader is deleted completely; `0` or less keeps everything |
| `RetentionDryRun` | false | The job only counts and logs what consent retention would delete |
| `SweepInterval` | `01:00:00` | Retention job; `0` turns it off |
| `SubscribeIpPerHour` / `SubscribeEmailPerHour` / `ConfirmationCooldownMinutes` | 10 / 3 / 5 | |
| `SiteBaseUrl`, `ConfirmPath`, `UnsubscribePath` | empty, `/newsletter/confirm?token={token}&lang={lang}`, `/newsletter/unsubscribe?token={token}&lang={lang}` | Where the mail links point (the Site pages) |
| `ClientIpHeader` | empty | The header naming the reader's address when Site calls for the reader (for example `X-Client-IP`). Set the same name in `Site:Audience:ClientIpHeader`, and let the front end strip it from outside requests |
| `LogMailLinks` | false | Development only: logs the mail links, which hold tokens |
| `MaxPageSize` | 100 | |

## The site pages (Module.Site)

With `Site:Audience:Enabled=true` (off by default), [Module.Site](/modules/site/#newsletter-sign-up) serves four pages,
in Arabic or English, never indexed or cached, each with its own strict Content-Security-Policy:

| Page | What it is |
| --- | --- |
| `/newsletter` | The sign-up form: two separate boxes, neither ticked. The texts come from `GET /public/wording`, and the form sends back the version it showed |
| `/newsletter/confirm?token=` | The confirmation mail's link. **A button, not the page load**, so a mail scanner that opens links confirms nobody |
| `/newsletter/unsubscribe?token=` | Every mail's footer link: unsubscribe, or only stop the ad ID |
| `/newsletter/ad-id?token=` | Stop the ad ID only |

The pages' script calls the site's own origin (`/_audience/subscribe`, `/_audience/confirm`, `/_audience/unsubscribe`,
`/_audience/withdraw-ad-id`), and Site forwards them to Audience with `X-Tenant`. How the ad-ID record in the browser
becomes a UID2 token is in [User IDs and reader sign-up](/ads-server/user-ids/#uid2-from-the-readers-newsletter-sign-up).

## Admin pages

One menu item, **Audience**, with three tabs, in English and Arabic:

| Tab | Shows | Permission |
| --- | --- | --- |
| **Overview** | Newsletter and ad-ID consents in force, counts by status (waiting for confirmation, confirmed, unsubscribed, erased), and **Export**: *Prepare the file*, then *Download newsletter.csv*; **Retention**: what the next retention run would delete | `audience.read`; export needs `audience.manage` |
| **Readers** | Search by part of the email, filter by status; email, language, newsletter, ad ID, sign-up date; **Erase** (confirm: it cannot be undone) | `audience.read`; erase needs `audience.manage` |
| **Consent log** | Each consent given or withdrawn, with the wording version and the first 8 characters of the reader's id; filter by kind | `audience.read` |

## Answering a reader's request

- **"Show me my data":** Readers → search the address; Consent log → that reader's entries. Send them only to the
  address on record.
- **"Correct my address":** erase the old one and ask the reader to sign up again.
- **"Delete my data":** Readers → **Erase**. If they used the ad ID, point them to the UID2 operator's opt-out page too.
- **"Stop the ads, keep the newsletter":** the reader uses `/newsletter/ad-id` (in every mail). An admin cannot withdraw
  a consent for them.
- **Export** is for sending the newsletter only. The file holds personal data: do not keep copies.

## Go-live checklist

1. Consent wording approved and `ConsentWording.Version` set.
2. Privacy policy section live, with the controller, contact and retention filled in (a draft is in the module's
   `docs/privacy-and-operations.md`).
3. `Audience:TokenKey` set: a long random secret per environment.
4. The host's mail server configured (`Mail` settings or `ConnectionStrings:mail`) on a platform release with
   `ITransactionalMail`. Otherwise **nothing is sent**.
5. `Audience:SiteBaseUrl` set to the public site's address.
6. `Audience:ClientIpHeader` and `Site:Audience:ClientIpHeader` set to the same header, stripped by the front end.
7. Grants: who gets `audience.read` and `audience.manage`.
   Confirm `Audience:ConsentRetentionMonths`, and check the dry-run count before the first real run.
8. UID2: the Ads Server's UID2 settings, with the UID2 integration environment first and production only after the
   policy is live.
9. `Site:Audience:Enabled=true`.

:::caution[Not verified]
- **No real send** against a mail server has been tried. The platform's transactional mail has tests, but no real SMTP
  or Postmark send was run.
- **No real UID2 operator** has been tried.

There is no automatic per-reader data export and no self-service "delete my data" page: an admin does both on request.
:::

## Building and installing

```powershell
dotnet build ModularBlazor.Module.Audience.slnx
```

```powershell
dotnet test ModularBlazor.Module.Audience.slnx
```

The platform packages come from the soft-square-net GitHub Packages feed, which needs `GITHUB_PACKAGES_TOKEN` (a classic
token with `read:packages`). The platform version is pinned in `global.json`. The repository has a playground
(`playground/`, an Aspire AppHost with a throwaway token key and `LogMailLinks` on) that runs the module inside a
platform. Migrations exist for PostgreSQL, SQL Server, MySQL and Oracle. How runtime modules are installed is in
[Runtime modules](/backend/runtime-modules/).
