---
title: Impersonation
description: The Impersonation runtime module. An admin acts as another member for a limited time, under the "never higher" rule, with a reason, an audit of every write and a notice to the member afterwards.
---

> **Status: implemented** in the repository
> [`ModularBlazor.Module.Impersonation`](https://github.com/soft-square-net/ModularBlazor.Module.Impersonation):
> the module (P3, PR #1), the sessions list, audit log, CSV export and settings page (P4, PR #3), and the phone-width
> fix for the tables in Arabic (PR #4). It needs Platform **1.0.0-preview.12**. Checked in a browser with the module's
> playground (P6).

An admin can **act as another member** for a limited time, to see and do exactly what that member sees and does: to
check a problem a member reports, or to try a role's rights. The platform owns the parts that must hold whether or not
this module is loaded. They are described in [Acting as another member](/backend/impersonation/):

- the token, issued by the identity service;
- the host's check of every request, and the audit of every write;
- the client's identity switch, and the amber banner with **Return to me**.

This module owns the sessions, the "who may act as whom" rules, the picker, the audit rows, the pages and the member's
notice.

## How a session goes

```mermaid
sequenceDiagram
    participant A as Admin (browser)
    participant M as Impersonation module
    participant I as Identity service
    participant H as WebApi host
    A->>M: Act as… : member, reason, length (POST sessions)
    M-->>A: session
    A->>M: POST sessions/{id}/ticket (own token)
    M->>I: ticket (checks the rules again)
    A->>I: token exchange: own token + ticket
    I-->>A: 5-minute token as the member, with act
    A->>H: requests as the member
    H->>M: is the session still active? (cached 15 s)
    H->>M: record each write (audit)
    A->>M: Return to me (POST sessions/{id}/end)
    M-->>A: the member gets a notice in My work
```

1. **Pick.** The admin opens **Act as…** (`/impersonation`), chooses a member, gives a **reason** (required) and a length.
2. **Start.** The module checks the rules and writes the session.
3. **Switch.** The client asks for a one-time ticket and exchanges it, with the admin's own token, for a token as the
   member. It does this again about every 5 minutes, and the rules are checked again each time.
4. **Act.** The host checks every request against the session and records every write.
5. **End.** The session ends when the admin chooses **Return to me**, when a manager ends it, when a renewal finds that
   the rules no longer hold, or when its time runs out (checked every minute). The member then gets a **notice** in
   [My work](/backend/my-work/): who acted as them, when, why, how it ended and how many writes were made. It stays open
   until they read it.

## The rules

- **Who may act.** Holders of `impersonation.use` in the tenant, or of the platform permission `platform.impersonate`
  (a platform admin holds it in every tenant). Never while already acting: no chaining.
- **Never higher.** A tenant actor must hold **every permission the member holds now**, in a scope that covers the
  member's (a tenant-wide grant covers every scope). Shift grants count while their shift runs. A platform admin is not
  held to this rule; their only limit is that the member has no platform role.
- **Protected members.** Nobody acts as a member who holds any `impersonation.*` permission or `access.grants.manage`.
- **Accounts.** Neither account may be locked, the member must be an Active member of the tenant, and the tenant's MFA
  rule applies to the admin's own sign-in.
- **Length.** The tenant has a usual length (30 minutes by default) and a longest one (60 minutes by default); the hard
  cap is 60 minutes. One session per admin at a time: starting a new one ends the old one.
- **Blocked while acting** (by the host): every platform permission, every `impersonation.*` permission (so acting never
  starts, renews or manages a session, or reads the audit), and whatever a module declares `BlockedWhileActing`.

## Pages

| Page | In the menu for | What it does |
| --- | --- | --- |
| **Act as…** `/impersonation` | `impersonation.use`, `platform.impersonate` | The picker: each member with the rules' answer and their permissions. Resume or end your own session |
| **Sessions** `/impersonation/sessions` | `impersonation.audit.read`, `impersonation.manage` | Every session, by person, state and day, with its number of writes. End one, or all of them (manage) |
| **Audit log** `/impersonation/audit` | the same | Every write made while acting, by session, person, route, method and day. **Export CSV** |
| **Settings** `/impersonation/settings` | `impersonation.manage`, `platform.tenants.manage` | The usual and the longest length |
| The notice `/impersonation/notices/{id}` | from My work | For the member who was acted as |

All pages are in English and Arabic. The tables stay inside their scroll box at phone width in Arabic.

## Permissions

| Permission | Lets you |
| --- | --- |
| `impersonation.use` | Act as a member, within the rules; read the tenant's limits |
| `impersonation.audit.read` | Read the sessions and the audit log, and export it |
| `impersonation.manage` | Everything in `.audit.read`; end any session or all of them; change the settings |
| `platform.impersonate` (platform) | Act in any tenant, as a platform admin |

## API (under `/api/impersonation`)

| Method and route | Permission | What it does |
| --- | --- | --- |
| `GET /candidates?search=` | `impersonation.use` or `platform.impersonate` | The members who hold rights now, with the rules' answer |
| `POST /sessions` `{ targetUserId, reason, minutes? }` | the same | Start a session (201) |
| `GET /sessions/current` | signed in | The caller's running sessions |
| `POST /sessions/{id}/ticket` | the session's actor | `{ ticket, sessionExpiresAt }`. Any 4xx means not active; a 403 has also ended the session |
| `POST /sessions/{id}/end` | its actor, or `impersonation.manage` | 204; 404 when already ended |
| `GET /sessions?search=&actorId=&targetUserId=&running=&from=&to=&page=&pageSize=` | `impersonation.audit.read` or `.manage` | The tenant's sessions, newest first |
| `POST /sessions/end-all` `{ actorId?, targetUserId? }` | `impersonation.manage` | End every running session (or one actor's, or one member's) and send the notices |
| `GET /audit?...` and `GET /audit/export` | `impersonation.audit.read` or `.manage` | The writes made while acting; CSV (UTF-8 with BOM, oldest first, at most 50 000 rows, `X-Audit-Truncated: true` when more matched) |
| `GET /notices/{id}`, `POST /notices/{id}/read` | the member acted as | Read the notice; mark it read (closes it in My work) |
| `GET /settings`, `PUT /settings` `{ defaultMinutes, maxMinutes, version }` | read: `.use`, `.manage`, `platform.impersonate`, `platform.tenants.manage`; change: `.manage` or `platform.tenants.manage` | The tenant's limits; 409 when stale |

Pages of results hold at most 200 rows. CSV cells a spreadsheet would run as a formula get a leading apostrophe.

## Installing

1. Upload the server part on **Host Modules** and set the host override `Impersonation:Identity:ClientSecret`, never in
   a file. Without it there are no tickets (503).
2. On the identity service, set `Identity:ImpersonationClient:ClientSecret` to the same value: the client
   `webapi-impersonation` exists only then.
3. Activate the module; its tables are created in each tenant's database.
4. Upload the client parts on **Client Modules**, the API client first.

**Load exactly one impersonation module.** The host refuses every acting token without one, and with two.

| Setting | Default | |
| --- | --- | --- |
| `Impersonation:Identity:ClientSecret` | none | Required |
| `Impersonation:Identity:ClientId` | `webapi-impersonation` | |
| `Impersonation:Identity:Authority` | the host's `Auth:Authority` | When the identity service is reached on another address |
| `Impersonation:ClockInterval` | `00:01:00` | How often expired sessions are ended and their notices sent |
| `Impersonation:MaxCandidates` | `200` | The most members the picker lists |

The module has its own Aspire playground; in Development `acme-admin@modular.local` gets `impersonation.*` and may act
as `editor@modular.local`, never the other way round.
