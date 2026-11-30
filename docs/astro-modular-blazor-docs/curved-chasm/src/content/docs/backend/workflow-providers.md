---
title: Workflow providers
description: How a module offers workflow actions and default workflows without a change to Module.Elsa — the manifest's Workflows declaration, the provider catalog route, the command checks and their contract test kit.
sidebar:
  order: 34
---

A module such as HR or finance can offer **actions** and **default workflows** to a business area's workflows, without
a change to Module.Elsa. Elsa still decides the process. Each module keeps its own records and has the last word on
them.

:::caution[Platform side only]
This is step 5a. The engine does not read the declarations yet (step 5c), and each domain's own service client is not
set up yet (step 5b). **Events** (starting or waking a run) are not part of the declaration yet. A module that declares
nothing behaves as before.
:::

## Words

- **Domain:** one business area with its own workflows, such as `hr`.
- **Provider:** a module that offers actions or default workflows to a domain.
- **Record:** what a run is about, written `module:type:id`.
- **Area:** the part of a tenant that owns a record (in a newsroom, the press).

## The declaration

`ModuleManifest.Workflows` (in `WebApi.Contracts/Workflows`):

```csharp
Workflows = new(new WorkflowDomain("hr", Titles("HR", "الموارد البشرية")), CommandPermission: "leave.workflow.command")
{
    RecordTypes = [new("request", Titles("Leave request", "طلب إجازة"))],
    Actions =
    [
        new("approve", 1, "request", "workflow/requests/{id}/approve",
            Titles("Approve", "اعتماد"), [new("approved", Titles("Approved", "معتمد"))])
        {
            DecisionPermission = "leave.request.approve",
            DecisionRequired = true,
            InputSchema = schema   // JsonElement; call .Clone() on a parsed document
        }
    ],
    DefaultWorkflows = ["Workflows/leave-request.v1.json"]
}
```

### Checked at upload

An upload that breaks one of these rules is refused with 400:

| Part | Rule |
| --- | --- |
| Route prefix | The same as the module's id, because records are addressed by module |
| Domain | A lowercase letter, then up to 31 of `a-z`, `0-9`, `-`. `newsroom` is refused for now |
| Titles | `en` and `ar` for the domain, record types, actions and outcomes |
| `CommandPermission`, `DecisionPermission` | Permissions the module's **own** manifest declares |
| Record types | 1 to 20 |
| Actions | Up to 50; each key and version once; 1 to 20 outcomes |
| Action path | Relative to the module's own prefix: plain segments and at most one `{id}`. No scheme, host, query, escape or dot segment. Each action version has its own path |
| Input schema | The [decision task dialect](/backend/decision-tasks/) |
| Default workflows | Up to 20 `.json` files in the package, each a JSON object of at most 256 KB |

### Checked at activation

Every action must be a `POST` route the module maps under `/api/{module}/`, and the route must not allow anonymous
callers. A [module pipeline](/backend/runtime-modules/)'s catch-all does not count. This check runs on the pools that
serve the module's routes. If it fails, activation answers 400 there; the module's wanted state stays Active, so the
catalog still lists it, and calls to the missing route fail.

The platform does not read inside a default workflow, and does not enforce that a released file never changes. Do not
change one: add a new version.

## The provider catalog

`GET /api/workflow-providers` returns the declarations of the modules that are **Active** in the module catalog, with
the contents of their default workflows. An engine in another pool needs no access to module files.

- **Who:** only the clients listed in `Workflows:CatalogClients:0`, `…:1`, matched against the token's subject. Nothing
  is listed by default, so **everyone gets 403**, platform admins included. A token used while acting as someone is
  refused.
- **Answer:** `revision` and `providers`, each with `module`, `version`, `workflows` and `definitions`. Actions are
  under `/api/{module}/`.
- **Caching:** the `ETag` is the revision; send `If-None-Match` to get 304.
- **All or nothing:** if one declared file cannot be read, the answer is 503, so no provider looks removed.
- The answer is the same for every tenant. A deployment whose pools have **separate** module catalogs sees only the
  catalog of the pool that answers.

A module installed before the catalog stored this field offers nothing until it is installed again. During a rolling
upgrade, a replica on the old version that saves the catalog drops the field; install the module again afterwards.

## Commands

The engine calls an action with `POST` and this body:

```json
{ "commandId": "…", "runId": "…", "record": "leave:request:42", "area": "sales", "expectedVersion": 3,
  "decision": { "userId": "…", "taskId": "…" }, "input": { } }
```

The module answers `{ "outcome": "approved", "version": 4, "output": null, "replayed": false }`.

`WorkflowCommandGuard` makes the first four checks, in this order:

| # | Check | Refused with |
| --- | --- | --- |
| 1 | The caller is the domain's workflow client, is not acting as someone, and holds `CommandPermission` in the tenant | 403 `workflow-caller` |
| | The command is well formed and its input fits the schema | 400 `workflow-command-invalid` |
| 2 | `commandId` is new. For the same command again, the earlier answer comes back with `replayed` | 409 `workflow-command-id-reused` for a different command |
| 3 | The record is this module's, of the action's type; its stored run is `runId`; it is of `area`; the client's `CommandPermission` covers its scopes | 403 `workflow-record` (one answer for wrong run, area or record) |
| 4 | For a decision: the person holds `DecisionPermission` on the record **now**. A missing required decision, or a decision on an action that takes none, is refused | 400 or 403 `workflow-decision` |
| 5 | **The module's part:** its data rules and `expectedVersion` | usually 409 |

```csharp
services.AddScoped<WorkflowCommandGuard>();   // the store implements IWorkflowCommandRecords

app.MapPost("/workflow/requests/{id}/approve", async (string id, WorkflowCommandEnvelope command,
        WorkflowCommandGuard guard, LeaveStore store, CancellationToken ct) =>
    {
        var check = await guard.CheckAsync(manifest, new("approve", 1, id, command), store, ct);
        if (check.Refusal is { } refusal) return refusal.ToResult();
        if (check.Replay is { } replay) return Results.Ok(replay);
        // Check expectedVersion, make the change, and save it WITH
        // new AppliedWorkflowCommand(check.Accepted!.RequestHash, response) in one transaction.
    })
    .RequirePermission("leave.workflow.command");
```

Give the command id a unique key and the record's version a concurrency check. Then a command sent twice at once
changes the record once, and a change made after the checks is not overwritten.

### The domain's client

The host names one client per domain, in host configuration only, never in module settings:

```
Workflows__Domains__hr__ClientId=workflow-hr
```

With no value, **every command is refused**. A client named for two domains counts for neither. No domain but the
newsroom may use `elsa-workflows` (or the host's `Identity:ElsaClient:ClientId`).

Declaring workflows grants nothing: an administrator grants `CommandPermission` to the domain's client, per tenant.

:::note[Trust]
The module trusts the engine about **who** decided, and checks that person's rights. It does not ask the engine to
confirm the task. A stolen workflow secret could name any person who holds the right; one client per domain limits
this to one domain. An installed module's code runs inside the host and is fully trusted.
:::

## Contract tests

The package `soft.square.net.WebApi.Workflows.Testing` works with any test framework. Implement
`IWorkflowCommandHarness` for each action over the module's **real** route, then:

```csharp
await WorkflowCommandContract.VerifyAsync(new ApproveHarness(host), ct);
```

It checks that a valid command is carried out once and replayed; that a reused command id, another caller, run, area or
record, a person without the right or whose right was revoked, a stale version and a client without
`CommandPermission` are refused **without changing anything**; and that copies sent at the same moment change the
record once. It cannot check an impersonated caller or the module's other data rules.

The repository's `tests/WorkflowsFixture.Provider` and `tests/WebApi.Tests/Workflows/ProviderModuleTests.cs` are a
complete example.
