---
title: Social permissions, roles and scopes
description: "Social's eleven permissions, the routes each guards, the workflow identity that confirms approvals, and the anonymous legal callbacks."
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Social` `main` (`9cd1085`): `SocialPermissions.cs`, the README route table and
`LegalEndpoints.cs`. Not run.
:::

Granted by tenant administrators. The module is tenant-bound: sign in to a tenant to use it.

## Permissions

| Permission | Allows |
| --- | --- |
| `social.accounts.manage` | Connect and disconnect accounts, choose who may post to each, register a tenant's own app. Never held while acting as another user |
| `social.publish` | Preview the teaser, post a story, delete such a post, send, schedule, cancel or submit a draft, make video drafts. Also limited per account by its poster list |
| `social.analytics.read` | Read the post history |
| `social.rules.manage` | Create, change and delete the rules that make drafts |
| `social.posts.approve` | The **decision permission** of the approval workflow: whoever holds it in the story's unit is asked to approve or reject. Granted to people |
| `social.workflow.command` | The workflow **identity's** permission: it confirms submissions and sends the decisions. Granted to the workflow service, never to a person (blocked while acting) |
| `social.embeds.read` | Read the embed address and snippet of a story's YouTube videos, for modules that show a video |
| `social.stats.read` | Read the numbers the networks gave for posts, and the totals per story |
| `social.comments.read` | Read the stored comments. **They hold commenters' display names, which are personal data: grant it narrowly** |
| `social.settings.read` | Read the readiness and the Settings page |
| `social.settings.manage` | Change the platform apps' contact mailbox. Blocked while acting as another user |

## Routes

All under `/api/social`.

| Route | Needs |
| --- | --- |
| `GET /readiness` | any of `settings.read`, `accounts.manage`, `publish` |
| `GET /accounts` | `accounts.manage`, `publish`, `settings.read` or `analytics.read` |
| `POST /accounts/telegram`, `/accounts/{network}/start`, `.../complete`, `.../select`, `PUT /accounts/{id}/posters`, `DELETE /accounts/{id}` | `social.accounts.manage` |
| `GET /apps`, `PUT /apps/{network}`, `DELETE /apps/{network}` | `social.accounts.manage` (`GET` also `settings.read`) |
| `GET /teaser`, `POST /posts`, `DELETE /posts/{id}`, `POST /posts/{id}/send`, `/schedule`, `/cancel`, `/submit` | `social.publish` |
| `GET /posts` | `publish` or `analytics.read` |
| `GET /videos`, `GET /videos/{postId}` | `publish` or `analytics.read` |
| `POST /videos`, `PUT /videos/{postId}` | `social.publish` |
| `GET /videos/embeds?storyId=` | `embeds.read`, `publish` or `analytics.read` |
| `GET /stats?storyId=`, `GET /stats/posts/{postId}` | `social.stats.read` |
| `POST /stats/posts/{postId}/refresh` | `social.publish` |
| `GET /stats/posts/{postId}/comments` | `social.comments.read` |
| `DELETE /stats/posts/{postId}/comments` | `comments.read` or `publish` |
| `GET /settings` | `settings.read` or `settings.manage`; `PUT /settings`: `social.settings.manage` |
| `GET /rules` | `social.rules.manage` or `accounts.manage` |
| `POST`, `PUT`, `DELETE /rules...` | `social.rules.manage` |
| `POST /workflow/posts/{id}/confirm-submitted`, `/approve-approvers`, `/reject-approvers`, `/approve`, `/reject` | `social.workflow.command`. The workflow engine's routes: not for people, not in the OpenAPI document or the client |

`{network}` is `facebook`, `youtube`, `x`, `instagram`, `linkedin` or `tiktok`; the exact start, complete and select
routes per network are in [Setting it up](/modules/social/setup/).

## Anonymous routes

These carry no sign-in, because the networks and readers call them. They answer under `/api/social/legal` on the
organization's primary domain (see [Legal pages and deletion](/modules/social/legal/)).

| Route | Protection |
| --- | --- |
| `GET /legal/privacy`, `/terms`, `/data-deletion`, `/data-deletion/status?code=` | Public pages. The status lookup needs a 32-digit hexadecimal code |
| `POST /legal/meta/data-deletion`, `/meta/deauthorize` | The `signed_request` is checked with HMAC-SHA256 and `Social:Facebook:AppSecret` before it is read |
| `POST /legal/tiktok/webhook` | The `TikTok-Signature` header is checked (HMAC-SHA256 over timestamp and body) and a timestamp more than 300 seconds off is refused |

## Roles and the workflow identity

The module declares no roles. Approval uses two grants that are not the same kind:

- The **approvers** hold `social.posts.approve` on the **unit** of the story (grants on an ancestor unit cover it). The
  person who submitted the post is excluded unless the rule says the author may approve.
- The **workflow identity** (the client of the `social` domain in `Workflows:Domains:social`) holds
  `social.workflow.command` in the tenant. Without it the engine's calls are refused.
