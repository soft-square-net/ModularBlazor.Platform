---
title: Legal pages and deletion
description: "The public privacy, terms and data-deletion pages Social hosts for app review, Meta's data-deletion and deauthorize callbacks, TikTok's removal webhook, token revocation on disconnect, and what is unverified."
sidebar:
  label: Legal pages and deletion
---

:::caution[Never exercised by a real network]
No real Meta `signed_request` was ever tested, only ones built in tests. The pages were never opened in a browser. The
wording is a draft that needs the organization's lawyer. Whether the platform resolves the tenant for an anonymous
request on the primary domain is not verified.
:::

Meta, Google, TikTok and LinkedIn want public privacy, terms and data-deletion pages before app review. Social serves them
anonymously, in Arabic (right to left, the default) and English (`?lang=en`).

| What | Route |
| --- | --- |
| Privacy policy | `GET https://{domain}/api/social/legal/privacy` |
| Terms of service | `GET https://{domain}/api/social/legal/terms` |
| Data deletion instructions and status form | `GET https://{domain}/api/social/legal/data-deletion` |
| Status of a request | `GET https://{domain}/api/social/legal/data-deletion/status?code={32 hex}` |
| Meta data-deletion callback | `POST https://{domain}/api/social/legal/meta/data-deletion` (form field `signed_request`) |
| Meta deauthorize callback | `POST https://{domain}/api/social/legal/meta/deauthorize` (form field `signed_request`) |
| TikTok webhook (`authorization.removed`) | `POST https://{domain}/api/social/legal/tiktok/webhook` (JSON body, header `TikTok-Signature`) |

`{domain}` is the organization's primary domain. The address base is `Social:Legal:BaseUrl`, else `https://{PrimaryDomain}`,
else the request's own origin. The **Settings** page lists all of them under "Addresses for the app registration", read only,
but only when the organization's details, a valid primary domain and the contact mailbox are all set.

## Whose details

The legal entity's names and primary domain come from Organization, whose reader needs a signed-in caller, so an anonymous
page cannot call it. A per-tenant public copy (`legal_snapshots`: names, domain, missing list, nothing else) is refreshed
whenever a signed-in user opens Accounts or Settings, saves Settings or connects an account. An unreadable Organization
never overwrites a good copy. **Until someone has visited once, the pages say so.**

With incomplete details, privacy and terms answer `503` with a "not ready" page listing exactly what is missing, never
blanks or invented text. The deletion page is always served, with a notice.

## Meta data deletion

The `signed_request` is checked (HMAC-SHA256 with `Social:Facebook:AppSecret`, constant time) before its payload is read. The
platform secret lives in options, not in the vault. A valid request writes a `deletion_requests` row and answers
`{"url","confirmation_code"}`. The code is 128 random bits as 32 hex digits, and the same person asking again gets the same
code. The person's id is kept only until the work is done, and audit and logs name no person. An invalid request is `400`,
no app secret is `503`, and a body that is not a small form post is `415` or `413`.

A background service (`Social:Legal:ProcessorEnabled`, `ProcessorSeconds`, `ProcessorBatch`) goes through every active
tenant, finds the platform-app Facebook and Instagram accounts connected by that Meta person, deletes the stored token from
the vault, deletes the comments and numbers read for those accounts' posts, disconnects the account and forgets the person id.
A failure keeps the request open for the next pass, and the status page says "will be tried again". Posts the newsroom made
stay.

## Meta deauthorize

When a person removes the app in Meta, Meta posts a signed request to the deauthorize URL (same check; a bad signature,
algorithm or shape is `400`, no app secret or a failing tenant is `503`). It disconnects, in every tenant, that person's
platform-app Facebook and Instagram accounts and forgets their tokens at once, with no queue. Comments and numbers stay
(that is the deletion flow), and the person id is kept so a later deletion request still finds the accounts. Repeating it,
or an unknown person, is a `200` with no change.

## TikTok removal

The `TikTok-Signature: t=..,s=..` header (HMAC-SHA256 over `t + "." + body`, keyed with the client secret) is checked before
the body is read, and a timestamp more than `Social:Legal:WebhookToleranceSeconds` (300) off is refused (TikTok documents no
tolerance). `authorization.removed` disconnects the open id's accounts in every tenant; reason 2 (the TikTok account was
deleted) also deletes the comments and numbers. The answer is `200 {}`. TikTok's pages say nothing about the response code or
retries.

## Disconnect and token revocation

Whenever an account is disconnected (an administrator, the deauthorize callback, the deletion processor, TikTok's
webhook), it is saved as disconnected first and nothing waits for the network. The token is then revoked at the network where
a documented call exists, signed by the app that issued it, and forgotten in the vault. If the call fails, a
`pending_revocations` row keeps only the vault **reference**, never the token or a person. The service retries (15
minutes, doubling, at most 24 hours apart). After 6 failed tries the token is deleted here anyway and the audit trail says it
was not revoked. A token the network calls invalid counts as revoked.

| Network | Revoke on disconnect | Inbound callback | A person's deletion request |
| --- | --- | --- | --- |
| Facebook, Instagram | none, the token is forgotten | data-deletion and deauthorize | the queue above |
| X | refresh token revoke | none (X's compliance stream is pull-based and not built) | disconnect in Accounts, by e-mail |
| LinkedIn | revoke call | none found | disconnect in Accounts, by e-mail |
| TikTok | revoke call | `authorization.removed` webhook | via the webhook |
| YouTube (Google) | revoke call | none | disconnect in Accounts, by e-mail |
| Telegram | none: no API call revokes a bot token (BotFather, by hand) | none | disconnect deletes the token here |

## Limits

- Accounts connected before the person id was stored cannot be matched: reconnect them.
- A tenant's own app is not touched by the platform app's callbacks (a tenant's own TikTok app would need its own webhook secret; not built).
- For X, LinkedIn, YouTube and Telegram nothing reaches Social when a person removes the app on the network, and nothing
  deletes a person's comments on request except for Meta and TikTok account deletion.
- None of the four revoke endpoints was called against a live network. The tenant directory and processor were never run
  against a real tenant directory, and the migrations were not run on real databases.
