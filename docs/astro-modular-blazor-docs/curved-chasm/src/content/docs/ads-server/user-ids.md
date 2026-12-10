---
title: User IDs and reader sign-up (G2.5)
description: SharedID, ID5 and UID2 user ID modules for bidders, the consent rules they run under, and the newsletter sign-up that lets a reader's email become a UID2 token.
sidebar:
  order: 6
---

A **user ID** lets bidders recognise a reader without a login, which usually raises bids. Three providers are
supported. **All are off by default**, and none runs before the reader consents.

:::note[Added in G2.5, partly open]
- The Ads Server's user ID settings are in an **open pull request** (`feat/g25-h3`).
- MudTail's reading of `prebid.userIds` (SharedID, ID5, UID2) is merged (Platform PR #165), but into the stacked
  branch `feat/g25-h2-mudtail`, **not yet into the Platform's `main`**.
- MudTail's UID2 from the reader's sign-up (`prebid.uid2`) **is** on `main`.
- The newsletter sign-up pages (Module.Site) and the [Audience service](/modules/audience/) are merged. Audience sends
  its confirmation mail through the platform's [`ITransactionalMail`](/backend/mail/#one-message-to-one-address-itransactionalmail).

See [Open point](#open-point-two-uid2-settings) below before you turn UID2 on.
:::

## The providers

| Provider | Name in the settings | What it is | Parameters | Third parties |
| --- | --- | --- | --- | --- |
| **SharedID** | `sharedid` | Prebid's first-party random id (a cookie and local storage). No account with anyone | none | none |
| **ID5** | `id5` | A probabilistic id from ID5 | `partner`: your ID5 partner number | ID5 |
| **UID2** | `uid2` | Unified ID 2.0 (The Trade Desk): an opaque token made from a reader's **hashed email** | `serverPublicKey`, `subscriptionId`: the UID2 operator's client-side values (the key is public) | The UID2 operator |

Name every provider you turn on in the site's **privacy policy**.

## Turn them on

On **Ads** → **Header bidding** → **User IDs**, tick a provider and fill its parameters:

- **SharedID (first-party, no account with anyone)**;
- **ID5**, with the **ID5 partner number**;
- **UID2 (needs the reader sign-up; leave off until it exists)**, with the **UID2 server public key** and the
  **UID2 subscription id**.

Parameters are public strings of `A-Z a-z 0-9 + / = _ . : -`, at most 200 characters; an enabled provider needs all of
its parameters. The page config then lists only the enabled ones:

```json
"userIds": [ { "name": "sharedid", "params": {} }, { "name": "id5", "params": { "partner": "1234" } } ]
```

## The consent rules

The browser runs a provider **only after the reader's TCF consent**:

- consent to **storage** (TCF purpose 1), **and**
- consent to **the provider's vendor**.

Prebid's `tcfControl` module enforces this per module. Without consent nothing is loaded or stored. When the consent
tool says GDPR does not apply, the modules run. IDs are kept in a cookie or local storage for **at most 30 days**.
Prebid only starts the modules that are configured, so no other ID source reaches a bidder. **No ID is ever made from
an account, and a raw email is never sent.**

## UID2 from the reader's newsletter sign-up

UID2 needs an email. The only email used is one a reader gives, with a **separate consent**, when signing up for the
newsletter. Three parts work together:

```mermaid
sequenceDiagram
  participant R as Reader's browser
  participant S as Module.Site (/newsletter)
  participant A as Audience service
  participant P as Prebid (uid2IdSystem)
  participant O as UID2 operator
  R->>S: sign-up form: newsletter ☐, ad ID ☐ (two boxes, neither ticked)
  R->>R: hash the email (SHA-256, base64), keep it as "pending"
  S->>A: POST /_audience/subscribe (forwarded)
  A-->>R: confirmation mail
  R->>S: /newsletter/confirm: press the button
  S->>A: GET /_audience/confirm (forwarded)
  A-->>R: confirmed, ad ID consent granted
  R->>R: the record becomes "active"
  R->>P: on a later page: the hash (only if active + TCF personalised)
  P->>O: token request with the hash
  O-->>P: UID2 token (bidders see the token, not the email)
```

1. **The sign-up form** (`/newsletter` on the site) has two separate boxes, **neither ticked**: the newsletter, and
   (only after the first is ticked) the use of the email as an anonymous ad ID (UID2). The texts come from the Audience
   service, so the reader agrees to exactly what the service records.
2. **In the browser**, when the ad ID box is ticked, the page keeps a record in `localStorage`
   (`mudtail.audience.v1`): the base64 SHA-256 of the normalised email, as `pending`. The hash is made in the browser
   and **sent to no server of ours**.
3. **The confirmation mail** links to `/newsletter/confirm`. Confirming is **a button, not the page load**, so a mail
   scanner that opens links confirms nobody. When it succeeds with the ad ID consent **on the same browser**, the record
   becomes `active`. A confirmation opened on another device finds no pending record and makes no ad ID.
4. **MudTail's ads plugin** only reads the record. Prebid's `uid2IdSystem` gets the hash (its token kept under
   `mudtail_uid2`) **only when**:
   - the record is `active`,
   - the page config has the UID2 settings, and
   - the TCF decision is **personalised** (or there is no GDPR or CMP).

   Otherwise no ID is configured, and a token from an earlier visit is deleted. No auction waits for the ID.
5. **Opting out:** every mail's footer links to `/newsletter/unsubscribe` (stop the newsletter and the ad ID) and
   `/newsletter/ad-id` (stop only the ad ID). Both delete the record and any stored token, and link to the UID2
   operator's opt-out page when `Site:Audience:Uid2OptOutUrl` is set.

### What you set up

| Where | Setting |
| --- | --- |
| Audience service (`ModularBlazor.Module.Audience`) | Installed for the tenant; `Audience:TokenKey` (a secret of 32+ random characters) and the mail links (`Audience:SiteBaseUrl`) |
| Module.Site | `Site:Audience:Enabled=true` (off by default), `Site:Audience:Uid2OptOutUrl` |
| UID2 | An account with a UID2 operator, for the server public key and subscription id |
| Ads Server | The UID2 provider on the Header bidding tab |

:::danger[Keep it off until the wording is approved]
The consent wording in the Audience service is a **draft**. It has not been reviewed by a lawyer or approved by the
data controller (EU/UK GDPR, Saudi PDPL, privacy policy, retention). Keep `Site:Audience:Enabled` off, and UID2 off,
until it is.
:::

### What is stored where

| Place | Holds |
| --- | --- |
| Audience service (tenant database) | The email, its status and language, and the consent records (wording version, granted and withdrawn times). No IP address, user agent or device data. **No hash of the email** |
| Reader's browser | The sign-up record (`mudtail.audience.v1`) with the hash, and the UID2 token (`mudtail_uid2`) |
| Bidders | The UID2 token only, never the email or its hash |

## Open point: two UID2 settings

Two changes describe the UID2 settings in the page config differently:

- the Ads Server's open H3 change sends UID2 as an entry of **`prebid.userIds`** (`{ "name": "uid2", "params": { … } }`);
- MudTail's merged sign-up wiring reads a separate **`prebid.uid2`** block (`{ serverPublicKey, subscriptionId, baseUrl? }`)
  together with the reader's record.

Until the two are reconciled, turning UID2 on in the Ads Server does not start MudTail's sign-up path. SharedID and ID5
are not affected.

A second fix is open: MudTail passes `prebid.uid2.baseUrl` to Prebid as `params.baseUrl`, but `uid2IdSystem` reads
`params.uid2ApiBase`, so every request goes to the default operator (`https://prod.uidapi.com`) whatever the setting says.
Platform PR #168 (`fix/mudtail-uid2-api-base`) passes `uid2ApiBase`. Until it is merged a regional operator or EUID
cannot be used.

:::caution[Not verified]
No real ID5 partner number, UID2 operator or real UID2 token has been tried. The tests cover the settings, the page
config, the consent gate and the browser record, with fakes.
:::
