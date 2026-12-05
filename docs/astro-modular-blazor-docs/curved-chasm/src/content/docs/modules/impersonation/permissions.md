---
title: Impersonation permissions, roles and scopes
description: The three impersonation permissions and the platform permissions that stand in for them, who may act as whom, the screens and routes that check them, why they are blocked while acting, and the identity.impersonate scope of the module's client.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Impersonation` `main` (`1b94cc3`): `ImpersonationPermissions.cs`,
`ImpersonationModule.cs`, `ImpersonationRules.cs`, `Endpoints.cs`, `IdentityTicketClient.cs`, the client
`ModuleInfo.cs`; the identity service's `Auth/Impersonation.cs`.
:::

Every permission here is `BlockedWhileActing`: while someone acts as another member, the host answers "no" for all of
them, so acting never starts, renews or manages another session. Platform permissions are blocked too.

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `impersonation.use` | Act as another member who holds no more rights than you ("never higher"), for a limited time | **Tenant admins and support staff** who need to see what a member sees | `GET /candidates`, `POST /sessions` (with `platform.impersonate` as the alternative); the **Act as…** menu entry and header button; settings read |
| `impersonation.audit.read` | Read the sessions and the writes made in them; export the audit | **Auditors**, tenant admins | `GET /sessions`, `GET /audit`, `GET /audit/export` (with `.manage` as the alternative); the **Sessions** and **Audit log** pages |
| `impersonation.manage` | End anyone's session (or all), set the tenant's limits | **Tenant admins** | `POST /sessions/end-all`; `PUT /settings` (or `platform.tenants.manage`); also reads sessions and the audit |

| Platform permission | Used here for |
| --- | --- |
| `platform.impersonate` | a platform admin acting as a member of **any** tenant without a tenant grant |
| `platform.tenants.manage` | changing any tenant's impersonation settings |
| `access.grants.manage` | protected: nobody acts as a member who holds it |

Nobody acts as a member who holds `access.grants.manage` or any `impersonation.*` permission. A tenant actor is held to
"never higher" (the member holds no more than the actor) at the start and at every renewal; a platform admin only to
"the member has no platform role". The routes that belong to the session itself
(`GET /sessions/current`, `POST /sessions/{id}/ticket`, `/end`, notices) need only a signed-in caller; the handler checks
that the session is theirs.

## Screens

| Menu entry | Route | Needs any of |
| --- | --- | --- |
| Act as… (and the header button) | `/impersonation` | `impersonation.use`, `platform.impersonate` |
| Sessions, Audit log | `/impersonation/sessions`, `/impersonation/audit` | `impersonation.audit.read`, `impersonation.manage` |
| Settings | `/impersonation/settings` | `impersonation.manage`, `platform.tenants.manage` |

## Client and scope

| Setting | Default | Scope |
| --- | --- | --- |
| `Impersonation:Identity:ClientId` (+ secret) | `webapi-impersonation` | `identity.impersonate`: asks the identity service for an acting ticket. The identity service registers it only when its secret is set (`Identity:ImpersonationClient`) |

No tenant grant is needed for this client: its token is for the identity service, not the WebApi.

## Roles

Impersonation seeds no roles. A `platform-admin` gets `platform.impersonate` through the role; tenant admins need
`impersonation.use` (and `.audit.read` or `.manage` to read the audit) as standing grants.
