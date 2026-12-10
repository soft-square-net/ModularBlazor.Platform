---
title: "The full script"
description: "Every scene in order: who signs in, what to click, what to say."
sidebar:
  order: 4
---

| # | Scene | Who | min |
| --- | --- | --- | --- |
| 1 | [The big picture: a whole newsroom on one platform](/demo/ch-01-intro/) | alfajr-admin | 2 |
| 2 | [Act as: travelling between colleagues](/demo/ch-02-actas/) | alfajr-admin | 3 |
| 3 | [Organization: structure and positions](/demo/ch-03-org/) | alfajr-admin | 3 |
| 4 | [Shifts: who is on duty](/demo/ch-04-shifts/) | manager | 3 |
| 5 | [Keywords and taxonomies](/demo/ch-05-keywords/) | designer | 3 |
| 6 | [Files and media](/demo/ch-06-files/) | writer | 4 |
| 7 | [NewsRoom: from idea to project](/demo/ch-07-newsroom/) | reporter | 5 |
| 8 | [Elsa workflows: decisions, deadlines, accountability](/demo/ch-08-workflows/) | moderator | 8 |
| 9 | [Content: writing, locks and review](/demo/ch-09-locks/) | desk | 4 |
| 10 | [Content Designer: one story, four layouts](/demo/ch-10-designer/) | designer | 5 |
| 11 | [DynamicFields: the story type and its fields](/demo/ch-11-dynamicfields/) | designer | 4 |
| 12 | [SEO](/demo/ch-12-seo/) | editor | 3 |
| 13 | [Search](/demo/ch-13-search/) | reporter | 3 |
| 14 | [AI assistance](/demo/ch-14-ai/) | alfajr-admin | 4 |
| 15 | [The public site](/demo/ch-15-site/) | desk | 4 |
| 16 | [Readers and newsletter](/demo/ch-16-readers/) | audience | 5 |
| 17 | [Ads Server](/demo/ch-17-ads/) | ads | 4 |
| 18 | [Archiving](/demo/ch-18-archiving/) | alfajr-admin | 3 |
| 19 | [Admin and layouts: modules and look](/demo/ch-19-admin/) | alfajr-admin | 3 |

## 1. The big picture: a whole newsroom on one platform

**Who:** `alfajr-admin` · **Screen:** `/`

1. Sign in as Laila Al-Mansour (alfajr-admin@modular.local), organisation alfajr.
2. Open the side menu and point at the modules.
3. Switch the language from the account menu and watch the layout mirror.

> This is Al-Fajr and its sport title. Every module installs and activates on its own.

> We will never sign out: we travel between colleagues with Act as.

## 2. Act as: travelling between colleagues

**Who:** `alfajr-admin` · **Screen:** `/impersonation`

1. Open Act as and read who can be acted as.
2. Pick Wafa Karim, give a reason, keep 30 minutes.
3. See the amber banner, then press Return to me.

> Everything done while acting is recorded as that person, acted by the admin.

> Nobody can act as another administrator.

## 3. Organization: structure and positions

**Who:** `alfajr-admin` · **Screen:** `/organization`

1. Open the tree: group, sector, newsdesk, sections.
2. Open Local News: people and positions.
3. Open Positions: a position carries rights for its unit only.

> One place defines who belongs where; shifts, approvals and rights follow it.

> Give someone a position and they get its rights in that unit only.

## 4. Shifts: who is on duty

**Who:** `manager` · **Screen:** `/shifts`

1. Act as Magdi Nasser and open Shifts.
2. Act as Wafa Karim and open My shifts: checked in as Writer.
3. The right to write comes from the shift role.

> Work goes to whoever is on shift; when it ends, so do their working rights.

## 5. Keywords and taxonomies

**Who:** `designer` · **Screen:** `/keywords`

1. Act as Hala Mansour and open Keywords.
2. Open a concept: preferred names per language and aliases.
3. Open Taxonomies.

> Keywords are the archive’s wealth: readers, search and ads find stories through them.

## 6. Files and media

**Who:** `writer` · **Screen:** `/files`

1. Act as Wafa Karim and open Files.
2. Open a press release with two versions.
3. Open Media: description, rights, keywords.

> The file explorer is the only place to upload and download; other modules open it to pick a file.

## 7. NewsRoom: from idea to project

**Who:** `reporter` · **Screen:** `/newsroom/proposals`

1. Act as Youssef: New proposal for Local News, submit.
2. Act as Mona: the moderation queue.
3. Open one proposal, choose the post kind and workflow, approve.
4. Open Projects: stage and end time.

> Every story has an owner, a stage and a deadline.

## 8. Elsa workflows: decisions, deadlines, accountability

**Who:** `moderator` · **Screen:** `/my-work`

1. Act as Mona: My work, answer the Hand in task.
2. Act as Rana: approve the review task.
3. Act as Dina: publish, schedule or send back with a reason.
4. Open a task as the wrong person: refused.
5. The sport task is overdue: flagged, never auto-published.
6. Open Elsa Studio.

> The process is drawn, not hard-coded; every step is traceable.

## 9. Content: writing, locks and review

**Who:** `desk` · **Screen:** `/contents/posts/{locked}`

1. Act as Wafa: the bakery story is locked to her.
2. Act as Dina: the banner says who holds the lock.
3. Open a published post: the history.

> Writers write, reviewers review, the desk publishes, the record shows who did what.

## 10. Content Designer: one story, four layouts

**Who:** `designer` · **Screen:** `/contentdesigner/studio/{post}`

1. Act as Hala: open the festival story in the studio.
2. Switch Mobile, Desktop, AMP, App.
3. Move the picture and watch the checks.
4. Save as a template and publish the design.

> Editors lay out stories without a developer; the checks keep pages valid and fast.

## 11. DynamicFields: the story type and its fields

**Who:** `designer` · **Screen:** `/dynamicfields`

1. Open DynamicFields: the story kind.
2. Open the builder: add a field and preview the form.
3. Point at the displays and validation.

> Every content type is designed in the UI; form, display and JSON-LD come from it.

## 12. SEO

**Who:** `editor` · **Screen:** `/seo/policy`

1. Act as Ehab: the SEO policy.
2. Redirects: a 301.
3. Open a post and read the SEO panel.

> Rules apply before publishing, not after.

## 13. Search

**Who:** `reporter` · **Screen:** `/search`

1. Act as Youssef, open Search, type Corniche.
2. Try Arabic spelling variants.
3. Open Similar.

> Text and semantic search over everything, respecting each user’s rights.

## 14. AI assistance

**Who:** `alfajr-admin` · **Screen:** `/ai`

1. Act as Wafa: ask AI to suggest a headline.
2. Open the privacy page.
3. As admin: providers and usage.

> AI proposes; a human decides. Needs a local Ollama; without it the screens say unavailable.

## 15. The public site

**Who:** `desk` · **Screen:** `site:{story}`

1. Open the story from the links page.
2. View source: JSON-LD, hreflang, AMP.
3. Change the design and publish; refresh.

> What is published in the studio shows up at once with structured data.

## 16. Readers and newsletter

**Who:** `audience` · **Screen:** `/readers`

1. Act as Nadine, open Readers.
2. Subscribe on the public site.
3. Open Mailpit: confirm.
4. Open Audience: subscriber and consents.
5. Send a breaking alert.

> No pre-ticked consent; no IP or device data; wording is a draft not yet lawyer-approved.

## 17. Ads Server

**Who:** `ads` · **Screen:** `/ads`

1. Act as Tarek: open Ads.
2. Slots, pricing, history.
3. The ad slot in a story.

> Ads is a module like the others: slots are defined in the UI and appear on the site.

## 18. Archiving

**Who:** `alfajr-admin` · **Screen:** `/archiving`

1. Open Archiving: the record and its snapshots.
2. Open a snapshot.
3. Retention and legal hold.

> Everything published is kept as it appeared at publish time.

## 19. Admin and layouts: modules and look

**Who:** `alfajr-admin` · **Screen:** `/`

1. Host modules and client modules: all active.
2. Menus, layouts, branding.
3. Closing.

> Every module is bought or built on its own and joins without touching the rest.
