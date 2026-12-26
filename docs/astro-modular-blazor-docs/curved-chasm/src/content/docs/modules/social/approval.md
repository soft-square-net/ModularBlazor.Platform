---
title: Approval and rules
description: "How Social turns published stories and recorded match results into drafts, the Elsa approval workflow with its typed rejection reason, the scheduler, and the links drafts carry to the story or the match page."
sidebar:
  label: Approval and rules
---

:::caution[Tested with fakes only]
The approval flow is tested with a faked access scope, a faked workflow identity and in-memory SQLite. No Elsa engine ran
the `social-post-approval` definition, no real approvers route call was made and no event bus delivered an event. No real
network was ever called.
:::

## Rules and drafts

The module subscribes to `content.post-published.v1`, `content.post-updated.v1` and `content.post-unpublished.v1`, and
reads only `publicId`, `version`, `categories`, `unitPath`, `languages` and `postKind` from them.

A **rule** names an account and optional filters: languages (in order of preference; empty: the story's first), sections
(unit paths, matched at or below, whole segments only) and categories (any one). Its text template is `{title}` plus what the
editor adds. Rules never send anything.

| Event | Result |
| --- | --- |
| Published | One `Draft` per matching enabled rule, story version, network and account. A repeated event, two rules for one account, or a version already posted by hand make one draft or none. The account must be connected |
| Updated | Unsent drafts and scheduled posts are flagged "the story changed: check the text". A posted one is left alone |
| Unpublished | Every post of the story is flagged, kept and **never deleted on the network**. A scheduled one goes back to `Draft`. A flagged post cannot be sent |

A rule for an Instagram account makes no draft for a story without a public https image on an allowed host, and audits
`rule.skipped` with the reason.

Draft states: `Draft`, `PendingApproval`, `Approved`, `Scheduled`, `Posting`, `Posted`, `Failed`, `Cancelled`, `Deleted`.

### Scheduler

A hosted service visits each active tenant every `PollSeconds` and sends the due scheduled posts. A post is claimed under
a lease (`Version` is the concurrency token), so a crashed replica's post is taken over after `LeaseSeconds`. A failure that
may pass (unavailable, rate limited) is rescheduled up to `MaxAttempts`; a rejection or a token problem fails at once. A post
stuck in `Posting` after a crash is not retried: a person decides.

## Approval

A rule has **Requires approval** (default on) and **The author may approve** (default off). A draft of a rule that needs
approval is born `PendingApproval`. A draft that was rejected, failed or cancelled is put to approval again with
`POST /posts/{id}/submit`.

- Approved: it can be sent or scheduled. Changing the text of an approved or scheduled post takes the approval back.
- A pending post cannot be edited, only cancelled. Post now is a person's direct act and is not subject to approval.
- A story with no unit has no scope to find approvers in: its draft stays an unsubmitted `Draft` that cannot be sent. Give
  the story a unit, or turn approval off for that rule.

### How it runs

It uses the platform's workflow-provider contract. The manifest declares the domain `social`, the record type `post`
(`social:post:{id}`), the start event `submitted` and the actions `approve` and `reject`, each with the decision permission
`social.posts.approve`.

1. The module saves the post as `PendingApproval` and, in the same save, publishes `social.workflow-signal.v1`.
2. The engine calls `POST /api/social/workflow/posts/{id}/confirm-submitted` as the `social` identity. The module answers
   from its own data and names the definition (`Social:Approval:Definition`) and the post's `version`.
3. The run asks "approvers of this record". The module's approvers route answers with the scope `unit:{story unit}` (the id
   in its 32-digit form **without dashes**) and excludes the person who submitted the post, unless the rule allows it.
4. The engine sends `approve` or `reject`. The module refuses a decision for another version of the post (409), for a post no
   longer waiting, and for the author when the rule says so (403). A repeated command id gets the same answer. It audits
   `post.approved` or `post.rejected` naming the person.

### The shipped definition

`social-post-approval` ships with the module (`Workflows/social-post-approval.v2.json`, named in `DefaultWorkflows`). Version 2
replaced version 1, which demanded a reason when approving too. Runs already started on version 1 stay on it. A released file
never changes: a different flow is a new file with the next version.

Flow: **Start**, then an *Ask user* step with the choices `approve` and `reject` (English and Arabic text), then either
the provider step `social.approve`, or, after `reject`, a second *Ask user* step `reason` and the step `social.reject`.

### The typed reason

The reason is asked **only after the person chose reject**. The second question has a required `reason` field, 3 to 1,000
characters. Module.Elsa puts the answered field into the command's `input.reason` and refuses the command if it is missing,
and the platform's input check refuses a missing, blank or over-long reason with a 400.

The module keeps it as plain text: control characters removed, trimmed, cut to 1,000 characters (never inside a surrogate
pair). If nothing is left, the old fixed Arabic or English text is used. It is stored on the post and shown on the Posts page
as text, so markup typed there is displayed, never run. A rejected post goes back to `Draft` with the reason, who rejected it
and when.

**Unverified:** that Elsa publishes the definition with the empty `reason` input of the reject step. It was read from
Module.Elsa's documentation and its provider-step validation only.

### Setting it up

All outside this repository: `Elsa:Providers:social = social`; the domain's own identity in
`Workflows:Domains:social:ClientId` and `ClientSecret`; the identity granted `social.workflow.command` in the tenant; and the
approvers granted `social.posts.approve` on their units. See [Permissions](/modules/social/permissions/) and
[Elsa](/modules/elsa/).

A post cancelled while pending withdraws the module's side only: the engine's run faults at its next command, since there is
no `withdrawn` signal yet.

## Tournament results as a source

A rule has a **source**: a published story (the default) or a **recorded match result** from Module.Tournament. The module
also subscribes to `tournament.result-recorded.v1` and `tournament.result-cleared.v1`. Module.Tournament is optional:
nothing arrives without it, and Social reads the events with its own record.

- A tournament rule has exactly one `tournamentId` (no "all tournaments" rule), no sections or categories, and its first
  language (empty: Arabic).
- A recorded result makes a **draft**, never a post, once per result version, network and account. The text is the rule's
  template with `{home}`, `{away}` and `{score}` (default `{home} {score} {away}`; `{score}` is required). The score sits in
  a left-to-right isolate so the digits keep their order between Arabic names, and extra time or a shoot-out is written after it.
- The event has no team names, so the module reads them from Tournament's anonymous public API through the gateway.
- A corrected score is a new version: a new draft, and earlier unsent drafts and scheduled posts of that match are flagged.
  A cleared result flags every post of the match, which is kept and never deleted on the network.
- Skipped, with a `rule.skipped` audit entry: the tournament is not published, or a side has no name. An event without a score is ignored.
- The posts of a match have the story id `match:{tournamentId}:{matchId}`.

### The link a draft carries

The link is `Social:SiteBaseUrl` plus the site's address for the match, with the UTM tags:

- With a match number: `/{lang}/tournaments/{id}/matches/{number}`, the match's own page on the public site
  ([Site, Tournaments](/site-module/how-it-works/#tournaments)).
- Without one: the tournament's page, `/{lang}/tournaments/{id}`.

These pages need `Site:Tournaments:Enabled=true` in Site. A Site older than the match page answers 404 for the match link,
so upgrade Site first.

## Links and UTM tags

Every post's story link gets `utm_source` (the network), `utm_medium=social` and `utm_campaign=newsroom` unless
`Social:Utm:Enabled` is off or the link already has the tag. Post now has them too.
