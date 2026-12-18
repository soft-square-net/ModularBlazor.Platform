# WebApi.Identity.Server

The identity service of the WebApi platform: **OpenIddict** (authorization server) and **ASP.NET Core Identity**
(accounts). It runs as its own process with its own database, never as a runtime module. It implements step 1 of the
auth design (`docs/.../backend/auth-design.md`).

It owns global accounts, tenant memberships, the tenant security policy and token issuing. It doesn't own
permissions or grants: the WebApi host looks those up on the server.

## Endpoints and values for resource servers

| What | Value in the Hybird lab |
| --- | --- |
| Issuer (`iss`) | `http://localhost:5090/` (config `Identity:Issuer`; the trailing slash is part of it) |
| Audience (`aud`) | `modular-webapi` |
| Discovery | `http://localhost:5090/.well-known/openid-configuration` |
| JWKS | `http://localhost:5090/.well-known/jwks` |
| Authorize / token | `/connect/authorize`, `/connect/token` |
| Userinfo / end session / revoke | `/connect/userinfo`, `/connect/endsession`, `/connect/revoke` |

Access tokens are signed JWTs (RS256, `typ: at+jwt`) and are **not encrypted**. A resource server validates them with
`JwtBearer`, with `Authority = http://localhost:5090/`, `Audience = modular-webapi`, and `RequireHttpsMetadata = false`
in the lab. It maps the claims below without the inbound claim-type mapping (`MapInboundClaims = false`). Access
tokens last 10 minutes (`Identity:AccessTokenLifetime`). Refresh tokens last 14 days and rotate on every use.

## Clients

| Client | Type | Flows | Scopes |
| --- | --- | --- | --- |
| `blazor-client` | public | Authorization Code + **PKCE (required)**, refresh token, token exchange ([impersonation](#impersonation)) | `openid profile email offline_access api` |
| `elsa-workflows` | confidential | client credentials | `api` |
| `webapi-identity-admin` | confidential | client credentials | `identity.admin` (alone) |
| `webapi-impersonation` | confidential | client credentials | `identity.impersonate` (alone; tickets only) |

The seeder registers the clients (create or update) at every start. The `blazor-client` redirect URIs are in
`appsettings.json` (`Identity:BlazorClient`), for the Blazor client on `https://localhost:5001`. The
`elsa-workflows` secret is in `appsettings.Development.json`. Outside Development it must come from a secret store,
and the client isn't registered while the secret is missing.

Asking for the `api` scope (or any scope) gives a token whose audience is `modular-webapi`. The one exception is
`identity.admin`: it must be asked for alone, and its token's audience is `modular-identity`, so the WebApi never
accepts it and this service accepts it only on the service admin API (below). The `webapi-identity-admin` secret is in
`appsettings.Development.json` (`Identity:AdminClient`); elsewhere a secret store, and the client is not registered
while it is missing.

### Further service clients (`Identity:ServiceClients`)

Each connector or service that calls the WebApi gets a client of its own, so that none signs in as `elsa-workflows`
and holds its rights. List them here; each is confidential, client credentials, scope `api`:

| Key (environment variable) | What it is |
| --- | --- |
| `Identity:ServiceClients:0:ClientId` (`Identity__ServiceClients__0__ClientId`) | The client id: 3 to 64 lower-case letters, digits, `.`, `_`, `-` |
| `…:0:ClientSecret` | From a secret store. Without one the entry is not registered |
| `…:0:DisplayName` | Optional |

- Registering a client grants it **nothing**. Its rights are the grants a tenant gives it (`userId` = the client id)
  and what a module's settings trust it with (for example `Organization:ServiceClients`). Like any signed-in service,
  it can still call, in any tenant it names, the routes that ask only for a signed-in caller.
- The service doesn't start when an entry names a built-in client, repeats an id, or has an id that isn't a client id.
- An entry with the id of a client made in the admin UI is left alone (an error in the log).
- Removing an entry doesn't delete the client, and the admin UI can't delete a configured one. To retire it, first
  take away its grants and trust: that removes its rights. Then give the entry a new random secret that nothing else
  holds. After a rotation in the admin UI the configured value no longer replaces the secret
  ([below](#secret-rotation-of-the-built-in-clients)): rotate it there instead.
- Without this list, a deployment can create the same kind of client in the admin UI
  ([Platform admin API](#platform-admin-api): `client_credentials`, scope `api`).

These are the **built-in** clients (property `managed_by` = `config`). Extra clients can be created in the admin UI
(`managed_by` = `ui`, see [Platform admin API](#platform-admin-api)); the seeder never touches those.

### Rotating a built-in client's secret

`Auth/RotatingApplicationManager.cs` replaces OpenIddict's application manager so that a confidential client can have
a second, **next** secret (stored hashed in the application's properties) during a rotation:

1. The admin UI starts a rotation: a new secret is made and shown once. Both secrets are accepted.
2. The admin puts the new secret in the secret store (for `elsa-workflows`: `Identity:ElsaClient:ClientSecret` of this
   service and of the WebApi; for a listed service client: its `Identity:ServiceClients:{n}:ClientSecret` here and the
   connector's own secret setting) and restarts the client. The first token issued with the new secret records
   `next_secret_used`.
3. The admin completes the rotation (allowed only once the new secret was used): it becomes the secret and the old
   one stops working. Cancelling drops the new one instead.

The seeder agrees with a rotation at start: a configured secret that is the current one keeps its hash; one that is
the next one is promoted (the rotation completes); a configured secret older than a completed rotation
(`secret_rotated`) is ignored with a warning (update the secret store); any other configured secret replaces the
stored one, as before.

## Claims

User tokens carry only these claims:

| Claim | Meaning |
| --- | --- |
| `sub` | Global user id (the same in every tenant) |
| `tenant` | The one tenant this token is for. It's missing only in a *platform token* (see below) |
| `role` | **Platform roles only** (`platform-admin`). Tenant roles stay memberships |
| `name` | The tenant profile's display name if there is one, else the account's |
| `email` | The account email |
| `amr` | How the user signed in, always a JSON array (`["pwd"]`, or with `"mfa"`) |
| `act`, `imp_sid` | Only in an impersonated token: the person really acting (`{"sub","name"}`) and the session ([Impersonation](#impersonation)) |

They never carry permissions, presses, categories or shifts. OpenIddict adds its own technical claims (`client_id`,
`scope`, `jti`, `oi_*`); ignore them.

Client-credentials tokens have `sub` = `client_id` (such as `elsa-workflows`), a `name`, and no `tenant`. The service
sends `X-Tenant` on every call and the host checks it.

## Flows

### Sign in for a tenant (Code + PKCE)

```
GET /connect/authorize?client_id=blazor-client&response_type=code&redirect_uri=…&scope=openid profile email offline_access api
    &code_challenge=…&code_challenge_method=S256&state=…&tenant=acme
```

1. If there's no identity-service session (cookie `modular.identity`), the user goes to `/Account/Login` and back.
2. The tenant comes from the **`tenant` parameter**, else from a **`login_hint` of the form `tenant:acme`**.
   - If neither is given, a single active membership picks itself.
   - With several, the user goes to the **tenant picker** `/Account/SelectTenant`.
   - With none, only a user with a platform role gets a token, a *platform token* without `tenant`.
   - A user with a platform role and any membership always goes to the picker, which also offers **Platform** (a
     platform token). Otherwise a platform admin who joined one tenant could never get back to the platform pages.
   - `tenant=~platform` asks for a platform token directly (refused without a platform role).
   - Silent requests (`prompt=none`) never show the picker: one membership picks itself, several get
     `interaction_required`.
3. Issuing checks:
   - The account may sign in and isn't locked out.
   - The membership exists and is **Active**.
   - The tenant's security policy holds (see below).

   A failed check is an OAuth error at the redirect URI, e.g. `error=access_denied&error_description=The account is
   not a member of tenant 'initech'.`
4. Each sign-in creates an OpenIddict authorization bound to that tenant. The code and refresh tokens belong to it.

### Refresh

`grant_type=refresh_token` checks everything again: account, lockout, membership status and tenant policy. If any
check fails, the result is `invalid_grant` with a description.

### Switching tenant

Run the authorize request again with the other tenant and `prompt=none`, e.g. `&tenant=globex&prompt=none`. The
identity-service session is still there, so the user doesn't enter a password again, and the app gets a new code and
token pair for `globex`. Refresh tokens stay bound to their tenant.

### Sign out

`/connect/endsession`, with `post_logout_redirect_uri` set to a registered URI, ends the identity-service session and
redirects. `/Account/Logout` does the same for someone using the service directly.

## Tenant security policy

The identity service keeps its own `identity.Tenants` row per tenant: a display name for the picker and the policy.
The ids must match the WebApi tenant directory (`acme`, `globex`).

- `RequireMfa`: a token for this tenant is only issued when the account has MFA enabled **and** this sign-in used it
  (`amr` contains `mfa`). Otherwise issuing (and refreshing) is refused, with
  `error=access_denied` and `error_description=mfa_required: Tenant 'globex' requires multi-factor authentication …`.
- At `/connect/authorize` such a refusal is something the person can fix: without two-step sign-in they are sent to
  `/Account/TwoFactor` to set it up, and without `amr: mfa` they sign in again. A silent request (`prompt=none`) and a
  token refresh are refused.
- A platform admin sets it with `PUT /api/admin/tenants/{tenant}` and the body `{"displayName":"…","requireMfa":true}`.

## Two-step sign-in and signed-in devices

These are pages of this service, on its own sign-in cookie, so they are always the person's own.

- `/Account/TwoFactor`: an authenticator app (TOTP). Turning it on needs the password and a code from the app, and shows
  10 one-time recovery codes. New codes and turning it off need the password.
- A sign-in with it on asks for a code (or a recovery code) after the password; the tokens then carry `amr: mfa`. Wrong
  codes count towards the lockout. A set-password link does not sign such an account in.
- Lost the app and the codes: a platform admin resets it (`POST /api/service/platform/accounts/{userId}/reset-two-factor`).
- `/Account/Sessions`: the person's live sign-ins, one per browser, in every tenant; end one, or all the others.
- Not built: passkeys / security keys (WebAuthn), and "remember this browser" (every new sign-in asks for a code).

## Membership admin API

Call it with a bearer token from this service (audience `modular-webapi`). Allowed callers:
- the **`platform-admin`** role, for any tenant;
- an **active `tenant-admin` membership**, with a token issued for that same tenant.

A tenant admin sees only that tenant's members, never the user's other tenants.

| Method and path | What it does |
| --- | --- |
| `GET /api/admin/tenants/{tenant}/members` | Lists the members (status, role, invited by, dates) |
| `POST /api/admin/tenants/{tenant}/members` `{"email","role?","displayName?"}` | Invites a member (status `Invited`). An unknown email gets a new account without a password, and the answer carries its `setPasswordLink` `{"url","expiresAt"}`. The user accepts on `/Account/Invitations` |
| `POST …/members/{userId}/set-password-link` | A fresh set-password link for a member whose account has no password; earlier links stop working. A tenant admin gets one only for an account of this tenant alone (see below) |
| `POST …/members/{userId}/suspend` | Sets `Suspended` and **revokes that tenant's refresh tokens and codes** |
| `POST …/members/{userId}/activate` | Sets a suspended member back to `Active` (an invited user has to accept) |
| `DELETE …/members/{userId}` | Removes the membership and the tenant profile, and **revokes that tenant's refresh tokens and codes** |
| `PUT …/members/{userId}` `{"displayName?","jobTitle?"}` | A member's name and job title in this tenant (`null` leaves a value, `""` clears it). The account itself stays the user's |
| `GET`, `PUT …/profile-policy` `{"allowSelfNameEdit"}` | Whether members may change their own names (on by default); see [My account](#my-account) |
| `PUT /api/admin/tenants/{tenant}` | Sets the tenant display name and `RequireMfa` (platform admin only) |

Revocation works through the tenant-bound authorizations: OpenIddict refuses every refresh token of a revoked
authorization. Access tokens already issued stay valid until they expire (at most 10 minutes). The WebApi host's
per-request membership check closes that gap.

### Set-password links

An invited account that is new has no password, so its user could not sign in. The invitation's answer carries a
one-time link to **`/Account/SetPassword`** (`Admin/SetPasswordLinks.cs`, `Pages/Account/SetPassword.cshtml`). With a
mail server (see **Email** below) the link is also emailed (`emailQueued: true`); without one the admin passes it on.
Administration → Members shows it with a copy button after **Invite**, and its row action **New set-password link**
issues (and emails) another. On the page the user chooses a password (English or Arabic, RTL), is signed in and
lands on `/Account/Invitations`.

- The token is ASP.NET Identity's password-reset token from its own provider (`SetPassword`), valid for
  `Identity:SetPasswordLinkLifetime` (default 3 days). It holds the account's security stamp, so it works once:
  setting the password changes the stamp, and so does issuing a newer link.
- A link is only for an account that **never set a password** (409 `has_password`), and the page never replaces one.
- Whoever sets the password owns the account and every invitation on it. So a **tenant admin** gets a link only for an
  account that belongs to no other tenant and holds no platform role (409 `other_tenants` / `platform_role`); a
  platform admin gets one for any account without a password.
- The link starts with `Identity:Issuer` (the service's public URL), else the request's own URL.
- The page sends `Referrer-Policy: no-referrer` and `Cache-Control: no-store`, since the token is in its URL.

### Email

The service emails invitations and password links when a mail server is configured (`Mail/`, the SMTP sender in
`src/WebApi/WebApi.Mail`): `ConnectionStrings:mail` (`smtp://host:port`, which the Aspire lab sets to its Mailpit inbox)
or `Mail:Host`/`Mail:Port`, plus `Mail:FromAddress` (required), `Mail:FromName`, `Mail:UserName`/`Mail:Password` (a
secret) and `Mail:Security` (`Auto`, `None`, `StartTls`, `SslOnConnect`). Without a host and a from-address mail is off:
nothing is queued, `emailQueued` is false and the sign-in page shows no "Forgot your password?" link.

| Email | When |
| --- | --- |
| Set-password link | An invitation that creates an account, and every fresh link an admin issues |
| Invitation | An existing account invited into one more tenant: sign in and accept on `/Account/Invitations` |
| Reset password | "Forgot your password?" on the sign-in page (`/Account/ForgotPassword`) |

- Messages are written to the **outbox** (`identity."MailOutbox"`) in the same save as the change, and
  `MailOutboxSender` sends them every few seconds with retries (30 s doubling to an hour, given up after 10 attempts).
  Replicas share the outbox (`FOR UPDATE SKIP LOCKED`). The bodies hold one-time links, so they are cleared once a
  message is sent or given up; the short record (to, subject, kind, when, last error) is deleted after 30 days.
- The language is the request's (Arabic by default, right to left), the look is inline-styled HTML with a plain-text copy.
- **Forgot password**: the answer is the same whether or not the address has an account, and one message per address
  goes out every two minutes at most. The link (`/Account/SetPassword?reset=true`) carries a token of its own provider
  (`ForgotPassword`, `Identity:ForgotPasswordLinkLifetime`, default 1 hour) and may replace a password, since it only
  ever goes to the account's own address. Asking for one signs no one out; setting the password ends it (and every
  earlier one) and marks the address confirmed.

## My account

The self-service API behind the app's **My account** page (`/account` in the Blazor host). It takes a user's token
for the WebApi (audience `modular-webapi`); the user is always the token's `sub`.

| Method and path | What it does |
| --- | --- |
| `GET /api/account/me` | `{userId, email, displayName, language, avatarVersion}` |
| `PUT /api/account/me` `{"displayName?","language?"}` | The account's name and language (`ar`, `en`: `Localization:Cultures`). `null` leaves a value |
| `GET /api/account/me/tenants/{tenant}` | `{tenant, tenantName, displayName, effectiveName, jobTitle, phoneNumber, sharePhone, canEditName}` |
| `PUT /api/account/me/tenants/{tenant}` `{"displayName?","phoneNumber?","sharePhone?"}` | The name used in this tenant and the phone number. `null` leaves a value, `""` clears it |
| `GET`, `PUT`, `DELETE /api/account/me/avatar` | The account's picture. `PUT` takes the picture as the body (JPEG, PNG or WebP, at most 2 MB) |
| `GET /api/tenants/{tenant}/avatars/{userId}?v=` | A joined member's picture, for the tenant's active members (token for that tenant) |

- A tenant's routes need a token for **that** tenant and an `Active` membership.
- `GET` also says `isTenantAdmin`. Tenant roles are not in the token, so the host asks this to link **Members** for a
  tenant admin; the admin API still checks every call.
- **While acting as another member** ([impersonation](#impersonation)) reads work, every write is refused (403), and a
  phone number the member doesn't share is hidden.
- **Phone:** per tenant, private unless the member shares it. A shared one is in the member list of the membership and
  service admin APIs (`phone`). No list for ordinary members shows it yet.
- **Picture:** one per account, in this service's database. It is cut to the middle square, at most 256 pixels, and
  written again as WebP, so none of the file's metadata is kept. Never public: apps fetch it with a token. Member names
  and searches carry `avatarVersion`, which changes with the picture.
- **Names switch** (`profile-policy`): when off, the member can't change the tenant's name for them. They can still
  change their account's name; a tenant with the switch off that was showing it keeps the old one as its own.
- A new name reaches tokens at the next refresh.
- **Password:** not in the API. `/Account/ChangePassword` (this service's own sign-in cookie) asks for the current
  one; a wrong one counts towards the lockout. `?returnUrl=` leads back only to the Blazor client's origins. Sessions
  elsewhere at this service end at their next security-stamp check; apps' refresh tokens are not revoked.

## Service admin API

The same membership operations for a **service**, not a user: the WebApi's `identity-admin` runtime module
(repository Module.Admin.OpenIddict), which checks the caller's module permissions and tenant first and then calls
here. Callers need a client-credentials token of `webapi-identity-admin` with the scope `identity.admin` (audience
`modular-identity`); policy `identity-service`. The acting user's id goes in `X-Acting-User` (recorded as the inviter).
Errors are `{"error","message"}` problems with the usual status codes (404 not a member, 409 already one).

| Method and path | What it does |
| --- | --- |
| `GET /api/service/tenants/{tenant}/members?search=` | Members with their account facts (email confirmed, locked out, two-factor, password set) |
| `GET …/members/{userId}` | One member |
| `POST …/members` `{"email","role","displayName?","jobTitle?"}` | Invites; creates the account if needed (the answer then carries its `setPasswordLink`), and the tenant's settings row if the tenant has none yet |
| `POST …/members/{userId}/set-password-link?platformAdmin=` | A fresh set-password link by the tenant rules above; `platformAdmin=true` when the module's caller is a platform admin |
| `PUT …/members/{userId}` `{"role?","displayName?","jobTitle?"}` | Changes the role and the tenant profile |
| `POST …/members/{userId}/suspend` / `activate` | As above; suspending revokes the tenant's authorizations |
| `DELETE …/members/{userId}` | Removes the membership and profile, revokes the tenant's authorizations |
| `POST /api/service/platform/accounts/{userId}/set-password-link` | A fresh set-password link for any account without a password (platform admins) |

Both APIs share one implementation (`Admin/Memberships.cs`).

### Sessions

A session is one sign-in of a member in a tenant: an ad-hoc authorization tagged with the tenant, plus the tokens
issued under it (`Admin/Sessions.cs`).

| Method and path | What it does |
| --- | --- |
| `GET /api/service/tenants/{tenant}/sessions?userId=&includeEnded=` | The members' sessions. Each has its client, its times and how many live tokens it has. A session is active while an access or refresh token of it is valid |
| `POST …/sessions/{sessionId}/revoke` | Revokes that authorization and its tokens |
| `POST …/members/{userId}/sessions/revoke` | Revokes all of the member's sessions in the tenant |

Revoking a session alone would not stop the browser from coming back. While its login cookie is valid, the client
silently gets a new authorization (`prompt=none`). So revoking also records the ended login (`Auth/SessionEnds.cs`):

- **One login.** Each login cookie carries a `login_at` claim. It does not change on sliding renewal and is kept
  through the security stamp refresh. The claim is copied onto every authorization the login creates.
- **All logins.** A "not before" time for the tenant.

The record is kept per user and tenant in `AspNetUserTokens` (provider `tenant-sessions`). `/connect/authorize`
checks it once it knows the tenant. A matching login gets `login_required` (with `prompt=none`) or the login page. A
new login gets a new `login_at`, so it passes. Other tenants are not affected. A platform login (no tenant) is
recorded under the key `*`.

### Platform admin API

What only platform admins manage; the module checks `platform.tenants.manage` first. No tenant in the path
(`Admin/PlatformAdmin.cs`).

| Method and path | What it does |
| --- | --- |
| `GET /api/service/platform/tenants` | Every tenant known here: name, `requireMfa`, members by status |
| `PUT …/tenants/{tenant}` `{"displayName?","requireMfa?"}` | Sets the policy (creates the tenant's row if needed); applies at the next token |
| `GET …/accounts?search=` | Up to 100 accounts with platform roles and memberships |
| `GET …/accounts/{userId}` | One account |
| `POST …/accounts/{userId}/lock` / `unlock` | Lockout without end, then every session ends (all tenants and `*`) / clears it |
| `POST …/accounts/{userId}/sign-out` | Revokes every authorization and token, ends all logins, renews the security stamp |
| `POST …/accounts/{userId}/reset-two-factor` | Turns two-step sign-in off (new authenticator key, no recovery codes), then every session ends |
| `PUT …/accounts/{userId}/roles` `{"platformAdmin"}` | Grants or takes the `platform-admin` role, then renews the sessions |
| `GET …/applications`, `GET …/applications/{clientId}` | Clients with grant types, scopes, URIs, secret and rotation state, live tokens |
| `POST …/applications` | Creates a UI-managed client (secret returned once for a confidential one) |
| `PUT` / `DELETE …/applications/{clientId}` | Changes or deletes a UI-managed client (409 `built_in` for configured ones) |
| `POST …/applications/{clientId}/secret` | UI client: a new secret now. Built-in client: starts a rotation |
| `POST …/applications/{clientId}/rotation/complete` / `cancel` | Completes (409 until the new secret was used) or cancels a rotation |
| `POST …/applications/{clientId}/tokens/revoke` | Revokes every authorization and token of the client |
| `GET …/scopes` | The standard scopes and the stored ones |

A UI-managed client may use `authorization_code` (PKCE always required, at least one absolute redirect URI),
`refresh_token` (with the code grant) and `client_credentials` (confidential only). Its scopes must exist;
`identity.admin` is never allowed. `openid` needs no permission, so it is listed for every code-flow client.

## Impersonation

An admin can act as another member for a limited time. The WebApi's impersonation module decides who may act as whom,
from grants and the "never higher" rule, and keeps the session and the audit. This service checks the account rules and
issues the token. See the platform docs, `backend/impersonation.md`.

1. **Ticket.** The module calls `POST /api/service/impersonation/tickets` with a client-credentials token of
   `webapi-impersonation` (scope `identity.impersonate`, audience `modular-identity`; policy `identity-impersonation`).
   - Body: `{"tenant","actorUserId","targetUserId","sessionId","sessionExpiresAt"}`.
   - Answer: `{"ticket","expiresAt","sessionExpiresAt"}`.
   - The ticket lasts 60 s and is used once. It is stored hashed in `AspNetUserTokens` of the actor (provider
     `impersonation-tickets`), so there is no migration.
   - **Refusals** are problems with an `error` code:

     | Code | When |
     | --- | --- |
     | `same_user` | The actor is the target |
     | `invalid_session_end` | The session ends in the past or more than `Identity:Impersonation:MaxSession` (60 min) away |
     | `actor_not_found` / `target_not_found` | 404 |
     | `actor_locked` / `target_locked` | 409 |
     | `actor_not_member` | The actor is neither a platform admin nor an Active member of the tenant |
     | `target_not_member` | The target is not an Active member |
     | `target_platform_role` | A platform admin is never impersonated |

2. **Exchange.** The app (client `blazor-client` only) calls `connect/token` with these form fields:
   - `grant_type=urn:ietf:params:oauth:grant-type:token-exchange`;
   - `subject_token` = the person's own access token (`subject_token_type=urn:ietf:params:oauth:token-type:access_token`);
   - `impersonation_ticket` = the ticket;
   - `scope=api`.

   OpenIddict validates the subject token. This service then:
   - refuses a subject token that already has `act` (no chaining);
   - checks that the token is for the WebApi;
   - uses the ticket once;
   - checks that the subject token's tenant is the ticket's (or that it is a platform admin's platform token);
   - checks that the actor may still sign in;
   - applies the tenant's `RequireMfa` to the **actor's** sign-in;
   - checks the target's rules again.

   The answer is an access token for the target: `sub`, `tenant`, `name`, `email` and `amr`, plus `act` and `imp_sid`,
   scope `api` only. It lasts `Identity:Impersonation:AccessTokenLifetime` (5 min), capped at the session's end, and
   has **no refresh token**. The app asks again with a new ticket.
3. **Refused while acting.** The membership admin API refuses any token that has `act`. The service APIs only ever
   take client tokens.

The client isn't registered without `Identity:ImpersonationClient:ClientSecret`: no secret, no impersonation. The
Development value is in `appsettings.Development.json`; elsewhere it comes from a secret store.

## Data

- PostgreSQL database `identity` (Aspire resource `identity-db` on the `tenant-data` server, passed as `ConnectionStrings:identity`), schema `identity`, with
  EF Core migrations in `Data/Migrations`. They're applied at startup, and EF Core's migration lock keeps replicas
  safe.
- Tables:
  - the ASP.NET Core Identity tables;
  - the OpenIddict tables (applications, authorizations, scopes, tokens);
  - `TenantMemberships` (UserId, TenantId, Status, Role, InvitedBy, InvitedAt, JoinedAt);
  - `TenantProfiles` (UserId, TenantId, DisplayName, JobTitle, PhoneNumber, SharePhone);
  - `Tenants` (TenantId, DisplayName, RequireMfa, AllowSelfNameEdit);
  - `AspNetUsers` also holds the account's `DisplayName` and `Language`.
- **Npgsql only.** `WebApi.Data`'s engine abstraction is built for per-tenant module databases: it references
  `WebApi.Contracts`, all four EF providers and per-engine migration assemblies. This service has one database of its
  own, so it uses `UseNpgsql` directly. Supporting another engine means one migration set per engine, like the
  modules have.

To add a migration:

```bash
dotnet ef migrations add <Name> -o Data/Migrations --project src/WebApi/Identity/WebApi.Identity.Server
```

## Dev accounts (Development only)

They're seeded from `appsettings.Development.json` (`Identity:Seed`); the passwords are in that file.

| Account | Platform role | Memberships |
| --- | --- | --- |
| `admin@modular.local` | `platform-admin` | none (gets a platform token) |
| `editor@modular.local` | none | `acme` (member), `globex` (member) |
| `acme-admin@modular.local` | none | `acme` (`tenant-admin`) |

Seeded tenants: `acme` (Acme Corporation) and `globex` (Globex Corporation), both with `RequireMfa = false`.

## Running

- **In the Hybird lab:** `dotnet run --project src/Aspire/Hybird --launch-profile http`. The `identity` resource
  listens on `http://localhost:5090` and gets `ConnectionStrings:identity` and `Identity:Issuer` from the AppHost.
- **Standalone:** set `ConnectionStrings:identity` to a Postgres server (the Development default is
  `localhost:5432`), then run with `ASPNETCORE_URLS=http://localhost:5090`.

## Signing keys

- **Development:** `AddDevelopmentSigningCertificate()` and `AddDevelopmentEncryptionCertificate()`. These are
  self-signed certificates in the current user's certificate store, created on first run and valid for a year.
  They're fine for one machine and one instance.
- **Production: TODO.** Today `Program.cs` loads PFX files from `Identity:SigningCertificate:Path/Password` and
  `Identity:EncryptionCertificate:Path/Password`, and refuses to start without them. Before going live:
  - keep the keys in a key vault (or the database, encrypted), never in the image;
  - rotate them: publish the next signing key in JWKS ahead of use (OpenIddict accepts several signing credentials;
    the first one signs), keep the old public key until the longest token has expired, then remove it;
  - each dedicated deployment gets its own keys, and resource servers only ever see the public keys through JWKS;
  - put the ASP.NET Core Data Protection keys (login cookie) in Redis before running more than one replica, as the
    design says.
- TLS: the lab runs plain HTTP, so `DisableTransportSecurityRequirement()` is on in Development only. Production
  terminates TLS and keeps the requirement.
