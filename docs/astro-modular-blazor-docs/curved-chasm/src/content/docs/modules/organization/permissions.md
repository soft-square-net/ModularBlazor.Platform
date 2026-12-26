---
title: Organization permissions, roles and scopes
description: Organization's permissions, the default positions (unit admin, manager) that turn into standing grants on unit scopes, how the central service authorizes from its own data, its connector client, and what other modules need from it.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Organization` `main` (`1c2ee34`): `OrganizationPermissions.cs`, `OrgPermissions`,
`OrganizationModule.cs`, `PositionDefinition.cs`, `Access.cs` (`OrgAccess`), `ConnectorRules.cs`, `LocalPeople.cs`,
`LocalQueries.cs`, `OrganizationLookups.cs` and `OrganizationRoutes.cs`.
:::

Organization works in two places, with two kinds of authorization:

- The **central service** (`/orgs/...`: orgs, unit types, units, persons, memberships, positions, tenant seeds)
  authorizes from **its own data** (`OrgAccess`), never from tenant grants.
- Each **tenant deployment** has a local replica (`/units`, `/people`) whose routes check **tenant grants** like any
  module. The connector turns positions into those grants.

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `org.read` | Read the organization's units and members | **Everyone who picks people or units** (writers, moderators, section heads); the **workflow service** (finding a unit's managers when a deadline passes); the Readers exporter (section names) | Local: people search and positions (`POST /people/search`, `GET /people/positions`), a unit's members (`GET /units/{id}/members`, on the unit or above), the user-picker lookup; live topics `org:unit` and `org:changed`. Every position gives it |
| `org.units.manage` | Create, edit, move and remove the units of a subtree | **Unit admins and managers** on `unit:{id}` | Central unit routes (from positions); in other modules: Content lets a unit's manager force a content's lock and set the section's processing time |
| `org.members.manage` | Add, change and end memberships of a subtree; persons | **Unit admins** | Central persons and memberships routes |
| `org.seeds.manage` | Edit the tenant seeds owned by the units of a subtree | **Unit admins** | Central seed routes |
| `org.links.manage` | Request, accept, decline, change and revoke the tenant links of the units of a subtree | **Unit admins** (org admins always may) | Central tenant link routes |
| `org.legal-entity.read` | Read a tenant seed's [legal entity](/modules/organization/legal-entity/) record and its history | Unit admins (the Unit admin position of **new** orgs; add it by hand to existing positions) | `GET .../legal-entity`, `.../audit` on the tenant's root unit |
| `org.legal-entity.manage` | Save the legal entity record | Unit admins, as above | `PUT .../legal-entity` on the tenant's root unit |

The local unit routes (`GET /units`, `/units/{id}`, `/ancestors`, `/categories`) need only a signed-in caller of the
tenant.

### Central service rules (`OrgAccess`)

| Caller | May |
| --- | --- |
| `platform-admin` | everything in every org |
| An org's customer admins | everything in that org |
| A person with an active membership whose position gives a permission | that permission on the membership's unit and its whole subtree |
| Any person of the org, and the service clients listed in `Organization:ServiceClients` | read |
| A user of another deployment's tenant | only orgs that have a tenant seed for that tenant |

Tokens are trusted only from `Organization:TrustedIssuers`.

`GET /api/organization/me/memberships` needs only a signed-in caller and returns their own current memberships. The
menu is not tied to grants: see [Menu and My account](/modules/organization/#menu-and-my-account).

## Positions (roles)

A position names permissions from the platform catalog. A membership with a position gives its person those permissions
on the membership unit's scope (which covers the subtree): on the central service for `org.*`, and in each tenant as
**standing grants** written by the connector.

| Position key | Name (en / ar) | Permissions (defaults of a new org) |
| --- | --- | --- |
| `unit-admin` | Unit admin / مسؤول الوحدة | `org.read`, `org.units.manage`, `org.members.manage`, `org.seeds.manage`, `org.links.manage`. A tenant seed's admins get it on the seed's root unit |
| `manager` | Manager / مدير | `org.read`, `org.units.manage`, `shifts.manage` |

Other positions (`editor-in-chief`, `planning-desk`, …) are tenant data: see [tutorial 1](/tutorials/newsroom-setup/).
The connector adds `org.read` to every position's grants and **drops platform permissions**, except
`access.grants.manage`, which a position may give (so an org's admins can manage grants in the tenant).

## Clients

| Setting | Example | Needs |
| --- | --- | --- |
| `Organization:ClientId`, `ClientSecret`, `ClientScope` (the connector, in each deployment) | `organization-connector` | **no tenant grant**; list it in the **central** deployment's `Organization:ServiceClients` so the central service treats it as a reader |
| `Organization:ServiceClients` (central) | `organization-connector` | — |

Its manifest declares no `ServiceClient`.

## Who needs `org.read` from another module

| Who | Why |
| --- | --- |
| `elsa-workflows` | a unit's managers when a deadline passes |
| Readers exporter | section names from units (the Readers README says `organization.read`; the permission is `org.read`) |
| ContentDesigner and NewsRoom users | unit and person pickers |
