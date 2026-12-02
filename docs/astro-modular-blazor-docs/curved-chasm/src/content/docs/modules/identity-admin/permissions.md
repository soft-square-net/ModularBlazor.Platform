---
title: Identity admin permissions, roles and scopes
description: Identity admin's two permissions and the platform permissions it accepts in their place, who reads and manages members, grants and sessions, the platform pages, and the identity.admin scope of its client.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Admin.OpenIddict` branch `feat/identity-admin` (`f015613`; not on a remote `main` yet):
`IdentityAdminModule.cs` (`IdentityAdminPermissions`), `MemberEndpoints.cs`, `AccessEndpoints.cs`,
`SessionEndpoints.cs`, `PlatformEndpoints.cs`, `IdentityService.cs`; the identity service's `TokenIssuer.cs` and
`IdentitySeeder.cs`.
:::

Identity admin owns no data: it calls the identity service's service admin API with its own client. Each route accepts
one of a few permission sets:

| Set | Any of | Meaning |
| --- | --- | --- |
| Readers | `identity.members.read`, `identity.members.manage`, `access.grants.manage`, `platform.tenants.manage` | those who see members (granters need to see whom they grant) |
| Managers | `identity.members.manage`, `platform.tenants.manage` | those who change members |
| Granters | `access.grants.manage` | those who write standing grants |
| Platform admins | `platform.tenants.manage` | the platform pages, no tenant needed |

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `identity.members.read` | See the tenant's members, their accounts and their access | **Tenant admins, HR, support** who look people up | `GET /members`, `/members/{userId}`, `/members/{userId}/access`, `GET /sessions`, `GET /permissions` (the catalog) |
| `identity.members.manage` | Invite, edit, suspend, re-activate and remove members; end sessions | **Tenant admins** | `POST /members` (invite), `PUT /members/{userId}`, `/suspend`, `/activate`, `DELETE /members/{userId}`, `POST /sessions/{id}/revoke`, `POST /members/{userId}/sessions/revoke` |

| Platform permission | Used here for |
| --- | --- |
| `access.grants.manage` | `POST /members/{userId}/grants` and `DELETE .../grants/{grantId}` (standing grants), and reading members |
| `platform.tenants.manage` | everything above in any tenant, and the **platform pages** (`/platform/...`): tenants' policy, accounts (lock, unlock, sign out, platform roles), applications (clients, secrets and rotation, token revocation) and scopes |

## Client and scope

| Setting | Default | Scope |
| --- | --- | --- |
| `IdentityAdmin:ClientId` (+ `Authority`, `ClientSecret`) | `webapi-identity-admin` | `identity.admin` (audience `modular-identity`): the identity service's `/api/service`. The WebApi never accepts these tokens. Registered by the identity service only when `Identity:AdminClient:ClientSecret` is set |

No tenant grant is needed for this client.

## Roles

Identity admin seeds no roles. It is where people get them: tenant memberships (`member`, `tenant-admin`), the
`platform-admin` account role (platform pages), and standing grants. A tenant admin typically holds
`access.grants.manage` and `identity.members.manage`.
