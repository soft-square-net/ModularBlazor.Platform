---
title: Platform permissions, roles and scopes
description: The platform's own permissions and role, how grants, scopes and service-client rights work for every module, the identity service's OAuth clients and scopes, and development grants.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from the code of Platform `main` (`f5b73ff8`, 1.0.0-preview.20): `WebApi.Contracts/Security/Security.cs`,
`WebApi/Security/AccessScopes.cs`, `WebApi/Security/DevGrantSeeder.cs`, `WebApi.Contracts/IRuntimeModule.cs` and the
identity service (`WebApi.Identity.Server`: `Auth/TokenIssuer.cs`, `Data/IdentitySeeder.cs`). The people side (jobs,
screens) is in [Roles and permissions](/reference/roles-and-permissions/).
:::

The platform owns the rules that every module's permissions follow. A module **declares** its permissions in its
manifest; the host **stores and checks** grants; the identity service **issues tokens** that say who the caller is,
never what they may do.

## How a right is checked

```mermaid
flowchart LR
    Token["Access token<br/>sub, tenant, role"] --> Host["WebApi host"]
    Host -->|"RequirePermission(anyOf)"| Coarse["Endpoint check:<br/>holds one of them in some scope"]
    Coarse --> UseCase["Use case check:<br/>IAccessScopes.HasPermissionAsync(p, resource scopes)"]
    Grants[("Grant store<br/>per tenant")] --> Host
    Role["platform-admin role"] -->|"platform permissions"| Host
```

- **Tokens carry no permissions.** Claims are `sub`, `tenant`, `role` (platform roles only), `name`, `email`, `amr`.
- **Endpoint check (coarse):** `RequirePermission(a, b, …)` passes when the caller holds at least one of them in
  **some** scope of the current tenant. The policy is built inline on the endpoint, so it comes and goes with the
  module's routes.
- **Use-case check (fine):** the module calls `IAccessScopes.HasPermissionAsync(permission, resourceScopes)` with the
  resource's scopes (a post's `press:`, `category:` and `unit:` scopes). Lists use `ScopesAsync(permission)`;
  another user's right (an assignee) uses `UserHasPermissionAsync`, which counts grants only, never a platform role.
- **Activation check:** a module whose endpoint requires a permission that is neither in its manifest nor a platform
  permission fails to activate.
- Grants are read at request time and cached per user and tenant until the next grant starts or ends; every grant
  write clears the cache on every replica. A check-in or a new grant takes effect at once, with no new token.

## Platform role

| Role | Where it comes from | What it gives |
| --- | --- | --- |
| `platform-admin` | the identity service (account roles, set by a platform admin in [Identity admin](/modules/identity-admin/)) | every platform permission below, in every tenant and without one (`AccessScopes` maps the role to `PlatformPermissions.All`; more roles can be mapped with `Access:Roles:{role}:N`) |

Tenant "roles" are not token roles. A **tenant membership** (`member`, `tenant-admin`) only lets a person sign in to
the tenant; module rights come from grants (standing, position, shift or module).

## Platform permissions

Any module may require these without declaring them. They **cannot be granted** through module features that write
grants (Organization positions and Shifts roles refuse them), except `access.grants.manage`.

| Permission | Allows | Who needs it, and why | When it is checked |
| --- | --- | --- | --- |
| `platform.modules.manage` | Install, activate, configure and remove runtime modules | Platform admins: the module catalog is shared by all tenants | `/api/admin/modules` (the Host Modules page), client-module admin, integration dead letters (`/api/admin/integration/dead-letters`), `/api/pool`; also the platform-wide layer of Branding and Menus |
| `platform.tenants.manage` | Create, rename, suspend and re-activate tenants | Platform admins | Tenancy API (`/api/tenancy/tenants`), the identity admin's platform pages, Impersonation settings for any tenant, Identity admin reading and managing members in any tenant |
| `access.grants.manage` | Grant and revoke permissions in a tenant | **Tenant admins** (and platform admins everywhere): the only platform permission a tenant grant may hold | `/api/identity/grants` (list, add, revoke) and `/api/identity/permissions` (the catalog); Identity admin's member access page; Content's workflow switch (`PUT /api/content/workflow-settings`) and force-unlocking a content; Impersonation (treated as a high right in the "never higher" rule) |
| `platform.impersonate` | Act as a member of any tenant, recorded with the real actor | Platform admins (support) | [Impersonation](/modules/impersonation/permissions/): `Act as…` and starting a session |

Every platform permission is **blocked while acting** as another user.

## Core modules' permissions

The core modules that ship inside the host declare two permissions of their own:

| Permission | Module | Allows | Who needs it, and why | When it is checked |
| --- | --- | --- | --- | --- |
| `branding.manage` | Branding | Change the tenant's brand: name, logos, colours, font and colour modes | Tenant admins (or a designer they trust) | Branding's `/admin` routes (`branding.manage` or `platform.modules.manage`); with `platform.modules.manage` the platform's own brand |
| `menus.manage` | Menus | Change the tenant's menus: hide, rename and move entries, add links | Tenant admins | Menus' `/admin` routes (`menus.manage` or `platform.modules.manage`); with `platform.modules.manage` the platform's menus |

The other core routes ask for no permission: `/api/identity/me` is anonymous (it returns what the caller holds now),
My work needs a signed-in caller, and the client-module list is anonymous. User names and user search
(`/api/identity/users/names`, `/users/search`) declare no permission of their own; whether they need more than a
signed-in caller of the tenant is **to confirm**.

## Grants and scopes

A grant is tenant × user (or client id) × permission × scope, with an optional `validFrom` / `validTo`.

| Scope | Covers |
| --- | --- |
| `tenant` | the whole tenant |
| `press:{id}` | a Content press and its posts |
| `category:{id}` | a Content category and its posts |
| `unit:{id}` | an Organization unit and every unit below it |
| `section:{unit id}` | a content's section (Shifts' department rota) |
| `post:{id}` | one post (Content's live topic) |

| Grant source | Written by | Lasts |
| --- | --- | --- |
| `standing` | an admin with `access.grants.manage` (`POST /api/identity/grants`) or the Organization connector (from positions) | until revoked or `validTo` |
| `shift:{shiftId}` | Shifts, when a rota is published | from check-in to check-out (or the shift's end plus the grace) |
| `module:{moduleId}` | the host, for a module's own service client (below) | while the module is active |
| `dev` | the host in Development only (`Access:DevGrants`) | written again at every start |

## A module's own service client

A manifest may declare `ServiceClient = new ServiceClientRights(clientIdSetting, permissions)`. While the module is
**active**, the host grants those permissions to the client named by that setting, tenant-wide (or in `Scope`), in
every active tenant and in tenants added later, with source `module:{id}`. Deactivating, unloading or uninstalling the
module revokes them. An empty client-id setting grants nothing. Platform permissions are refused at install;
permissions of modules that are not installed yet are granted anyway.

| Module | Setting | Rights granted on activation |
| --- | --- | --- |
| Content | `Content:Render:ServiceClientId` | `dynamicfields.read` |

Every other module that signs in with a client of its own declares **nothing**, so its rights are granted by hand in
each tenant: see [Service clients](/backend/auth-implementation/#service-clients) and each module's page.

## The identity service: clients and OAuth scopes

| Scope | Audience | Who asks for it | Why |
| --- | --- | --- | --- |
| `openid`, `profile`, `email`, `offline_access` | | `blazor-client`, `elsa-studio`, Scalar | sign-in, name and email claims, refresh tokens |
| `api` | `modular-webapi` | `blazor-client`, `elsa-studio`, `elsa-workflows`, every `Identity:ServiceClients` entry | an access token the WebApi accepts |
| `identity.admin` | `modular-identity` | `webapi-identity-admin` (Identity admin module) only | the identity service's own admin API (`/api/service`); the WebApi never accepts these tokens |
| `identity.members` | `modular-identity` | the WebApi host's members client only | member search with email addresses (user pickers, dev grants at startup) |
| `identity.impersonate` | | `webapi-impersonation` (Impersonation module) only | asking for an acting ticket |
| `elsa.view` | `modular-elsa-viewer` | `elsa-viewer` only, for signed-in users | Elsa Studio's run viewer: reads a run on Elsa's API and nothing else; never in one token with `api` |

| Client | Type | Seeded from |
| --- | --- | --- |
| `blazor-client` | public, code + PKCE | `Identity:BlazorClient` |
| `elsa-studio`, `elsa-viewer` | public | `Identity:ElsaStudioClient`, `Identity:ElsaViewerClient` |
| `elsa-workflows` | confidential, client credentials, `api` | `Identity:ElsaClient` (not registered without a secret) |
| `webapi-identity-admin` | confidential, `identity.admin` | `Identity:AdminClient` |
| `webapi-impersonation` | confidential, `identity.impersonate` | `Identity:ImpersonationClient` |
| members client | confidential, `identity.members` | `Identity:MembersClient` |
| any service client | confidential, `api` | `Identity:ServiceClients:N` or the identity admin UI |

Registering a client grants it nothing in any tenant.

## Development grants

`Access:DevGrants:N` (`Tenant`, `Email`, `Permissions`, optional `Scope`) writes ordinary grants with source `dev` in
**Development only**: at startup (looking each email up through the members client) and again when the account first
calls the API. `module.*` means every permission a module declares (`content.*`). Module playgrounds use it to give
`{tenant}-admin@modular.local` `access.grants.manage` and the modules' `*` permissions, and `editor@modular.local` a few
working rights. A grant revoked by hand comes back at the next start.

## Live topics

A module's manifest names the permission a subscriber needs for each live topic kind; the hub checks it, never module
code. See each module's page (Content `content:post`, NewsRoom's board, Organization's unit topics, Shifts).
