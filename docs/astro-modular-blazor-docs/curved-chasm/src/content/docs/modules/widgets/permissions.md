---
title: Widgets permissions, roles and scopes
description: "The Widgets module's three permissions, the routes each one guards and the anonymous public route."
sidebar:
  label: Permissions, roles and scopes
---

Admins grant these per tenant.

| Permission | Allows |
| --- | --- |
| `widgets.read` | See the widget settings; read a post's overrides |
| `widgets.manage` | Change the settings, see the history and restore a version |
| `widgets.place` | Place the `widget-area` block in a designed post and switch widgets off on one post. **Not** included in `widgets.manage` |

| Route under `/api/widgets` | Needs |
| --- | --- |
| `GET /settings` | `widgets.read` |
| `PUT /settings`, `/settings/history*`, `/settings/restore/{version}` | `widgets.manage` |
| `GET /posts/{post}/overrides` | `widgets.place` or `widgets.read` |
| `PUT`, `DELETE /posts/{post}/overrides` | `widgets.place` |
| `GET /public/page` | anonymous; tenant from the host name or `X-Tenant` |

The module declares no roles and no scopes of its own.
