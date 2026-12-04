---
title: "Acting as another member (impersonation)"
description: How the platform lets an admin work as another member for a limited time without moving rights or hiding who really acted. Covers the token, the host's checks, the audit of every write, and the client's identity switch and banner.
sidebar:
  order: 13
---

An admin can work as another member of a tenant for a limited time, to see and do what that member sees and does. The
platform makes this safe in three ways:

- **Nobody's real token is stored.** The identity service issues a short token for the impersonated member that also names the person really acting.
- **The host checks every request.** The session must still be active, blocked permissions are never held, and every write is recorded with the real actor.
- **The browser always shows it.** A banner on every page says who the app is working as, with **Return to me**.

The platform part (this page) is the contract and the host side. Sessions, the user picker, the "never higher" rule,
the audit store and its pages belong to the impersonation module (Module.Impersonation). The token exchange belongs to
the identity service.

## The token

An impersonated access token is an ordinary token of the identity service. The access token's claims are:

| Claim | Value |
| --- | --- |
| `sub` | The **impersonated** member. Their rights apply everywhere: grants, `/me`, menus, Ask-user checks |
| `tenant`, `name`, `email` | The impersonated member's |
| `act` | The person really acting, a JSON object `{"sub":"…","name":"…"}` (RFC 8693 §4.1) |
| `imp_sid` | The impersonation session |

It lasts at most 5 minutes and never outlives its session. It has no refresh token, and a token that has `act` can't be
exchanged again. `ActingClaims` (WebApi.Contracts, `Security/Acting.cs`) reads these claims.

## The host (`src/WebApi/WebApi/Security/Acting.cs`)

`ActingMiddleware` runs after authentication and tenant resolution, and before authorization. For a token that has `act`:

1. The token must name a session and an actor other than its subject; otherwise **401**.
2. The request must run in the token's own tenant; otherwise **403**.
3. The session must be active. The host asks the one loaded module that registers an `IActingSessionSource`, in a
   tenant scope of that module, the same way it finds `IUnitMembershipSource`.
   - **Fail closed:** without exactly one such module, or when it fails or is slow, every impersonated token gets **401**
     (`WWW-Authenticate: Bearer error="invalid_token"`).
   - Answers are cached for 15 seconds per session, so an ended session stops working on every replica within that time.
4. **Every write** (any method but GET, HEAD and OPTIONS) is recorded through `IActingSessionSource.RecordWriteAsync`
   after it runs, whatever its outcome. The record holds:
   - tenant, session, actor and target;
   - method and path (never the query string);
   - the matched endpoint, the status code (500 when it threw), the trace id and the time.

   This covers every module without any change to them. A write that can't be recorded is logged as an error.

Requests without `act` pass through untouched.

### Blocked permissions

While acting, `IAccessScopes` answers "no" for these permissions, everywhere (endpoint `RequirePermission`, module code,
`PermissionsAsync` and so `/me`):

- every **platform permission** (`platform.modules.manage`, `platform.tenants.manage`, `access.grants.manage`,
  `platform.impersonate`), even when it's held as a grant;
- every **`impersonation.*`** permission, so there is no impersonating while impersonating;
- module permissions declared with **`BlockedWhileActing = true`**:

```csharp
Permissions = [new("payroll.export", "Export salaries") { BlockedWhileActing = true }],
```

Passwords and MFA are safe by design: they live on the identity service's own pages behind its login cookie, which stays
the signed-in person's own.

### For module authors

- `IAccessScopes.UserId` is the impersonated member, so rights checks need no change.
- `IAccessScopes.ActorId` (null when not acting) and `IsActing` give the real actor. Record both on writes whose history
  is shown to people ("Mona, by Ahmed").
- `ActorId` is a default interface member, so existing fakes of `IAccessScopes` still compile.
- `platform.impersonate` is held by platform admins through their role. It lets them start a session in any tenant
  (the module checks it). Tenant admins need the module's own tenant permission.

## The client (`src/apps/blazor/ModularBlazor.BlzWebClient/Auth/Acting`)

`IIdentitySwitch` (ModularBlazor.Abstractions, `Auth/IIdentitySwitch.cs`) is the host's. The module creates a session on
its API, then calls `StartAsync(sessionId)`. A platform admin's own token has no tenant: the module then calls
`StartAsync(sessionId, tenant)`, and the switch sends that tenant as `X-Tenant` on every ticket and on the end, and keeps
it with the session id for a reload. The switch then:

1. asks the module for a one-time ticket: `POST api/impersonation/sessions/{id}/ticket`, answered
   `{"ticket","sessionExpiresAt"}`, always with the person's **own** token (client `WebApi.Acting`);
2. exchanges it at the identity service's `connect/token` with these form fields:
   - `grant_type=urn:ietf:params:oauth:grant-type:token-exchange`;
   - `subject_token` = the person's own access token;
   - `impersonation_ticket` = the ticket;
   - `scope=api`;
3. keeps the new token **in memory only**, renews it 30 seconds before it expires with a new ticket, and keeps only the
   **session id** in `sessionStorage`, so a reload resumes while the server says the session is active.

The OIDC library's service stays registered as itself, for sign-in and the person's own token. The app's
`AuthenticationStateProvider` and `IAccessTokenProvider` become the acting ones. So while acting:

- every `WebApi` and `Identity` request, and the live hub, carries the impersonated token;
- the authentication state, `ICurrentUserService`, permissions and menus are the impersonated member's;
- the live channel reconnects as them.

If renewing fails (session ended, expired or refused), acting stops and that one request fails. It never goes out with
the person's own token instead.

**The token follows the switch at once** (Platform #91). The "WebApi" and "Identity" HTTP clients use
`Auth/AccessTokenHandler`, which asks `IAccessTokenProvider` on every request, so the first call after the switch is
already made as the member (and the first call after **Return to me** as the person again). The framework's handler
cached a token for up to 2 minutes, so menus and other calls briefly went out with the admin's own token.

`ReturnAsync` ("Return to me") forgets the token, ends the session (`POST …/sessions/{id}/end`) and switches back.
Signing out stops acting. `LastEnd` says why acting last stopped: `Returned`, `Expired`, `Ended` (elsewhere, or refused
on renewal) or `SignedOut`.

The **banner** (`Components/ActingBanner.razor`, in `App.razor`) belongs to the host, so it stays when the module is
unloaded. It's an amber strip along the bottom of every page that can't be closed. It shows the member's name and email
and the time left, with **Return to me** (44 px), and has Arabic texts and logical CSS for RTL. It never covers the
layout: it sets `--blz-acting-inset` to its real height (`js/acting-inset.js`, a ResizeObserver; 64 px and 96 px are
the fallbacks), and Layouts.Default takes that inset off the shell's height and its fixed mobile drawer and context
sheet. It is cleared on return.

## The identity service (Platform #88)

- **The ticket.** A client `webapi-impersonation` exists only when the identity service's
  `Identity:ImpersonationClient:ClientSecret` is set; only it may ask `POST /api/service/impersonation/tickets` (scope
  `identity.impersonate`). Tickets are one-time and stored as a SHA-256 hash in `AspNetUserTokens` (no migration).
- **The exchange.** `blazor-client` may use the token exchange grant, but only with a valid ticket. The exchange checks
  that both accounts are unlocked, that the member is an Active member of the tenant, and that the member has no platform
  role: **a platform admin can never be the target**. Exchanging a token that already has `act` (chaining) is refused.
- **The result.** The new access token carries `act` and `imp_sid`, lasts at most 5 minutes, never outlives the session,
  and has no refresh token. A token with `act` cannot use the membership admin API. It can still read member names
  and search members ([user names](/backend/user-names/), the user picker): those two read-only routes need only a
  signed-in token, the membership check is the acted-as member's, and the search never returns email addresses
  (Platform #105).
- The refusal codes are listed in the identity service's README.

## Who really acted, in the modules' history

The host's write audit covers every module. Two modules also name the real person in their own records (P5):

- **Content** (Content #25): post and content history entries get `ActedBy`, shown as "mona (by ahmed)" on the post page
  and the content item page. Commands still run as the member, with the member's rights.
- **Elsa** (Module.Elsa #22): an [Ask user](/backend/decision-tasks/) answer records `AnsweredByActor`.

## The module
and the time left, with **Return to me** (44 px), and has Arabic texts and logical CSS for RTL. When the time runs out it
stops acting itself, even if no request asks for a token. When acting stops without the person choosing it (`Expired`
or `Ended`), a notice says why until they close it or a minute passes. MudTail's toasts move above the strip.

Sessions, the "who may act as whom" rules, the picker, the audit pages and the notice to the member are in the
[Impersonation module](/modules/impersonation/). Exactly one such module must be loaded: without it, or with two, every
acting token gets 401.

All the parts are merged: P1 (contract, host, client: Platform #87), P2 (identity service: #88), P3 and P4 (the module:
Module.Impersonation #1, #3, #4), P5 (history in Content and Elsa) and the P6 fixes (#91). They need Platform
**1.0.0-preview.12**.
