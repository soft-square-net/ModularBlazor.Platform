---
title: Chat calls
description: One-to-one WebRTC calls, group calls on a self-hosted LiveKit server, calls with another organisation, TURN and media server setup, and what was never tried on a device.
sidebar:
  label: Calls
  order: 5
---

:::note[Source]
Read from `ModularBlazor.Module.Chat` `main`: `README.md`, `ChatOptions.cs`, `CallUseCases.cs`, `GroupCallUseCases.cs`,
`ExternalCallGuestUseCases.cs`, `docs/group-calls-design.md` and `docs/cross-tenant-group-calls-design.md`. Permission for
all of it: `chat.call`.
:::

## One to one (same tenant)

Started from a direct chat (phone and camera buttons). It is WebRTC: the page signals through `POST /calls/signal`
(`ring`, `accept`, `decline`, `hangup`, `busy`, `offer`, `answer`, `candidate`), relayed on the other person's live topic as
`chat.call`. Nothing is stored and the server never sees the media. `GET /calls/ice` returns the STUN and TURN servers.
The browser asks for the microphone and camera only when someone starts or accepts a call; `wwwroot/call.js` owns the
browser objects.

- One call at a time per person (a second ring gets `busy`). An unanswered call stops after `Chat:RingSeconds`. A signal is
  capped at 16 KB.
- Without STUN or TURN servers, calls work on one machine or one network only. For real networks run your own **coturn**
  with `use-auth-secret` and set `Chat:TurnUrls` and `Chat:TurnSecret` to its `static-auth-secret`. The module makes
  time-limited credentials per request; the secret never reaches a browser. No third-party service is required.
- No recording, no screen sharing, and no ringing when the Chat page is not open.

## Group calls (groups and channels)

Groups and channels of one organisation call each other on a self-hosted **LiveKit** media server (Apache-2.0).

- Set `Chat:SfuUrl`, `Chat:SfuApiKey` and `Chat:SfuApiSecret`. Empty: the group call buttons are hidden and
  `POST /calls/room` answers 403.
- `POST /calls/room` checks the person is a member, then returns the server address and a join token for that one room
  (valid `Chat:SfuTokenMinutes`; group owners also get the right to mute and remove people). The module is the only door:
  the media server has no accounts.
- Starting with `ring: true` sends a `chat.group-call` notice (Join or Ignore, gone after 60 seconds) to the other members.
- The media server posts room events to `POST /api/chat/calls/webhook`. The request is anonymous and without a tenant: its
  signature, made with the API secret, is the proof, and the tenant comes from the room name. Point the server's webhook
  at that URL with the same key and secret. `GET /calls/history/{conversationId}` lists the latest calls (who started,
  when, how long, most people at once).
- The LiveKit client library is loaded on the first group call. Nothing is recorded or stored on the media server.

## Calls with another organisation

Three switches must all be on, on **both** sides: the tenant's rule for chats, **`AllowCalls`** (one-to-one) and
**`AllowGroupCalls`** (group). Both flags default to off. See
[Chats with other organisations](/modules/chat/organisations/).

- **One to one:** the signal travels through the module's single door between tenants, which checks the recorded peer, both
  policies and the block list. Calls are **relay only**: `GET /calls/ice?external=true` returns TURN with no STUN, and the
  browser uses `iceTransportPolicy: "relay"`, so neither person learns the other's network address. Without a configured
  TURN server these calls are refused on both ends.
- **Group calls:** one shared room named for the pair, hosted by the organisation with the smaller tenant id (the host signs
  tokens for both sides; the guest side never gets admin rights). Starting rings the other person. Either pair member can
  propose up to 5 colleagues at a time (10 per chat); the other organisation's pair member accepts or declines, and an
  accepted colleague joins with `POST /calls/guest-room`. A colleague's own block list counts. Participant tiles show the
  organisation after the name.
- **History in both organisations:** when the room ends the host hands the finished call to the other organisation, and
  keeps it marked as waiting and retries every minute while the other side is down.
- Colleague invitations, acceptances, declines and removals are written to the audit log.

## Not verified

No call of any kind was placed on a real device or against a real LiveKit or coturn server. Token, signature, credential,
policy and handover code is unit tested only. The playground starts a LiveKit container with a placeholder key that exists
only there (`Playground:Sfu=off` skips it).
