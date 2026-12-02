---
title: AI permissions, roles and scopes
description: Module.Ai's four permissions (use, escalate, configure, behavior.read), who needs them, which routes and the studio's Assistant panel check them, and the two that no route checks yet.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Ai` `main` (`2a65486`): `AiPermissions.cs`, `AiModule.cs`, `AiRoutes.cs`,
`Endpoints.cs`, the client `ModuleInfo.cs`. Module.Search is planned and has no code yet.
:::

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `ai.use` | Ask the assistant for suggestions (SEO first; compose, analysis, keywords later) | **Writers and editors** in the studio | `POST /seo/optimize`, `GET /jobs/{id}`, `/jobs/{id}/result`, `POST /jobs/{id}/cancel`; the studio's **Assistant** panel |
| `ai.escalate` | Send a request to an external provider on purpose ("Deep review"), where the tenant's policy allows it | **Senior editors** trusted with external providers | **Not checked by any route yet** (declared for the escalation phase; **to confirm**) |
| `ai.configure` | Manage the tenant's providers, API keys, policies, the local-only lock and the budget; see usage | **Tenant admins** | `/providers` (list, add, change, delete, secret, clear secret, test, test default), `GET/PUT /settings`, `GET /usage` |
| `ai.behavior.read` | See the tenant's opt-in studio behaviour statistics | **Managing editor / analysts** | **Not checked by any route yet** (phase A5; **to confirm**) |

## Roles and clients

Module.Ai seeds no roles and has no service client. It calls Content (posts) and DynamicFields (schemas, validation)
through the gateway (`Ai:ApiBaseUrl`) with the caller's token, so a user of the assistant also needs the Content rights
on the post and `dynamicfields.read` (**to confirm** in a live run). Its playground grants `ai.use` to the dev accounts.
