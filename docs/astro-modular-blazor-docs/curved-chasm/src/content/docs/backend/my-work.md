---
title: My work
description: The mywork core module - one list per person of the work items every module publishes, what counts as mine, what a module declares, and the live message.
sidebar:
  order: 17
---

The core module `mywork` keeps, per tenant, one list of the [work items](/backend/work-items/) that modules publish. It
never calls the modules: it reads their events. This release ships the API and the live message. The **My work** page in
the client comes later.

## What is in a person's list

An item is yours when its current assignee is:

- **you** (`WorkItemAssignee.User(yourId)`), or
- **a shift you are checked in to now**. The server works this out from your own grants: Shifts writes a grant with the
  source `shift:{id}` for each checked-in member, valid from check-in to check-out. A client cannot send shift ids.

Not listed:

- Items assigned to a **role** or a **unit**. The host cannot tell safely who belongs to them. NewsRoom assigns its
  projects to a unit, so they are in nobody's list for now.
- A shift's items for a member whose shift role gives no permission, or on a shift without scopes: Shifts writes no
  grant for them.
- Items whose events were published before `mywork` was running. There is no backfill: an item appears with its next
  event.

The list shows the item's title, state and due date as the module published them. It is not a permission: the module's
own page still checks what the person may see and do.

## The API

`GET /api/my-work` needs a signed-in user and a tenant, and no permission. It returns the caller's own list only.

| Query | Meaning |
| --- | --- |
| `includeClosed` | also items in a closed state (default `false`) |
| `skip`, `take` | paging; `take` is 100 by default and at most 500 |

```json
{
  "items": [
    {
      "item": { "module": "content", "type": "content", "id": "7f0c…" },
      "title": "Match report",
      "state": "in-progress",
      "closed": false,
      "assignee": { "kind": "user", "id": "4b1d…" },
      "dueAt": "2026-11-29T18:00:00+00:00",
      "unitId": null,
      "page": null,
      "changedAt": "2026-11-28T10:15:00+00:00"
    }
  ],
  "total": 1,
  "shiftIds": []
}
```

Items are ordered by `changedAt`, newest first. `shiftIds` are the shifts whose items are included. `page` is a path in
the client app without a leading `/`, or `null`.

## What a module declares

Only the owner knows which of its states are closed and where an item's page is. A module says so per work-item type in
its manifest:

```csharp
public ModuleManifest Manifest { get; } = new("newsroom", "NewsRoom", "1.2.0")
{
    WorkItemTypes =
    [
        new("post-project")
        {
            PagePattern = "newsroom/projects/{id}",
            ClosedStates = ["Completed", "Cancelled"] // the module's own state names, exactly as its events send them
        }
    ]
};
```

- **`Type`** is `WorkItemRef.Type`. The module is the manifest's id, which must be the `Module` of the module's events.
- **`PagePattern`** is optional. It is relative to the client app, has no leading `/`, and contains `{id}` (escaped when
  filled in), not in the first segment. Install refuses a pattern with a scheme, `\`, white space, `..` or another
  placeholder, and a type declared twice.
- **`ClosedStates`** are compared exactly (case included). They apply when the list is read, so a new module version
  also covers items listed before it.
- A type that is **not declared** (an older module) is still listed, with `page: null` and no closed states.
- Each pool reads **its own** module catalog. In a deployment with several pools, `page` and `closed` come from the
  catalog of the pool that answers the request, so that catalog must list the owning module.
- `WorkItemTypes` needs a host on `1.0.0-preview.9` or later.

## Removing an item

When an item is deleted or archived, publish `{module}.work-item-removed.v1` in the same save:

```csharp
events.PublishWorkItemRemoved(new WorkItemRemoved(reference) { Reason = "archived" });
await db.SaveChangesAsync(ct);
```

A module's own feed events (for example `content.content-deleted.v1`) do not remove anything from the list. A later
assigned or state-changed event of the same item brings it back, which is how a restore works.

## Late, repeated and out-of-order events

- A repeated event is dropped by the inbox.
- An event changes an item only when it is **newer** than what the list holds. The newer one is the one with the higher
  `Sequence` when both have one, else the later `OccurredAt`. On a tie, a removal wins.
- A removed item is remembered, so an older event cannot bring it back.

Set `WorkItemSnapshot.Sequence` (and `WorkItemRemoved.Sequence`) to a number that only grows per item, such as a version,
if replicas' clocks may differ by more than the time between two changes. A module that sets it sets it on every event of
the item.

An event is applied only for the module that published it: `content.work-item-assigned.v1` cannot change an item of
another module. An assignee id longer than 200 characters is not stored, and the item is then listed for nobody.

## Live updates

After a change is committed, the module sends `my-work.changed` on the [live topic](/backend/live-updates/) `user:{id}`
to whoever had or now has the item. For a shift item, these are the people with an active grant of that shift. Check-in
and check-out send it to the person.

The payload is `{"item":"module:type:id"}`, or `{}` after a check-in or check-out. Treat it as "read the list again".

A grant also starts or ends **by the clock** (a shift's end, or its grace time). No message is sent then, so a page
should also reload when it gets focus.

## Setup

`mywork` is a core module: it is installed and active in every pool that applies it (`Modules:Enabled`,
`Modules:Excluded`). It stores its data in each tenant's database, schema `mywork`, with migrations for PostgreSQL,
SQL Server, MySQL and Oracle. It needs `ConnectionStrings:broker` to receive events from modules in other pools.
