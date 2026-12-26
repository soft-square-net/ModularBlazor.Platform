---
title: Setting up Social
description: "Install the Social module, its settings, the legal-entity gate that guards Connect, connecting each network, bring-your-own-app, and the limits of what was tested."
sidebar:
  label: Setting it up
---

:::caution[Untested against real networks]
Nothing here has been tried with a real Telegram bot, Meta app, Google project or other network account. Every value
below that names a network's endpoint, scope or limit is from documentation and unverified.
:::

## Install

1. Zip the build output of `WebApi.Modules.Social.Web` and upload it on **Host Modules**, then activate it. The tenant
   migrations run per tenant (PostgreSQL, SQL Server, MySQL and Oracle are generated; none was run on a real database).
2. On **Client Modules** upload the API client `soft.square.net.WebApi.Modules.Social.Client.dll` first, then
   `soft.square.net.Module.Social.dll`.
3. Set `Social:SiteBaseUrl` and the settings of the networks you use (below). Put real app ids and secrets only in the
   host's settings, never in a repository.
4. Complete the owning organization's legal entity in [Organization](/modules/organization/) (below).
5. Grant the [permissions](/modules/social/permissions/).

The repository's `playground/` is an Aspire AppHost that runs the module with the platform. It was not used for these pages.

## Settings

Section `Social`, on the Host Modules page. The Meta, Google, X, LinkedIn and TikTok values in the manifest are empty placeholders.

| Key | Default | Meaning |
| --- | --- | --- |
| `Social:SiteBaseUrl` | empty | The public address of the site. The story's path is added to it. **Required to post** |
| `Social:ApiBaseUrl` | `http://localhost:5080` | The gateway where Content's public API is read |
| `Social:Telegram:ApiBaseUrl` | `https://api.telegram.org` | Bot API address |
| `Social:Facebook:AppId`, `AppSecret`, `RedirectUri` | empty | The platform's Meta app. `RedirectUri` is the client page `/social/oauth/facebook`. Empty: Facebook cannot be connected |
| `Social:Facebook:PostMode` | `link` | `link` (image from the page's Open Graph tags) or `photo` |
| `Social:Facebook:Scopes` | `pages_show_list,pages_read_engagement,pages_manage_posts` | OAuth scopes |
| `Social:YouTube:ClientId`, `ClientSecret`, `RedirectUri` | empty | The platform's Google OAuth client |
| `Social:YouTube:ApiProjectAudited` | `false` | Set `true` only after Google confirms the audit. While `false`, pages warn that uploads stay private |
| `Social:YouTube:SourceHosts` | empty | Hosts a video file may be read from. Empty: the hosts of `SiteBaseUrl` and `ApiBaseUrl` |
| `Social:X:ClientId`, `ClientSecret`, `RedirectUri` | empty | The platform's X app |
| `Social:X:MonthlySpendCapUsd` | `0` | `0` means posting and reading are **blocked**, not unlimited. `CostPerPostUsd` `0.01` and `CostPerReadUsd` `0.005` are placeholders: set them from X's price list. The count is an estimate, not X's bill |
| `Social:Instagram:RedirectUri` | empty | The client page `/social/oauth/instagram` (same Meta app as Facebook) |
| `Social:Instagram:AppReviewed` | `false` | Until `true`, the Accounts page says only people with a role on the Meta app can connect and post |
| `Social:Instagram:ImageHosts` | empty | Hosts an image may come from (Meta fetches it). Empty: the site's and API's hosts |
| `Social:LinkedIn:ClientId`, `ClientSecret`, `RedirectUri` | empty | The platform's LinkedIn app; `CommunityManagementApproved` `false` shows a warning |
| `Social:TikTok:ClientId`, `ClientSecret`, `RedirectUri` | empty | The platform's TikTok app; `Audited` `false` sends every post private |
| `Social:OwnApps:Enabled` | `true` | Tenants may register their own app |
| `Social:LegalEntity:Source` | `organization` | `organization`, or `stub` for tests and development (`StubComplete` `true`) |
| `Social:Utm:Enabled`, `Medium`, `Campaign` | `true`, `social`, `newsroom` | UTM tags on the story link; `utm_source` is the network. A tag the link already has is kept |
| `Social:Approval:Definition` | `social-post-approval` | The Elsa workflow definition that asks the approvers |
| `Social:Scheduler:Enabled`, `PollSeconds`, `LeaseSeconds`, `BatchSize` | `true`, `30`, `120`, `10` | Whether this replica sends scheduled posts; poll interval; lease; posts per tenant per pass |
| `Social:Scheduler:MaxAttempts`, `RetryMinutes` | `3`, `5` | Tries of a scheduled post, and the wait before the next (times the attempt number) |
| `Social:Stats:PollSeconds`, `MaxAgeDays`, `CommentRetentionDays` | `60`, `90`, `180` | Poller interval, how long a post is read, and how long comments are kept (`0` keeps them) |
| `Social:Stats:PublishSnapshots` | `false` | Announce each read as `social.metrics-snapshot.v1` (totals only) |
| `Social:Legal:BaseUrl`, `ProcessorEnabled`, `ProcessorSeconds`, `ProcessorBatch`, `WebhookToleranceSeconds` | see [Legal pages](/modules/social/legal/) | The public base address of the legal pages, the deletion processor, and the TikTok timestamp tolerance (`300`) |
| `Social:MaxPageSize` | `100` | Largest page of a list |

## The legal-entity gate

Connecting an account is gated by the tenant's legal entity, because Meta's app review needs it. Social reads it from
Module.Organization through its published contract, as the caller, with the tenant.

- A **Telegram** channel needs no missing field: legal name, display name, registration number, country code, address,
  domains, responsible person and contact email. The privacy, terms and data-deletion page addresses are not required: the
  module hosts them itself.
- **Facebook** (Connect, the OAuth start and the final connect) also needs a **signer**: the head of the owning
  organization's Development unit, read from Organization and never typed in Social.
- No record, or Organization not installed: everything is missing. Organization unreachable: the gate stays closed with the
  single missing field `Organization`.
- A tenant's **own app** is not held to the platform-app signer and mailbox gate, only the ordinary legal-data check.

The contact mailbox that Meta and Google reviewers write to is set on this module's **Settings** page (a validated email,
audited as `settings.changed`), and is required before the Facebook sign-in can start. Upgrade the host before the
Organization module, as for any module that reads it.

## Connecting a network

All `POST` routes need `social.accounts.manage` and are reached from the **Accounts** page.

| Network | Routes | What is stored |
| --- | --- | --- |
| Telegram | `POST /accounts/telegram` (bot token and channel id) | The token, in the vault. The bot must be an administrator that may post |
| Facebook | `/accounts/facebook/start`, `/complete`, `/page` | A Page token. OAuth with state and PKCE; a user with several Pages chooses one |
| Instagram | `/accounts/instagram/start`, `/complete`, `/select` | The linked Page's token; the target is the Instagram account |
| YouTube | `/accounts/youtube/start`, `/complete` | The channel's refresh token |
| X | `/accounts/x/start`, `/complete` | The refresh token. X rotates it on every use and the old one dies, so each call runs under a lease on the account row and saves the new token |
| LinkedIn | `/accounts/linkedin/start`, `/complete`, `/select` | The member's refresh token; the target is a Page the member administers |
| TikTok | `/accounts/tiktok/start`, `/complete` | The refresh token |

Tokens live only in the vault and are never returned or logged. `start?ownApp=true` connects through the tenant's own app.

### Bring your own app

A tenant registers its own client id and secret for YouTube, X, LinkedIn or TikTok (`PUT /apps/{network}`; the secret is
write-only: never returned, logged or audited). `GET /apps` shows the client id only. The account remembers that it was
connected through that app, and every later call for it uses the tenant's app. The client id cannot be changed, and the
app cannot be removed, while accounts are connected through it. The tenant answers for its own app's review and the
network's terms, and adds this platform's callback pages as redirect addresses. Facebook and Instagram are not wired for this.

## What stays unverified

- Every network's endpoints, scopes, limits, quota costs and review rules (the README lists them per network).
- That YouTube keeps an unaudited project's uploads private, and what it reports then.
- The 280-unit X counting rule, X's price and what it bills on a failed call.
- LinkedIn's revoke endpoint (known from a community answer) and whether it gives a refresh token to the app.
- Real databases for the migrations, a real event bus delivering to the handler, and two replicas on one database.
- A post left `Posting` by a crash is not retried automatically: a person checks the network first.
- Comments are third parties' personal data. Whether keeping them is lawful for the operator needs a decision from the
  operator's legal side.
