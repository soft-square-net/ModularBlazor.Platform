---
title: Chat moderation, data and encryption
description: Reports, moderator context reads, legal holds, the audit log, My data export and erase, and per-tenant encryption at rest with key rotation.
sidebar:
  label: Moderation, data and encryption
  order: 7
---

:::note[Source]
Read from `ModularBlazor.Module.Chat` `main`: `README.md`, `ModerationUseCases.cs`, `EncryptionUseCases.cs`,
`ChatDataInterceptor.cs` and `docs/encryption-at-rest-design.md`.
:::

## Reports

A member reports another member's message (`POST /conversations/{id}/messages/{seq}/report`, `chat.send`) with a reason
(spam, abuse, harassment, illegal, other) and a note. Once per person and message, and at most `Chat:MaxReportsPerHour`
new reports an hour (then 409). The text is copied into the report, so deleting the message later does not empty it.

- **My reports** (`GET /me/reports`): the status (open, dismissed, removed). When a moderator resolves one, the reporter gets
  a live notice (`chat.report-resolved`) and sees the outcome under "My data". The reporter is never told who else was
  involved.
- **Across organisations:** reporting a message of the other organisation also sends the report to that organisation's
  moderators. They store their own copy of the text and see the reporter only as "another organisation". Removal there
  tombstones only their copy. Their outcome (`dismissed` or `removed`, nothing more) comes back to your report. Both
  directions are best effort: if the other organisation is down, the local report stays and nothing is retried.

## Moderators (`chat.audit`)

- `GET /moderation/reports` and `POST /moderation/reports/{id}/resolve` (`dismiss` or `remove`; removal tombstones this
  organisation's copy, a partner keeps theirs).
- `POST /moderation/reports/{id}/context`: up to 5 messages before and after the reported one. **Needs a stated reason** and
  is audited. Moderators cannot browse chats, only read around a report.
- **Legal holds** (`/moderation/holds`): freeze a person's messages or a whole conversation, with a reason. While active,
  the people involved cannot edit or delete the held messages (409), a moderator cannot remove them, retention skips them
  and an erase request for them waits. `POST /moderation/holds/{id}/export` (needs a reason, audited as `hold.export`)
  returns an active conversation hold as JSON, up to 50,000 messages (`truncated` says if more exist). A person's hold
  cannot be exported this way.
- **Audit log** (`GET /moderation/audit`): every context read, removal, dismissal, hold, release and erasure, with who and
  why, plus colleague invitations to calls with another organisation (`callguest.propose`, `.accept`, `.decline`,
  `.remove`).

## My data

`GET /me/export` downloads the messages you wrote as JSON. `POST /me/erase` removes them the way deleting does (a tombstone
stays, a partner's copy follows through the outbox). Messages under a hold are skipped and the request stays pending; the
retention job finishes it after the hold is released.

## Encryption at rest

Off by default, per tenant. An administrator (`chat.manage`) switches it on with `POST /encryption/enable`;
`GET /encryption` shows the state and how many older messages are still clear text. There is no way back.

- Message text, attachment lists, conversation previews and report copies are stored sealed (AES-256-GCM, authenticated
  with the tenant and the field name). Use cases and the API see clear text: `ChatDataInterceptor` seals on save and opens
  on read. A background job seals what was written before the switch.
- The data key comes from the host (`ITenantDataKeys`, platform `1.0.0-preview.45` or later) and is stored wrapped.
  **If the host's key ring is lost, sealed data cannot be read.** Back the key ring up with the database.
- Sealed text cannot be searched in the database, so search covers the newest `Chat:EncryptedSearchWindow` messages.
- **Rotation:** `POST /encryption/rotate` makes a new key; new values use it at once and the job re-seals older data. Allowed
  only when the previous sealing is done. Old keys are kept and never retired. Other replicas switch within a minute.
- Not built: switching it off, retiring old keys.
- Fixed on 2026-12-24 (PR 34): the interceptor now runs on the module's own EF provider, and Oracle text columns are
  handled. Encryption against a real production database of each provider has not been checked here.
