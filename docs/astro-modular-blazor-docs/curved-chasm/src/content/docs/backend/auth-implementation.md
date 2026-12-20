---
title: "Authentication: implementation"
description: What is built so far from the auth design — the host's JWT validation, permissions and time-windowed grants, module activation checks, and the OpenIddict identity service.
sidebar:
  order: 12
---

This page tracks what is **implemented** from the [authentication and authorization design](/backend/auth-design/).

| Design step | Status |
| --- | --- |
| 1. Identity service (OpenIddict) in Aspire; JwtBearer, fallback policy and admin API protection in the host | Host side **done** (on `main`). Identity service **merged into `main` and verified**; pool authority wiring is in place |
| 2. `RequirePermission`, manifest permissions and the activation check; unload test of the policy cache | **Done** |
| 3. Tenant middleware, membership check, subscription gating | Tenant middleware **done** ([Tenancy and tenant data](/backend/tenancy-data/)). Per-request membership check and subscription gating not yet |
| 4. Grant store, `IAccessScopes`, claims mapping | **Done** |
| 5. Shifts and content modules | Starter modules built; feature development is next |
| 6. Runtime gaps for Elsa (module hosted services, sub-pipeline, hot-unload declaration) | Implemented on `claude/module-hosted-services-c8094b`; Elsa server module itself remains future work |

## The host (`src/WebApi/WebApi`)

Every replica checks tokens and has the final say; permissions are looked up on the server, never carried in the
token.

```text
request ─► UseRouting ─► UseAuthentication (JwtBearer) ─► UseTenancy (tenant + claim check) ─► UseAuthorization ─► endpoint
                                                                                                 │
              PermissionRequirement ─► IAccessScopes ─► GrantCache (per tenant+user, 5 min, cleared via "access.grants.changed")
                                                            └─► platform.access_grants (tenant store) │ in memory without a store
```

| Piece | Where | What |
| --- | --- | --- |
| `RequirePermission(...)`, `PermissionRequirement`, `PlatformClaims`, `PlatformRoles`, `PlatformPermissions`, `AccessScope`, `GrantSources`, `IAccessScopes`, `IGrantStore`, `IPermissionCatalog`, `ModuleManifest.Permissions` | `WebApi.Contracts/Security` | Everything a module sees. Host types only, so nothing in the authorization pipeline can pin a module |
| JwtBearer, fallback policy, permission handler, grant cache and store, broker invalidation | `WebApi/Security` | `builder.AddPlatformSecurity("broker")`; `app.UseRouting(); app.UsePlatformSecurity();` |
| Activation checks | `Modularity/ModuleAuthorization.cs` | Activation fails (400) on an undeclared permission, a requirement type defined by the module, or a named policy |
| Grant admin, permission catalog, `/me` with permissions | `identity` core module 1.1.0 | `GET`/`POST /api/identity/grants`, `DELETE /grants/{id}` (`access.grants.manage`), `GET /permissions`. A grant names one exact permission: `POST` answers 400 for a name that neither the platform nor an installed module declares, and the grant store refuses any name with `*`, whoever writes it. Only `Access:DevGrants` takes `x.*`, and expands it before it writes |

### Tokens

- `Auth:Authority` points at the identity service (OIDC discovery and JWKS); `Auth:Audience` defaults to
  `modular-webapi`.
- Inbound claim mapping is off, so the host reads `sub`, `tenant` and `role` exactly as issued.
- Without an authority, the standard `Authentication:Schemes:Bearer` section applies: that is what
  `dotnet user-jwts` writes for development.

### Secure by default

Every endpoint needs a signed-in caller unless it calls `AllowAnonymous()`. Anonymous today: `/health`, the OpenAPI
documents and Scalar (where enabled), and `/api/identity/me`.

### Permissions and grants

- **Endpoint check (coarse):** the caller holds the permission in some scope of the request's tenant, or through a
  platform role.
- **Per-resource checks are module code:**
  `IAccessScopes.HasPermissionAsync(permission, [AccessScope.Press(p), AccessScope.Category(c)])`. List filters use
  `ScopesAsync(permission)`; another user's rights (an assignee, say) come from `UserHasPermissionAsync`.
- **A grant** is tenant × user × permission × scope (`tenant`, `press:{id}`, `category:{id}`), with an optional
  `validFrom`/`validTo` (UTC) and a source (`standing`, `shift:{id}`).
- **Windows are evaluated at check time**, so a shift grant starts and ends on the clock without any cache event.
- `IGrantStore.ReplaceSourceAsync` publishes a rota in one transaction; `EndAsync` ends a user's grants of a source
  early (check-out).
- **Platform permissions can't be granted** (400), except `access.grants.manage`, which tenant admins need.
- **Storage:** `platform.access_grants` in the tenant store, with `AddAccessGrants` migrations for all four engines.
  Without a store, grants are in memory, seeded from `Access:Grants:N:{Tenant,UserId,Permission,Scope}`.

### Platform roles and protected endpoints

- `platform-admin` holds every platform permission (`platform.modules.manage`, `platform.tenants.manage`,
  `access.grants.manage`) in any tenant and without one. Other mappings come from `Access:Roles:{role}:N`.
- `/api/admin/modules` needs `platform.modules.manage`; tenant create and update need `platform.tenants.manage`; the
  grant API needs `access.grants.manage`.

### In a module

```csharp
public ModuleManifest Manifest { get; } = new("content", "Content", "1.0.0", "content")
{
    Permissions =
    [
        new PermissionDefinition("content.author", "Write and submit articles"),
        new PermissionDefinition("content.publish", "Publish approved articles")
    ]
};

app.MapPost("/{id}/publish", PublishAsync).RequirePermission("content.publish");   // any of several: RequirePermission("a", "b")
```

The declared permissions are listed in the permission catalog (`GET /api/identity/permissions`).

Using a permission that the manifest doesn't declare, defining an `IAuthorizationRequirement` in the module, or using
a named policy makes activation fail: those types would be cached by the host's authorization pipeline and keep the
module in memory.

### Development tokens

```bash
dotnet user-jwts create --project src/WebApi/WebApi --name admin --role platform-admin
dotnet user-jwts create --project src/WebApi/WebApi --name editor1 --claim tenant=acme
```

`user-jwts` tokens have `aud` set to the launch-profile URLs (`http://localhost:5298`, `https://localhost:7276`).
Replicas on other ports need `--audience` or `Authentication:Schemes:Bearer:ValidAudiences`.

### Verified

On a standalone host (port 5298), with grants both in memory and in PostgreSQL:

- The admin API returns 401 anonymous, 403 for an editor and 200 for `platform-admin`; tenant writes return 403 for
  an editor.
- A token for `acme` with `X-Tenant: globex` gets 403.
- Added and revoked grants take effect on the next request; a grant whose `validFrom` is in the future is not yet
  effective; granting a platform permission returns 400.
- A test module was refused (400) for an undeclared permission, and again for its own requirement type. The declared
  version served 403, then 200 after the grant, and it unloaded afterwards.
- The `AddAccessGrants` migration ran on PostgreSQL (SQL Server, MySQL and Oracle migrations exist but weren't run).

## The identity service

The identity service is merged into `main` (project `src/WebApi/Identity/WebApi.Identity.Server`) and runs as an independent Aspire process. In the Hybird lab, it is exposed at `http://localhost:5090/`; WebApi pools use it as their authority. Identity remains outside the runtime-module loader.

OpenIddict (authorization server) and ASP.NET Core Identity (accounts), in its own process with its own database,
never as a runtime module. It owns global accounts, tenant memberships, the tenant security policy and token
issuing. It doesn't own permissions or grants: the WebApi host looks those up.

| What | Value in the Hybird lab |
| --- | --- |
| Issuer (`iss`) | `http://localhost:5090/` (config `Identity:Issuer`; the trailing slash is part of it) |
| Audience (`aud`) | `modular-webapi` |
| Discovery, JWKS | `/.well-known/openid-configuration`, `/.well-known/jwks` |
| Authorize, token | `/connect/authorize`, `/connect/token` |
| Userinfo, end session, revoke | `/connect/userinfo`, `/connect/endsession`, `/connect/revoke` |

Access tokens are signed JWTs (RS256, `typ: at+jwt`), not encrypted, valid 10 minutes. Refresh tokens last 14 days
and rotate on every use. Resource servers validate with `JwtBearer`, `MapInboundClaims = false`, and
`RequireHttpsMetadata = false` in the lab.

### Clients and claims

| Client | Type | Flows |
| --- | --- | --- |
| `blazor-client` | public | Authorization Code + PKCE (required), refresh token; scopes `openid profile email offline_access api` |
| `elsa-workflows` | confidential | client credentials; scope `api` |
| each entry of `Identity:ServiceClients` | confidential | client credentials; scope `api` ([Service clients](#service-clients)) |

| Claim | Meaning |
| --- | --- |
| `sub` | Global user id, the same in every tenant |
| `tenant` | The one tenant this token is for; missing only in a platform token and in client-credentials tokens |
| `role` | Platform roles only (`platform-admin`); tenant roles stay memberships |
| `name`, `email` | Display name (tenant profile first) and account email |
| `amr` | How the user signed in, a JSON array (`["pwd"]`, or with `"mfa"`) |

Tokens never carry permissions, presses, categories or shifts.

### Service clients

Each connector or service that calls the WebApi signs in as **its own client**, with its own secret. `elsa-workflows`
belongs to the workflow engine alone: Content accepts workflow commands only from it
(`Content:Workflow:ServiceSubject`), so another service holding its secret could act as the engine. The ids below are
the ones the NewsRoom demo uses; any id works, because each connector reads its client id from its own settings.

| Client | Settings that name it | What to give it |
| --- | --- | --- |
| `elsa-workflows` | `Identity:ElsaClient:ClientId`, `…:ClientSecret` | In each tenant, tenant-wide: [Elsa's six grants](/modules/elsa/#before-deploying) |
| `organization-connector` | `Organization:ClientId`, `…:ClientSecret` | No grant. List it in the **central** deployment's `Organization:ServiceClients` |
| `shifts-organization` | `Shifts:Organization:ClientId`, `…:ClientSecret` | Nothing: listing a tenant's units asks only for a signed-in caller |
| `contentdesigner-service` | `ContentDesigner:ServiceClientId`, `…:ServiceClientSecret` | In each tenant, tenant-wide: `dynamicfields.read` (JSON-LD on public pages) and, with NewsRoom, `newsroom.projects` (the publish gate) |
| `workflow-{domain}`, one per business domain | `Workflows:Domains:{domain}:ClientId`, `…:ClientSecret` | In each tenant that uses the domain: the [command permission](/backend/workflow-providers/#identities-per-domain) of the domain's modules |
| `workflow-catalog` | `Workflows:CatalogReader:ClientId`, `…:ClientSecret`, and `Workflows:CatalogClients:N` | No grant. Listing it lets it read the [provider catalog](/backend/workflow-providers/#the-catalog-reader) |

- **Register** a client in the identity service's `Identity:ServiceClients` list
  (`Identity__ServiceClients__0__ClientId`, `…__ClientSecret`, optionally `…__DisplayName`), or create it in the admin
  UI ([Identity admin](/modules/identity-admin/): client credentials, scope `api`). Registering grants nothing.
- **Grant** per tenant: `POST /api/identity/grants` with `userId` set to the client id, or let the module declare
  it (below).
- **Keep each secret in the host's configuration**, for example
  `Modules:Settings:shifts:Shifts:Organization:ClientSecret`. A host value wins over one saved in the module settings.
- A client with no grant is not shut out of everything: like any signed-in service, it can call, in any tenant it
  names, the routes that ask only for a signed-in caller. `elsa-workflows` could do that too. In a run on 2026-11-30
  (Platform with Organization, Shifts, DynamicFields, Content, NewsRoom, Storage, ContentDesigner, Site and Elsa; some
  module builds older than their latest), such a client could read, among other things:
  - `/api/tenancy/current` for the named tenant;
  - the Organization unit tree of the named tenant (names and categories, not members);
  - Content's presses, categories, pipeline and public list;
  - lookups, menus, branding and the client-module manifest.

  Drafts, storage, field definitions, the Elsa API, uploads and the provider catalog refused it, and none of the writes
  it tried succeeded. Not every route or module was tried. So give a client's secret only to a service you would trust
  with these reads in all your tenants.
- That run also read the full tenant list and `/api/pool`. Since `tenancy` 2.3.0, `/api/tenancy/tenants` and
  `/tenants/{id}` need `platform.tenants.manage`, `/api/pool` needs `platform.modules.manage`, and
  `/api/tenancy/current` leaves the database server and name empty without `platform.tenants.manage`. This applies to
  people as well as to clients.
- Without `dynamicfields.read`, ContentDesigner's public pages still render, but silently without JSON-LD.

#### A module's own client, granted on activation

A module that calls other modules with a client of its own can declare the rights that client needs, instead of
asking an admin to grant them in every tenant:

```csharp
Manifest = new ModuleManifest("content", "Content", "1.2.0", "content")
{
    ServiceClient = new ServiceClientRights("Content:Render:ServiceClientId", ["dynamicfields.read"]),
};
```

- While the module is **active**, the host grants each permission to the client named by the setting, tenant-wide (or
  in `Scope`), in every active tenant and in tenants added later. It does this when it initializes the module for the
  tenant, so a restart, a new version or a settings change brings the grants back in line.
- The grants are ordinary ones with the source `module:{id}`: listed by `GET /api/identity/grants`. The host keeps
  exactly the declared set under that source. A different client id or permission list replaces the old grants;
  grants an admin made by hand, under another source, are left alone.
- **Deactivating**, unloading or uninstalling the module revokes them in every tenant.
- An empty client-id setting grants nothing (and removes earlier grants): the deployment has no client for the module.
- Platform permissions are refused at install. Permissions of modules that are not installed yet are granted anyway,
  and work once those modules are.
- Registering the client in the identity service and keeping its secret are unchanged.

#### Moving off a shared `elsa-workflows`

Some setups lent `elsa-workflows` to the Organization connector, Shifts and ContentDesigner. Upgrading changes nothing
by itself: they keep working until you switch them.

1. Create the new clients. `Identity:ServiceClients` needs a Platform that has it; the admin UI also works without it.
2. In each tenant, give ContentDesigner's client its grants.
3. On the central deployment, add `organization-connector` to `Organization:ServiceClients`. Keep `elsa-workflows` in
   the list until the connector of **every** deployment has switched.
4. Change each connector's client id and secret, and restart its host. Remove a ContentDesigner secret saved in the
   module settings.
5. Check: new organization changes arrive, Shifts lists its units (`POST /api/shifts/units/resync`), ContentDesigner
   publishes, and a public design page has its JSON-LD.
6. Only then remove what the engine no longer needs:
   - `elsa-workflows` from `Organization:ServiceClients`;
   - in each tenant, its `newsroom.projects` grant if ContentDesigner was the reason for it
     (`DELETE /api/identity/grants/{id}`). The engine reads projects through `newsroom.workflow`;
   - rotate its secret, because other services have held it.

   Keep `Content:Workflow:ServiceSubject` and the engine's six grants.

### Flows

- **Sign in for a tenant:** the authorize request names the tenant (`tenant=acme`, or `login_hint=tenant:acme`). A
  single active membership picks itself; several go to a tenant picker; none gives a token only to a platform-role
  user (a *platform token* without `tenant`).
- **Platform admins choose.** A user with a platform role and any membership always gets the tenant picker, which
  also offers **Platform** (a token without a tenant), so joining a tenant never locks them out of the platform pages.
  `tenant=~platform` asks for the platform token directly. Silent requests (`prompt=none`) never show the picker: one
  membership picks itself, several give `interaction_required`.
- **Issuing checks** the account (not locked out), an **Active** membership, and the tenant's security policy. A
  failure is an OAuth error such as `access_denied` with a description.
- **Refresh** checks everything again.
- **Switching tenant:** the authorize request again with the other tenant and `prompt=none`; no password, a new token
  pair bound to that tenant.
- **Tenant security policy:** per-tenant `RequireMfa` refuses tokens unless the sign-in used MFA. At
  `/connect/authorize` a person without two-step sign-in is sent to `/Account/TwoFactor` to set it up, and one who
  signed in without it is sent to sign in again; a silent request (`prompt=none`) and a token refresh are refused.

### Two-step sign-in and signed-in devices

Pages of the identity service, on its own sign-in cookie:

- `/Account/TwoFactor`: an authenticator app (TOTP) with 10 one-time recovery codes. Turning it on or off and making
  new codes ask for the password. A sign-in then asks for a code, the tokens carry `amr: mfa`, wrong codes count towards
  the lockout, and a set-password link does not sign the account in.
- `/Account/Sessions`: the person's live sign-ins, one per browser, in every tenant; end one, or all the others.
- Lost app and codes: a platform admin calls `POST /api/service/platform/accounts/{userId}/reset-two-factor`.

Passkeys (WebAuthn) and "remember this browser" are not built. No database migration was needed, and no tenant's
`RequireMfa` was changed.

### Membership admin API

Callable by `platform-admin` for any tenant, or by an active `tenant-admin` member with a token for that tenant.

| Method and path | Does |
| --- | --- |
| `GET /api/admin/tenants/{tenant}/members` | Lists members |
| `POST /api/admin/tenants/{tenant}/members` | Invites by email (status `Invited`); the user accepts on `/Account/Invitations` |
| `POST …/members/{userId}/suspend` | Suspends and **revokes that tenant's refresh tokens and codes** |
| `POST …/members/{userId}/activate` | Re-activates a suspended member |
| `DELETE …/members/{userId}` | Removes the membership and profile, and revokes the tenant's tokens |
| `PUT /api/admin/tenants/{tenant}` | Display name and `RequireMfa` (platform admin only) |

Access tokens already issued stay valid until they expire (at most 10 minutes); the host's per-request membership
check, still to be built, closes that gap.

### Data, accounts and keys

- PostgreSQL database `identity` (Aspire resource `identity-db` on the `tenant-data` server), schema `identity`:
  the Identity and OpenIddict tables plus `TenantMemberships`, `TenantProfiles` and `Tenants` (policy). Npgsql only:
  the service has one database of its own and doesn't use `WebApi.Data`.
- Development accounts (`Identity:Seed`): `admin@modular.local` (platform-admin, no memberships),
  `editor@modular.local` (acme, globex), `acme-admin@modular.local` (tenant-admin of acme).
- Signing keys: development certificates locally. Production needs keys from a key vault with rotation through JWKS,
  and Data Protection keys in Redis before running more than one replica (TODO).

**Verified** in the full Hybird lab: client credentials, Code + PKCE, refresh, tenant switch with `prompt=none`,
tenant picker, non-member refusal, platform-admin token, admin API 403s, suspend and remove revoking refresh tokens,
invite and accept, and the `RequireMfa` refusal.

## Scalar OAuth in the Hybird lab

Scalar uses the public `scalar-client` with Authorization Code + PKCE. It has no client secret. The browser signs in at the separate identity service, then Scalar exchanges the authorization code for a token and sends that token to the selected API pool.

```text
Browser / Scalar UI                         Identity service                 YARP → WebApi pool
http://localhost:5080/.../scalar/           http://localhost:5090             http://localhost:5080
       │                                             │                                │
       ├─ top-level /connect/authorize ────────────►│                                │
       │◄─ login, then redirect with code ──────────┤                                │
       ├─ POST /connect/token + PKCE (fetch) ──────►│                                │
       │◄─ access_token (JWT) ──────────────────────┤                                │
       ├─ API request + Authorization: Bearer ─────────────────────────────────────►│
       │                                             │                 validate JWT + authorize
```

The authorize redirect and token exchange have different browser rules:

| Setting | What it matches | Hybird lab example |
| --- | --- | --- |
| CORS allowed origin | Only scheme, host and port of browser JavaScript | `http://localhost:5080` (one entry covers root and pool Scalar paths) |
| OAuth redirect URI | Exact callback URL, including path | `http://localhost:5080/scalar/` or `http://localhost:5080/pools/sales/scalar/` |

A top-level navigation to `/connect/authorize` is not blocked by CORS. Scalar's JavaScript token request to `/connect/token` is cross-origin and needs the gateway origin in the identity service's CORS allowlist. The redirect URI must separately match an exact URI registered for `scalar-client`.

### A/B deployment and Scalar URLs

In Scenario A, open Scalar through the stable gateway, usually `http://localhost:5080/scalar/`. In Scenario B, use the pool route, for example `http://localhost:5080/pools/sales/scalar/` or `/pools/worker/scalar/`. Register the matching full callback URI for every Scalar entry point. Do not use a per-replica Aspire URL such as `http://localhost:65033/scalar/` as a durable callback: its port may change at restart. The gateway URL stays stable and YARP routes the request to the pool.

The current Development CORS setting is:

```json
{
  "Cors": {
    "AllowedOrigins": [ "http://localhost:5080" ]
  }
}
```

The Scalar client registration must include the exact root and pool redirect URIs. These localhost values are for the Hybird development lab. Configure the actual HTTPS origin and callbacks for each customer deployment; do not use wildcard origins or callbacks.

### Troubleshooting Scalar authorization

- **“Failed to fetch” after login:** inspect the browser Network panel. If `/connect/token` fails with a CORS error, allow the exact Scalar origin in identity-service CORS. If it is a 400, compare the `redirect_uri` and client registration exactly, including scheme, port, path and trailing slash.
- **401 from a protected API:** Scalar did not attach a valid access token, or the API rejected its issuer/audience/signature/expiry. Re-authorize and inspect the request's `Authorization: Bearer` header and response body.
- **403 from a protected API:** the token was accepted, but it lacks the required permission or scope.
- **A different port after restart:** use the fixed gateway origin and pool path; do not bookmark the random replica address.

## My account (user profile)

The user guide is [Account and profile](/guides/account-and-profile/). Every signed-in user has a **My account** page (`/account`, in the user menu): display name, language, the name and
phone number used in the current tenant, a link to change the password (a page of the identity service) and to the
mail choices. The language is saved on the account and follows the user to another browser.

- The data belongs to the identity service (`/api/account/me`); the route table is in its README.
- A phone number is private unless the user shares it.
- A user can set a picture, one per account. Members of their organisations see it in the user picker. Modules show one
  with `<UserAvatar UserId Name Version />` (`Abstractions.Users`), passing the `AvatarVersion` that member search and
  names return.
- A tenant admin edits a member's name and job title on **Members**, and can switch off members changing their own
  names (on by default).
- While acting as another member the profile is read only.
- Modules add sections to the page with `[assembly: ProfileSection]` ([Layouts](/guides/layouts/#profile-sections)).
- Passwords, two-step sign-in and signed-in devices are pages of the identity service (above).

Upgrading: the identity service applies the `UserProfile` and `Avatars` migrations at start. Existing tenants keep self-editing on.

## Not built yet

- Per-request tenant-membership validation in WebApi, with revocation propagated from the identity service.
- Shift grant templates and Elsa workflow integration; passkeys (WebAuthn); production signing-key management and rotation.
- Gateway-side JWT checks are not required for correctness because each WebApi pool validates tokens. Add gateway checks only as an additional edge control, and keep authorization enforcement in the destination API.
