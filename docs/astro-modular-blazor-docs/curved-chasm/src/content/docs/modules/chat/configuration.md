---
title: Chat settings
description: Every Chat setting with its default (paging, editing, retention, notices, mail digest, reports, presence, calls and TURN, the LiveKit media server, encryption search), and how they are changed.
sidebar:
  label: Settings
  order: 3
---

:::note[Source]
Read from `ModularBlazor.Module.Chat` `main`: `ChatOptions.cs` (section `Chat`) and `ChatModule.cs`.
:::

The settings are in the section `Chat`. The manifest only seeds `Chat:MaxPageSize`; every other key has the default shown
here. Change them on the Host Modules page.

| Key | Default | Meaning |
| --- | --- | --- |
| `Chat:MaxPageSize` | `100` | Largest page a list or search returns. |
| `Chat:EditWindowMinutes` | `15` | How long the sender can edit a message. |
| `Chat:RetentionDays` | `0` | Messages older than this lose their text, mentions and file links (a tombstone stays). `0` keeps everything. |
| `Chat:RetentionInterval` | `06:00:00` | How often the retention job runs (every active tenant, batches of 500). Messages under a hold are skipped. |
| `Chat:NoticeAfterMinutes` | `10` | How long a chat's newest message stays unread before a notice is made. |
| `Chat:NoticeInterval` | `00:02:00` | How often the notice job runs. Zero or less switches notices and the mail digest off. |
| `Chat:MailDigest` | `false` | One mail per person per pass for new notices (kind `chat.unread`; nothing is sent when the tenant has no mail server). |
| `Chat:MaxReportsPerHour` | `20` | Most new reports one person can make in an hour. `0` switches the limit off. |
| `Chat:PresenceSeconds` | `75` | Seconds a heartbeat keeps a person online. |
| `Chat:EncryptedSearchWindow` | `1000` | For an encrypting tenant, how many of the newest messages the search looks through. |

## Calls

| Key | Default | Meaning |
| --- | --- | --- |
| `Chat:CallsEnabled` | `true` | Switches audio and video calls on. |
| `Chat:StunUrls`, `Chat:TurnUrls` | empty | ICE servers handed to the browser. With none, calls work on one machine or one network only. |
| `Chat:TurnSecret` | none | The coturn `static-auth-secret`. Never sent to a browser. Keep it in the host's secrets. |
| `Chat:TurnMinutes` | `60` | Life of a TURN credential. |
| `Chat:RingSeconds` | `45` | How long a call rings before the caller gives up. |
| `Chat:SfuUrl` | none | The media server as the browser reaches it, such as `wss://sfu.example.org`. Empty: group calls are off. |
| `Chat:SfuApiKey`, `Chat:SfuApiSecret` | none | The media server's key and secret (they sign join tokens and check its webhooks). Keep the secret in the host's secrets. |
| `Chat:SfuTokenMinutes` | `10` | Life of a join token. |
| `Chat:GroupCallRingLimit` | `200` | The most members a group or channel can have and still ring everybody. |

Group calls are on only when calls are enabled and the three `Sfu` values are all set.

## Per tenant (not settings)

The rule for chats with other organisations and the encryption switch are stored per tenant and changed through the API
and the page, see [Chats with other organisations](/modules/chat/organisations/) and
[Moderation, data and encryption](/modules/chat/moderation/).

## Stored settings of the client module

The client-modules catalog stores a module's settings (styles, scripts, routes) when it is first installed. A later change
to an attribute, for example a new script, does not reach an existing install until the module is uploaded again. Calls and
the data download need `call.js`.
