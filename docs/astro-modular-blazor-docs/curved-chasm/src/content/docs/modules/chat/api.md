---
title: Chat API
description: The Chat routes under /api/chat grouped by area, with the permission each one needs.
sidebar:
  label: API
  order: 4
---

:::note[Source]
Read from `ModularBlazor.Module.Chat` `main`: `ChatRoutes.cs` and the endpoint classes. The exported OpenAPI document is
`src/openapi/chat.json`; the typed client `WebApi.Modules.Chat.Client` is generated from it.
:::

All routes are under `/api/chat` and need a signed-in caller in a tenant (`X-Tenant` header or the token's tenant), except
the media server's webhook. Domain rules answer as problem details (403, 404, 409).

## Conversations and people

| Route | Permission | What it does |
| --- | --- | --- |
| `GET /conversations` | `chat.read` | My chats, most recent first, with unread counts |
| `POST /conversations/direct` | `chat.send` | Open the chat with a tenant member (existing or new) |
| `POST /conversations` | `chat.manage` | Create a private group; 201 |
| `GET /conversations/channels` | `chat.read` | Open channels, and whether I am in them |
| `POST /conversations/channels` | `chat.manage` | Create an open channel I own |
| `POST /conversations/{id}/join` | `chat.send` | Join an open channel |
| `POST /conversations/{id}/leave` | `chat.read` | Leave a group or channel (an owner's role passes on) |
| `POST /conversations/{id}/members` | `chat.manage` | Add members (owner only, 409 otherwise) |
| `GET /conversations/{id}/messages` | `chat.read` | Newest page, what I missed (`afterSeq`) or older ones (`beforeSeq`); 404 for a non-member |
| `POST /conversations/{id}/messages` | `chat.send` | Send; text may be empty with at least one file (up to 5); 409 if two senders raced |
| `PUT /conversations/{id}/messages/{seq}` | `chat.send` | Edit (sender, inside the edit window) |
| `DELETE /conversations/{id}/messages/{seq}` | `chat.send` | Delete (sender or owner); a tombstone stays |
| `POST /conversations/{id}/read` | `chat.read` | Move my read position forward |
| `POST /conversations/{id}/typing` | `chat.send` | A live "typing" notice, never stored |
| `GET /people?q=` | `chat.read` | Find tenant members by name |
| `GET /search?q=` | `chat.read` | Search my own conversations (folds alef, ya, ta marbuta, diacritics, digits) |

Live notices go to each member's own topic `user:{id}`: `chat.message`, `chat.message.changed`, `chat.read`,
`chat.conversation`, `chat.peer-read`, `chat.call`, `chat.group-call` and `chat.report-resolved`.

## Activity and system messages

| Route | Permission | What it does |
| --- | --- | --- |
| `GET /activity/badge` | `chat.read` | Chats with unread messages plus invitations waiting (the dock badge) |
| `GET /activity/notices` | `chat.read` | The "Waiting for you" notices |
| `POST /activity/heartbeat`, `GET /activity/presence` | `chat.read` | Presence among people I share a chat with |
| `POST /system/messages` | `chat.system` | A system message into a channel or group, by id or exact title (the call an Elsa HTTP step makes) |

## Calls

| Route | Permission |
| --- | --- |
| `GET /calls/ice`, `GET /calls/config` | `chat.call` |
| `POST /calls/signal` | `chat.call` |
| `POST /calls/room`, `POST /calls/guest-room` | `chat.call` |
| `GET /calls/history/{conversationId}` | `chat.call` |
| `POST /calls/webhook` | anonymous, tenant optional; the media server's signature is the credential |

Details are on [Calls](/modules/chat/calls/).

## Other organisations

| Route | Permission |
| --- | --- |
| `GET`/`PUT /external/policy` | `chat.manage` |
| `GET /external/me`, `GET /external/invitations` | `chat.read` |
| `PUT /external/me`, `POST /external/invitations`, `.../{id}/accept`, `.../decline`, `.../block` | `chat.send` |
| `POST /external/call-guests`, `GET /external/call-guests/{conversationId}`, `.../{id}/accept`, `.../{id}/decline`, `DELETE .../{id}`, `GET /external/call-invitations` | `chat.call` |

## Moderation, my data and encryption

| Route | Permission |
| --- | --- |
| `POST /conversations/{id}/messages/{seq}/report` | `chat.send` |
| `GET /moderation/reports`, `POST .../{id}/resolve`, `POST .../{id}/context` | `chat.audit` |
| `GET`/`POST /moderation/holds`, `POST .../{id}/release`, `POST .../{id}/export` | `chat.audit` |
| `GET /moderation/audit` | `chat.audit` |
| `GET /me/export`, `GET /me/reports` | `chat.read` |
| `POST /me/erase` | `chat.send` |
| `GET /encryption`, `POST /encryption/enable`, `POST /encryption/rotate` | `chat.manage` |

Accepting a chat with another organisation, a report from another organisation and a call signal also run as module
commands in the other tenant's scope. Those are never endpoints, a client cannot call them.
