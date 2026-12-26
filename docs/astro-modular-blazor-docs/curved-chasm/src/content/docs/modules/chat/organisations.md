---
title: Chats with other organisations
description: How chats between tenants work (handles, invitations, the tenant policy, the copy in each database, the outbox), how to try it in the playground, and what is not built.
sidebar:
  label: Other organisations
  order: 6
---

:::note[Source]
Read from `ModularBlazor.Module.Chat` `main`: `README.md`, `ExternalUseCases.cs`, `ExternalPeers.cs` and
`ExternalCallGuestUseCases.cs`.
:::

Off by default. An administrator (`chat.manage`) switches it on for the tenant with `PUT /external/policy`: open, an allow
list, or a deny list of tenants. The policy also holds the flags `AllowCalls` and `AllowGroupCalls` (both default off, both
needed on each side), see [Calls](/modules/chat/calls/).

## Finding people

- A person chooses a **handle** (3 to 30 characters: `a-z`, `0-9`, `.`, `_`, `-`) and whether others may find them
  (`PUT /external/me`). The handle is unique across tenants.
- Someone invites by the exact handle (`POST /external/invitations`, a note up to 200 characters, no links). The answer is
  always the same 202 text, whether or not anyone was reached. At most 10 invitations an hour.
- The module asks the other active tenants through its own `IExternalPeers` seam (a tenant scope each, never an endpoint).
- Email is not searched: the platform has no cross-tenant email lookup. Handle only.
- The recipient accepts, declines or blocks (`POST /external/invitations/{id}/accept|decline|block`).

## The chat

Accepting makes a copy of the chat in each tenant's own database (key `x:{pair}`). Text only: no attachments across
organisations. Messages, edits and deletes are pushed by message id (safe to repeat). What cannot be delivered stays
pending and the `ExternalOutbox` job retries every minute. The receiver checks that the sender is the recorded peer and that
its own policy still allows the sender's tenant. Each organisation encrypts its own copy when encryption is on.

A report on a message of the other organisation reaches that organisation's moderators, and its outcome comes back, see
[Moderation, data and encryption](/modules/chat/moderation/).

## Trying it in the playground

There is no seed: a pair needs real user ids, which exist only after sign-in.

1. Sign in on `http://localhost:5070` (tenant `acme`, `acme-admin@modular.local`), open **Chat** and its **Other
   organisations** tab. Switch **Allow chats with other organisations** on and save.
2. Pick a handle, tick the find-me box and save.
3. Sign in again with tenant `globex` as `editor@modular.local` (a member of both tenants, with `chat.*` in `globex`),
   switch the rule on there, and invite the `acme` handle.
4. As the `acme` admin accept the invitation. The chat opens in both lists, marked with the other organisation's name.

## Not verified

Only steps 1 and 2 (the tab, its forms and a pending invitation loading in `acme`) were checked in the in-app browser, on
2026-12-23. Steps 3 and 4 were not walked through.
