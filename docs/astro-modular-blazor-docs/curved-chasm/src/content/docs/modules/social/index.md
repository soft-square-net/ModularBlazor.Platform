---
title: Social
description: "The Social runtime module: post a published story to Telegram, Facebook, YouTube, X, Instagram, LinkedIn and TikTok by hand or from rules, with approval, a scheduler, numbers and legal pages. No real network call has ever been made."
---

:::caution[Never run against a real network]
**No call to Telegram, Facebook, Instagram, YouTube, X, LinkedIn or TikTok has ever been made.** Every network client is
tested against a hand-written HTTP handler, and the request shapes, scopes, limits and quotas come from documentation
knowledge, not from observation. The Razor pages compile and their texts are checked, but were not opened in a browser, and
the approval workflow was never run in a real Elsa host. Treat all of it as unproven until a test account has posted.
:::

**Social** (repository
[`ModularBlazor.Module.Social`](https://github.com/soft-square-net/ModularBlazor.Module.Social), module id `social`,
schema `social`) lets a newsroom connect its accounts on the social networks and post its published stories to them, with an
editable teaser, keeping the result. Pull requests 1 to 16 are on `main` (2026-12-21 to 2026-12-23). The repository is
public.

| Network | What is posted | Notes |
| --- | --- | --- |
| Telegram | Text with the story link | A channel; a bot token. No numbers (the Bot API gives none) |
| Facebook | A link post, or a photo with a caption (`Social:Facebook:PostMode`) | A Page, through OAuth |
| Instagram | An image post with a caption | Needs a public https image on an allowed host. No delete through the API |
| YouTube | A video uploaded in chunks, resumable | Videos only. Private until Google audits the API project |
| X | The teaser and the link on its own line | The monthly spend cap is `0` by default, which blocks posting |
| LinkedIn | Text and the link as an article card | A Page the member administers |
| TikTok | A video | Videos only. Sent private until the app is audited |

## What it does

- **Post now** (`/social/post-now`): preview the teaser, the link, the lead image and the character count per network, edit
  the text, send. One post per story version, network and account: sending again returns the first post.
- **Rules and drafts** (`/social/rules`): when Content publishes a story, each matching rule makes a draft. A person sends,
  edits, schedules or cancels it from **Posts** (`/social/queue`). Rules never send anything by themselves. See
  [Approval and rules](/modules/social/approval/).
- **Approval:** a rule can require that an approver decides the draft first, in a workflow run by Elsa. The rejection
  reason is typed in a second question. See [Approval and rules](/modules/social/approval/).
- **Scheduler:** scheduled posts go out from a hosted service with a lease per post, so two replicas never send the same one.
- **Tournament results:** a recorded match result can make a draft with the score and a link to the match's own page on the
  site. See [Approval and rules](/modules/social/approval/#tournament-results-as-a-source).
- **Numbers and comments** (`/social/stats/{storyId}`): a poller reads views, likes, shares and comment counts back
  (YouTube and Facebook only), and stores comments read only.
- **Legal pages and deletion:** public privacy, terms and data-deletion pages, Meta's data-deletion and deauthorize
  callbacks, and TikTok's removal webhook. See [Legal pages and deletion](/modules/social/legal/).
- **Bring your own app:** a tenant can register its own client id and secret for YouTube, X, LinkedIn or TikTok.

## Pages in the app

The client module adds a **Social** menu group. Each link shows for those who hold one of its permissions.

| Page | Route | Shown for |
| --- | --- | --- |
| Posts | `/social/queue` | `social.publish`, `social.analytics.read` |
| Post now | `/social/post-now` | `social.publish` |
| YouTube videos | `/social/videos` | `social.publish`, `social.analytics.read` |
| Numbers and comments | `/social/stats` | `social.stats.read`, `social.comments.read` |
| Posting rules | `/social/rules` | `social.rules.manage` |
| Accounts | `/social/accounts` | `social.accounts.manage`, `social.settings.read` |
| Settings | `/social/settings` | `social.settings.read`, `social.settings.manage` |

There are also the OAuth callback pages `/social/oauth/{network}`. Texts are in Arabic (the default, right to left) and
English.

## Post now: language

The language list on **Post now** starts with the story's own language, then its translations, and keeps that order when
the preview is switched. A story with no translation still gets a rule draft: Social reads the story from Content to learn
its original language, and a rule with no language set drafts in that language (a rule listing `ar,en` picks `ar` for an
Arabic original).

## Where to read next

- [Permissions](/modules/social/permissions/)
- [Setting it up](/modules/social/setup/): settings, the legal-entity gate, platform apps, installing.
- [Approval and rules](/modules/social/approval/)
- [Legal pages and deletion](/modules/social/legal/)

:::note[Source]
Read from `ModularBlazor.Module.Social` `main` at `9cd1085` (pull request 16): the README, `SocialPermissions.cs`,
`SocialModule.cs`, `ModuleInfo.cs`, `Networks.cs` and the legal endpoints. The module was not run while writing these pages.
:::
