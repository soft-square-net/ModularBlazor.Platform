---
title: Site templates permissions, roles and scopes
description: "The SiteTemplates module's two permissions, the routes each one guards and the anonymous public route."
sidebar:
  label: Permissions, roles and scopes
---

Admins grant these per tenant.

| Permission | Allows |
| --- | --- |
| `sitetemplates.read` | See the templates |
| `sitetemplates.manage` | Change them, see their history and restore an earlier version |

| Route under `/api/sitetemplates` | Needs |
| --- | --- |
| `GET /templates` | `sitetemplates.read` |
| `PUT /templates`, `/templates/history*`, `/templates/restore/{version}` | `sitetemplates.manage` |
| `GET /public/page` | anonymous; tenant from the host name or `X-Tenant` |

The module declares no roles and no scopes of its own.
