---
title: My desk and corrections
description: "The simple editor's start page in Contents: tasks by what to do next, new posts with a title, category and kind, one-step Approve and publish, task deadlines, and asking for a correction of a published post."
sidebar:
  label: My desk and corrections
---

:::note[Source]
Read from `ModularBlazor.Module.Content` `main` (README "My desk" and PRs #105, #106, #107, #109, #113): checked against the README and the pull requests, not by running the pages here. The authors tried it in the Arabic demo (right to left, phone width); migrations were run on PostgreSQL, SQL Server, MySQL and Oracle. Not checked: a post owned by a running workflow in the browser, screen readers.
:::

**My desk** (`/contents/desk`, menu item "My desk", for `content.author`) is the start page of the simple editor. To make it the home page of the people who have it, name it in the host's `Shell:HomePage`.

## What the desk shows

The user's posts and tasks, grouped by what they have to do next:

- came back to me, with what the reviewer asked for;
- tasks, by deadline;
- drafts;
- waiting for others, with who has them;
- published in the last 7 days.

**New post** asks only for a title, a category and a kind. The new post opens in the Content Designer's **Writer** view (`contentdesigner/studio-new/{id}?workspace=writer&returnTo=contents/desk`) when that module is in the user's menu, otherwise on its own page. A kind goes by the name the tenant gave it on the **Content types** page in the user's language, else by its field's title.

A new post starts with what the module knows: a kind with an `author` value gets the display name of the person who made it, and `datePublished` gets the time it was made, in the time zone of the server (set `TZ` in a container, because pages show the clock time as written). While nobody changed that time, the first publication replaces it.

## Review and publish in one step

Someone who reviews or publishes gets two more groups first: **Waiting for your review** (assigned to them, then what nobody has yet) and **Ready to publish**. On the post one button does the rest: **Approve and publish**, or **Approve** for a user who may not publish. The API says who gets it (`actions.approveInOne`, `actions.approveAndPublish`): only a user who may take every step from there, and never a post in another reviewer's hands.

No rule is relaxed. The page takes the same steps as before, one by one (accept, assign to me, approve, publish); each is checked and kept in the history, and a step that is refused leaves the post where the step before it put it.

## Task deadlines

A deadline outside a workflow: `dueAt` on `POST /contents/{id}/assign`, and `PUT /contents/{id}/due` (a null value removes it), for the same people who may assign. The content page has the field.

## A mistake in a published post

A writer cannot edit a post once it is published. The post page lets the writer (the owner only) **Ask for a correction** and say what is wrong: `POST /posts/{id}/correction { version, note }`.

Whoever may publish the post (`content.publish` on its scopes) is told at once (a live notice and a decision task in My work, `content:decision:correction-{postId}`) and answers on the post page or in the platform's decision dialog: `POST /posts/{id}/correction/answer { version, accept, note? }`.

| Answer | Result |
| --- | --- |
| Send it back to be corrected | The post goes to its writer as `Returned`, then through the usual review |
| Decline, with a reason (500 characters at most) | The post stays as it is, and the writer may ask again |

- Readers keep the published version until a corrected one is published.
- The writer sees the request and its answer on My desk. Whoever may publish has the group **Corrections asked for** (`GET /posts?view=Corrections`).
- Publishing the post again, sending it back or taking it down closes the request. A post whose workflow is still running cannot have a correction asked for.
- Someone whose publish right covers the whole tenant gets no live notice (the platform's rule) and sees the request on My desk.
- API additions: `correction` on posts, `actions.askCorrection` and `actions.answerCorrection`, and the platform's `/decisions/{id}` routes. There is no new post state; the database gained four nullable columns on posts.
- `Module.Content` and `WebApi.Modules.Content.Client` must be installed together, or the post page fails.

See also [Contents](/modules/contents/) and [permissions](/modules/contents/permissions/), and [Decision tasks](/backend/decision-tasks/).
