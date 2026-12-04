---
title: Archiving
description: The Archiving runtime module keeps the record of what a newsroom published. Each change to a post's live version becomes a read-only snapshot of the event and the public text readers got, searchable with Arabic folding.
---

> **Status: phase 1 implemented** in the repository
> [`ModularBlazor.Module.Archiving`](https://github.com/soft-square-net/ModularBlazor.Module.Archiving) (`main`,
> `91c1b69`): records, snapshots, search and the Archive page. Policies, legal holds, restore and public archive pages
> are next ([Not yet](#not-yet)).

**Archiving** keeps the record of what was published. Whenever a post's live version changes, [Contents](/modules/contents/)
sends an integration event. Archiving then stores a **snapshot**: the event, plus the public version readers got, read
from Content at once. The archive is searchable and read-only. An archived post stays public; taking it down is still
Content's unpublish.

Archiving owns the rules and the record. [Storage](/modules/storage/) provides the mechanics a later phase builds on:
holds, version retention and tiers.

The module's id, route prefix and database schema are `archiving`. It follows the
[Clean Architecture layout](/backend/module-template-clean-architecture/), generated from the `platform-module-ca`
template, and has the client module `Module.Archiving` (Arabic and English).

## The model

- **ArchiveRecord:** one per post (unique `PostId`). It holds what the post is now:
  - title, kind, press, categories, unit path, permalink and languages;
  - its state (`Live`, `Unpublished`, `TakenDown`);
  - the first and last publication, and the post version last recorded;
  - a normalized search key.
- **ArchiveSnapshot:** numbered 1, 2, … per record, and never changed afterwards, except to capture a missing text. It
  holds:
  - the kind of change (`published`, `republished`, `translations`, `filing`, `unpublished`, `takedown`), who made it
    and when;
  - the event's JSON;
  - the public version (`Body`) with its SHA-256;
  - `BodyStatus`: `Captured`, `Missing` (Content could not be read; capture it later) or `None` (a removal has no public
    version).
- **Search:** the stored key and the query are normalized the same way. Text is lowercased; harakat and tatweel are
  removed; Arabic spellings are folded (أ إ آ ٱ → ا, ى → ي, ة → ه, ؤ → و, ئ → ي); Arabic-Indic digits become 0–9. Every
  word of the query must match.

## Events

| Content event | Snapshot |
| --- | --- |
| `content.post-published.v1` | `published`; the record goes `Live` |
| `content.post-updated.v1` | `republished`, `translations` or `filing` (Content's `change`) |
| `content.post-unpublished.v1` | `unpublished` or `takedown`, with no text |

An event that is not newer than the record's post version (a redelivery, or one out of order) changes nothing. The
handler reads the public version from `GET {Archiving:ApiBaseUrl}/api/content/public/{publicId}`. When that fails, the
snapshot is kept as `Missing`. Handlers only stage changes: the platform saves them with the inbox row (see
[integration events](/backend/integration-events/)).

## The API

| Route (under `/api/archiving`) | Permission | Does |
| --- | --- | --- |
| `GET /records?text=&state=&from=&to=&category=` | `archiving.view` | Search, newest change first, with the total. A search needs 2 characters or more |
| `GET /records/{id}` | `archiving.view` | The record and its snapshots (without texts) |
| `GET /records/{id}/snapshots/{number}` | `archiving.view` | The event and the kept public version |
| `POST /records/{id}/snapshots/{number}/capture` | `archiving.manage` | Read the public version again, for the latest snapshot of a live post whose text is missing; 409 otherwise |

Settings: `Archiving:MaxPageSize` (100) and `Archiving:ApiBaseUrl` (where Content's public API is reached: the gateway).

The **Archive** menu entry opens `/archiving`. It has a search with a state filter and lists the records a page at a
time. A record shows its snapshots, and a snapshot opens with its kept public version and its event.

## Not yet

These are planned, not built:

- policies (daily retention, approval through an Elsa workflow, `archiving.retention-due.v1`);
- legal holds, and restoring a post to a Content draft;
- the events Archiving will publish (`archiving.post-archived.v1`, `archiving.post-restored.v1`) and Content's
  `content-archived.v1`;
- snapshots kept as files in Storage under holds;
- public archive pages, in ContentDesigner.
