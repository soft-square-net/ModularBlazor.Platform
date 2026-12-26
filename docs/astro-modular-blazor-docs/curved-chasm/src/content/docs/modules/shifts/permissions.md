---
title: Shifts permissions, roles and scopes
description: Shifts' two permissions, the default shift roles it seeds (manager, desk, editor) with the Content permissions they grant during a shift, how rota grants are written and ended, its Organization client, and who needs what.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Shifts` `main` (`9f1b46b`): `ShiftPermissions.cs`, `ShiftsModule.cs`,
`DefaultShiftRoles.cs`, `ShiftAuthority.cs`, `RoleUseCases.cs`, `OrganizationOptions.cs` and the endpoint classes.
:::

Shifts does two things with rights: it **checks** its own two permissions, and it **writes grants** for other modules
(shift roles) that hold only while a person is checked in.

## The permissions

`shifts.manage` is checked on the unit's scopes and its ancestors' (a grant on `unit:{department}` covers its
Sections). Things with no unit (shifts planned before the move to Organization, tenant-wide role definitions, sections,
the unit cache) need it **tenant-wide**.

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `shifts.view` | See sections, shifts, rotas, role definitions and templates | Anyone planning around shifts; the **workflow service** (`elsa-workflows`) to find who is on shift | `GET /shifts`, `/shifts/{id}`, `/shifts/{id}/automation`, `/roles`, `/roles/effective`, `/templates...`, `/sections...`, `/units`, `/units/{id}/attendance` (each also accepts `shifts.manage`); the live topic |
| `shifts.manage` | Plan, publish and check out shifts; role definitions and templates of its units; tenant-wide also moving sections to Organization, tenant-wide roles and the unit cache | **Section heads** (the default `manager` position in Organization gives it on their unit); tenant admins | `POST/PUT/DELETE /shifts`, `POST /shifts/{id}/publish`, `GET /shifts/ended`, `/overdue`, `/roles` (write), `/templates` (write), `PUT /units/{id}/attendance`, `GET /sections/export`, `POST /sections/move-to-organization`, `POST /units/resync`; the **Reports** tab |

No permission is on the rota routes: `GET /mine` (My shifts), `POST /shifts/{id}/check-in`, `/check-out`,
`/members/{userId}/check-in`, `/members/{userId}/check-out` and `PUT /shifts/{id}/handover`. The handlers decide: a
member checks themself in and out; the shift's lead or a manager of its unit may check a member in.

In the menu, **My shifts** is declared for everyone (`Permissions = new string[0]`); the rest of the Shifts menu is
hidden from a user who holds neither permission, unless they are a platform or tenant admin.

## Default shift roles

Seeded once per tenant (when it has no role definitions), then ordinary rows an admin may change. The permission names
are Content's, as plain strings.

| Role key | Name (en / ar) | Lead | Permissions granted during the shift |
| --- | --- | --- | --- |
| `manager` | Manager / مدير الوردية | yes | `content.accept`, `content.assign`, `content.transfer`, `content.return` |
| `desk` | Desk / الديسك | no | `content.publish`, `content.publish-override`, `content.return` |
| `editor` | Editor / محرر | no | `content.review` |

The newsroom tutorial adds `writer` (`content.author`, `contentdesigner.read`, `contentdesigner.arrange`) and
`moderator` (`newsroom.moderate`) as tenant data. A role may name any catalog permission except platform permissions
(`RoleUseCases` refuses them).

### How rota grants work

- Publishing a shift writes its rota's grants with source `shift:{shiftId}` on the shift unit's `unit:` scopes (and the
  categories or `section:` scope its role defines).
- A grant starts at **check-in**, never before, and ends at check-out, or at the shift's end plus the grace (15 minutes).
- Content's clock hands back a review whose reviewer lost `content.review`, and Shifts' check-outs and shift ends end
  content locks.

## Organization client

Shifts keeps a cache of Organization's units, read with its own client:

| Setting | Example | Needs |
| --- | --- | --- |
| `Shifts:Organization:ClientId`, `ClientSecret`, `TokenEndpoint`, `ClientScope` | `shifts-organization` | **no grant**: listing a tenant's units asks only for a signed-in caller. Its manifest declares no `ServiceClient` |

## Who needs what from Shifts

| Who | Needs | Why |
| --- | --- | --- |
| `elsa-workflows` | `shifts.view`, tenant-wide | the running shifts and their rotas (who to assign, who to ask) |
| Section heads | `shifts.manage` on their unit | from Organization's `manager` position |
| Desk on shift | the `desk` role | publish, override publish checks, return |
