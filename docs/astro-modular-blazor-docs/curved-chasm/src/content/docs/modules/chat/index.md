---
title: Chat
description: The Chat runtime module (direct chats, groups and channels, attachments, calls, chats with other organisations, moderation and encryption at rest), what it does and what was never tried on real devices.
sidebar:
  label: Overview
  order: 1
---

:::note[Source]
Read from `ModularBlazor.Module.Chat` `main` (PRs 1 to 34): `README.md`, `ChatPermissions.cs`, `ChatOptions.cs`,
`ChatRoutes.cs` and the endpoint classes.
:::

`ModularBlazor.Module.Chat` is messaging between the users of a tenant, in Arabic and English (right to left and left to
right). Module id, route prefix and database schema are all `chat`. The server part is mapped under `/api/chat`, the
client part is the **Chat** page (`/chat`) and a dock tab in the shell footer.

## What it does

| Area | What a user gets |
| --- | --- |
| Conversations | Direct chats with a tenant member, private groups, and open channels anyone in the tenant can join. Messages are numbered; unread counts per chat; live delivery. |
| Messages | Edit within a window (default 15 minutes), delete (a tombstone stays), `@` mentions, up to 5 attachments picked with Storage's `pick-files` dialog, and an Arabic-folded search over your own conversations. |
| Activity | Typing, presence, double-tick read receipts in direct chats, a "Waiting for you" list of old unread chats, an optional mail digest, and a dock badge. |
| Calls | One-to-one audio and video (WebRTC), group calls on a self-hosted LiveKit media server, and calls with another organisation. See [Calls](/modules/chat/calls/). |
| Other organisations | Chats and calls with people in other tenants, by an opt-in handle. See [Chats with other organisations](/modules/chat/organisations/). |
| Moderation | Reports, legal holds, an audit log, "My data" export and erase, and optional per-tenant encryption at rest. See [Moderation, data and encryption](/modules/chat/moderation/). |
| Workflows | `POST /system/messages` lets an Elsa workflow's HTTP step write a message into a channel or group (permission `chat.system`). There is no custom Elsa activity. |

Attachments: Chat keeps only the Storage file id and a name snapshot. Storage decides who may open the file, so the
recipient needs access there.

Every call needs a signed-in caller in a tenant. Nobody reads or writes chat while acting as another user (all six
permissions are blocked while acting). See [Permissions](/modules/chat/permissions/).

## Pages in this section

- [Permissions](/modules/chat/permissions/)
- [Settings](/modules/chat/configuration/)
- [API](/modules/chat/api/)
- [Calls](/modules/chat/calls/)
- [Chats with other organisations](/modules/chat/organisations/)
- [Moderation, data and encryption](/modules/chat/moderation/)
- [Running it locally](/modules/chat/running-locally/)

## Not verified

- No media call (one-to-one, group, or across organisations) has been placed on a real device. Signalling, credential and
  token code is unit tested; the in-app browser pane blocks the microphone and camera.
- The playground was opened in the in-app browser on 2026-12-23 (sign-in, the Chat page and the Other organisations
  tab load). A full chat between two organisations and every call flow were not walked through.
- Presence is kept in the memory of the process that got the heartbeat. With several replicas a person can show as away
  when they are not. There is no setting to hide presence, no push notification, no mute.
- Not built: recording, screen sharing, switching encryption off, retiring old encryption keys, attachments across
  organisations.
