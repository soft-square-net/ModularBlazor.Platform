---
title: Chat permissions
description: The six Chat permissions, what each one allows, and the rule that none of them works while acting as another user.
sidebar:
  label: Permissions
  order: 2
---

:::note[Source]
Read from `ModularBlazor.Module.Chat` `main`: `ChatPermissions.cs` and the `RequirePermission` call of each endpoint class.
:::

Chat declares six permissions. Administrators grant them per tenant. **All six are blocked while acting as another user**
(Impersonation): nobody reads or writes chat as someone else.

| Permission | Allows |
| --- | --- |
| `chat.read` | Read your conversations, find people, search, see unread counts, activity, presence, "My data" export and your own reports. |
| `chat.send` | Start chats, write, edit and delete messages, join channels, report a message, handle and invitations for chats with other organisations, erase your own messages. |
| `chat.manage` | Create groups and channels, add members to a group, set the tenant's rule for chats with other organisations, and switch on or rotate encryption at rest. |
| `chat.system` | Write system messages into a channel or group (for workflows and services). |
| `chat.call` | Place and answer calls, join group calls, propose and answer colleagues for calls with another organisation, read call history. |
| `chat.audit` | Moderate: see reports, remove reported messages, place and release legal holds, export a held chat, read the audit log. Every read is audited. |

Some actions also depend on the chat itself, not only on a permission: a group owner adds members, only the sender (or an
owner) deletes a message, and a message under a legal hold cannot be edited or deleted. The playground grants
`chat.*` to `acme-admin@modular.local` and `chat.read` to `editor@modular.local` in the tenant `acme`.
