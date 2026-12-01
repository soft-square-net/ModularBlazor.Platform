---
title: My work
description: The mywork core module and the My work page - one list per person of the work items every module publishes, what counts as mine, unit members, what a module declares, and the live message.
sidebar:
  order: 17
---

The core module `mywork` keeps, per tenant, one list of the [work items](/backend/work-items/) that modules publish. It
never calls the modules: it reads their events. The API and the live message shipped in `1.0.0-preview.9`. Unit items,
the **My work** page and the state names described below come in the release after it.

## The page

The client app has a **My work** page at `/my-work`, in the main menu of everyone signed in to a tenant. It shows the
caller's list grouped by state, 50 items a page, with the closed ones when **Include closed** is ticked. A title is a
link when the owner's module declares a page; the owner's page does its own access check. It reads the list again on the
live message, after the live connection comes back, and when the user returns to the window.

## What is in a person's list

An item is yours when its current assignee is:

- **you** (`WorkItemAssignee.User(yourId)`), or
- **a shift you are checked in to now**. The server works this out from your own grants: Shifts writes a grant with the
  source `shift:{id}` for each checked-in member, valid from check-in to check-out. A client cannot send shift ids.
- **a unit you are a member of now** (`WorkItemAssignee.Unit(unitId)`): see [Unit items](#unit-items). Only the
  assignee counts; an item's `unitId` alone puts it in nobody's list.

- **a decision you may take as a record's approver**: see
  [A record's approvers](/backend/decision-tasks/#a-records-approvers). One that someone else is told to take first has
  `alsoCanDecide: true` and is shown under **I can also decide**.

Not listed:

- Items assigned to a **role**. The host cannot tell safely who holds it. The one exception is a
  [decision task](/backend/decision-tasks/#who-may-answer) (type `decision`) whose item names its unit: it is listed for
  whoever holds the role's permission on a running shift of that unit now.
- A shift's items for a member whose shift role gives no permission, or on a shift without scopes: Shifts writes no
  grant for them.
- Items whose events were published before `mywork` was running. There is no backfill: an item appears with its next
  event.

The list shows the item's title, state and due date as the module published them. It is not a permission: the module's
own page still checks what the person may see and do.

## Unit items

An item assigned to a unit is listed for the unit's **current, direct members**: the membership has started and not
ended, and it is a membership of that unit itself, not of a unit above or below it. A membership with no position counts.
A grant on a unit is **not** a membership.

The platform does not know who the members are. A module says so by registering an `IUnitMembershipSource`
(`soft.square.net.WebApi.Contracts.Units`) in its own services; the Organization module is the one that is meant to.

```csharp
services.AddScoped<IUnitMembershipSource, MyUnitMemberships>(); // in the module's ConfigureServices

public interface IUnitMembershipSource
{
    // Those of unitIds the user is a current direct member of, with the unit's names by language if known.
    Task<IReadOnlyList<MemberUnit>> MemberOfAsync(string userId, IReadOnlyCollection<string> unitIds, CancellationToken ct);

    // The user ids of the unit's current direct members.
    Task<IReadOnlyList<string>> MembersAsync(string unitId, CancellationToken ct);
}
```

The host resolves it from the module's container for each call, in a scope of the current tenant, and offers it to other
host code and core modules as `IUnitMemberships`. The unit ids `mywork` asks about are the assignees in its own table,
which come from modules' events, never from the client. An id is the text the owning module puts in the event, so the
source must read that form.

Nobody is a member, and unit items are left out of every list, when:

- no loaded module registers a source (Organization is optional);
- **two** loaded modules register one;
- the source fails, or does not answer within 10 seconds (logged as a warning).

The source is asked each time a list is read, so a removed member stops seeing the unit's items on the next read, as soon
as the source knows. The host sees the modules **loaded on the same replica**: load the providing module in every pool
that applies `mywork`, both for the list and for live messages.

Being listed shows an item's title, state and due date. It gives **no right** to open or change the item.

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
  "shiftIds": [],
  "units": []
}
```

Items are ordered by `changedAt`, newest first. `shiftIds` are the shifts whose items are included. `units` are the
caller's units whose items are included, each `{ "unitId": "…", "titles": { "en": "…", "ar": "…" } }` (`titles` may be
`null`). `page` is a path in the client app without a leading `/`, or `null`. An item also has `typeTitles` and
`stateTitles` (language to text) when its module declares them, else `null`.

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
- **`Titles`** and **`StateTitles`** are optional names by language, for the type and for its states:

  ```csharp
  new("post-project")
  {
      Titles = new Dictionary<string, string> { ["en"] = "Post project", ["ar"] = "مشروع منشور" },
      StateTitles = new Dictionary<string, IReadOnlyDictionary<string, string>>
      {
          ["InProduction"] = new Dictionary<string, string> { ["en"] = "In production", ["ar"] = "قيد الإنتاج" }
      }
  }
  ```

  Without them the page makes a readable name from the module's own (`InProduction` and `in-production` become "In
  production") and translates the common ones itself. They need a host on the release after `1.0.0-preview.9`.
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
to whoever had or now has the item. For a shift item, these are the people with an active grant of that shift; for a unit
item, the unit's current members. Check-in and check-out send it to the person, and so does Organization's
`org.membership-changed.v1`.

The web client also uses this message for its "A decision is waiting for you" notice. When the item of a notice on
screen changes (or the payload is `{}`, or after a reconnect), it reads the question from the owning module again and
closes the notice when the question is no longer open or the person can no longer answer it. If the module cannot be
read, the notice stays. An end by the clock sends no message, so such a notice stays until it is opened or dismissed.

The payload is `{"item":"module:type:id"}`, or `{}` after a check-in, a check-out or a membership change. Treat it as
"read the list again".

A grant or a membership also starts or ends **by the clock** (a shift's end, or its grace time; a membership's dates). No
message is sent then, so a page should also reload when it gets focus. The same is true when a unit moves out of the
tenant: no membership event is published for it.

## Setup

`mywork` is a core module: it is installed and active in every pool that applies it (`Modules:Enabled`,
`Modules:Excluded`). It stores its data in each tenant's database, schema `mywork`, with migrations for PostgreSQL,
SQL Server, MySQL and Oracle. It needs `ConnectionStrings:broker` to receive events from modules in other pools.
