---
title: Workflow providers
description: How a module offers workflow events, actions and default workflows without a change to Module.Elsa — the manifest's Workflows declaration, the provider catalog route, event confirmation, the command checks and the contract test kits.
sidebar:
  order: 34
---

A module such as HR or finance can offer **events**, **actions** and **default workflows** to a business area's
workflows, without a change to Module.Elsa. Elsa still decides the process. Each module keeps its own records and has the last word on
them.

:::caution[The engine does not use this yet]
The platform side (step 5a) and the [identities per domain](#identities-per-domain) (step 5b) are here. The engine does
not read the declarations or sign in as a domain yet (step 5c). A module that declares nothing behaves as before.
:::

## Words

- **Domain:** one business area with its own workflows, such as `hr`.
- **Provider:** a module that offers events, actions or default workflows to a domain.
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
    Events =
    [
        new("submitted", 1, "request", WorkflowEventKinds.Start, "workflow/requests/{id}/submitted",
            Titles("Submitted", "قُدّم")) { PayloadSchema = payload },
        new("withdrawn", 1, "request", WorkflowEventKinds.Signal, "workflow/requests/{id}/withdrawn",
            Titles("Withdrawn", "سُحب"))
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
| Titles | `en` and `ar` for the domain, record types, events, actions and outcomes |
| `CommandPermission`, `DecisionPermission` | Permissions the module's **own** manifest declares |
| Record types | 1 to 20 |
| Actions | Up to 50; each key and version once; 1 to 20 outcomes |
| Action path | Relative to the module's own prefix: plain segments and at most one `{id}`. No scheme, host, query, escape or dot segment. Each action version has its own path |
| Events | Up to 50; each key and version once; the kind is `start` or `signal` |
| Confirm path | The rules of an action path. No action or other event has the same path |
| Module id, with events | Usable in an event type: `{module}.workflow-signal.v1` |
| Payload schema | The same dialect as an input schema |
| Input schema | The [decision task dialect](/backend/decision-tasks/) |
| Default workflows | Up to 20 `.json` files in the package, each a JSON object of at most 256 KB |

### Checked at activation

Every action path and confirm path must be a `POST` route the module maps under `/api/{module}/`, and the route must
not allow anonymous callers. A [module pipeline](/backend/runtime-modules/)'s catch-all does not count. This check runs on the pools that
serve the module's routes. If it fails, activation answers 400 there; the module's wanted state stays Active, so the
catalog still lists it, and calls to the missing route fail.

The platform does not read inside a default workflow, and does not enforce that a released file never changes. Do not
change one: add a new version.

## The provider catalog

`GET /api/workflow-providers` returns the declarations of the modules that are **Active** in the module catalog, with
the contents of their default workflows. An engine in another pool needs no access to module files.

- **Who:** only the clients listed in `Workflows:CatalogClients:0`, `…:1`, matched against the token's subject. Nothing
  is listed by default, so **everyone gets 403**, platform admins included. A token used while acting as someone is
  refused. List the engine's [catalog reader](#the-catalog-reader), not a domain's client.
- **Answer:** `revision` and `providers`, each with `module`, `version`, `workflows` and `definitions`. Actions are
  under `/api/{module}/`.
- **Caching:** the `ETag` is the revision; send `If-None-Match` to get 304.
- **All or nothing:** if one declared file cannot be read, the answer is 503, so no provider looks removed.
- The answer is the same for every tenant. A deployment whose pools have **separate** module catalogs sees only the
  catalog of the pool that answers.

A module installed before the catalog stored this field offers nothing until it is installed again. During a rolling
upgrade, a replica on the old version that saves the catalog drops the field; install the module again afterwards.

## Events

An event starts a run or wakes one. **The platform cannot prove which module published an integration event:** module
code writes the sender's name, and it can reach the broker directly. So an event is **only a notice**. Before any start
or signal, the engine asks the module that owns the record, on that module's own route, as the domain's identity, in the
event's tenant. It acts only on the module's answer.

### The notice

The module publishes an ordinary [integration event](/backend/integration-events/) in the same transaction as the change
that caused it. The type is `WorkflowSignal.TypeOf("leave")`, that is `leave.workflow-signal.v1`:

```json
{ "event": "submitted", "version": 1, "record": "leave:request:42", "area": "sales", "occurrence": "…" }
```

`occurrence` is the module's own id for this happening. The module **stores** it with the change, and every copy of the
notice carries the same one. The notice carries no data for the process.

### The confirm route

The engine sends `POST /api/{module}/{confirmPath}`:

```json
{ "occurrence": "…", "runId": "…", "record": "leave:request:42", "area": "sales" }
```

The module answers from its own data:

```json
{ "runId": "…", "record": "leave:request:42", "area": "sales", "definition": "leave-request",
  "payload": { "reason": "holiday" } }
```

| Kind | `runId` sent | Answer | What the module stores |
| --- | --- | --- | --- |
| `start` | The id the engine offers for a new run | The run **stored for the occurrence**: the offered id the first time, and the same id ever after. `definition` names the workflow the module wants | The run id, on the occurrence **and** on the record, in one transaction. Command check 3 compares with it |
| `signal` | The run the engine is about to wake | The same id, only when it is the record's stored run. No `definition` | Nothing |

`WorkflowEventGuard` checks the caller and the record:

| # | Check | Refused with |
| --- | --- | --- |
| 1 | The caller is the domain's workflow client, is not acting as someone, and holds `CommandPermission` in the tenant | 403 `workflow-caller` |
| | The request is well formed | 400 `workflow-command-invalid` |
| 2 | The record is this module's, of the event's type and of `area`; the client's `CommandPermission` covers its scopes; for a signal, `runId` is the stored run | 404 `workflow-event` |
| 3 | **The module's part:** it raised this occurrence of this event for this record | 404 `workflow-event` (`WorkflowRefusal.NotConfirmed`) |

```csharp
services.AddScoped<WorkflowEventGuard>();

app.MapPost("/workflow/requests/{id}/submitted", async (string id, WorkflowEventConfirmRequest request,
        WorkflowEventGuard guard, LeaveStore store, CancellationToken ct) =>
    {
        var check = await guard.CheckAsync(manifest, new("submitted", 1, id, request), store, ct);
        if (check.Refusal is { } refusal) return refusal.ToResult();
        // Find the occurrence of this record and event, else return WorkflowRefusal.NotConfirmed.ToResult().
        // A start with no run yet: save request.RunId on the occurrence and on the record, in one transaction,
        // with a concurrency check, so of two requests at once one id wins. Then answer the stored id.
    })
    .RequirePermission("leave.workflow.command");
```

A second happening on the same record is a new occurrence. If the module confirms its start, the record's stored run
becomes the new one, and commands of the earlier run are refused. A module that does not want that does not confirm it
while a run is active.

### What the engine must do (step 5c)

- **Use a provider for a domain only after an administrator lists that module for that domain.** Until then, send it
  nothing: no confirm call, no command and no domain token, and take none of its default workflows. A manifest that names
  a domain is not enough. Any installed module can name an open domain, and a module that is called receives the domain's
  token. The platform does **not** enforce this, and its provider catalog lists every active provider, listed or not.
- Ignore the notice's sender name. The module is the one named by the event type, and the record must be its own.
- Use the area, definition and payload **from the answer**, and check the payload against the declared schema.
- For a start, use the **returned** run id, and create that run only if it does not exist. So a repeated notice, or a
  stop between the answer and the new run, still gives exactly one run.
- For a signal, wake only the run it asked about, and act once per module, occurrence and run.
- Start only a definition of the module's domain.

Confirmation stops forged and mistaken notices, a wrong module or tenant, and repeats. It does **not** stop hostile code
installed in the same process as the module or the engine.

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

## Who may decide: the approvers route

:::caution[Platform part only]
The workflow engine does not call this route yet.
:::

An action with a `DecisionPermission` may also declare `ApproversPath`, a `POST` route of the module's own, shared with
no action or event. It is checked at upload and activation like the other routes. There the module says who may decide
about one record ([a record's approvers](/backend/decision-tasks/#a-records-approvers)).

The engine sends `WorkflowApproversRequest { runId, record, area, userId?, choice? }`. `WorkflowApproversGuard` checks
that the caller is the domain's workflow identity with the command permission, and that the run, record and area are the
stored ones. The module answers with `accepted.Answer(levels, named, excluded, refused)`:

- **levels**: the record's scopes by nearness, nearest first. Each must be one of the record's scopes, which are what a
  command is checked against later;
- **named** and **excluded**, as in the rule;
- **refused**: when the request names a user and a choice, the module may refuse that answer, for example above an
  amount. It may ask other modules first. A module can only narrow who qualifies.

The permission is always the action's `DecisionPermission`: the answer cannot name another. Test the route with
`WorkflowApproversContract.VerifyAsync` (below).

## Identities per domain

Each business domain has **a service client of its own**, such as `workflow-hr`. A module accepts commands and event
confirmations only from the client its host names for the module's domain. The host names it in host configuration only,
never in module settings:

```
Workflows__Domains__hr__ClientId=workflow-hr
```

With no value, **every command and confirmation is refused**. A client named for two domains counts for neither. No
domain but the newsroom may use `elsa-workflows` (or the host's `Identity:ElsaClient:ClientId`). The newsroom keeps
that client until step 5e.

**Nothing grants rights by itself.** Installing a module, declaring a domain, registering a client and naming it in host
configuration grant nothing. An administrator grants `CommandPermission` to the domain's client, **tenant by tenant**.

### The catalog reader

The catalog is read by one more client, `workflow-catalog` in these examples: **no grant and no domain**. This is the
narrowest choice. It cannot send a command or confirm an event, because it is no domain's client, even if someone grants
it the permission. A domain's client is refused the catalog because it is not listed. Listing a domain's client, or
`elsa-workflows`, would use one business area's secret for a job that spans all of them.

### Where each setting goes

| Setting (environment variable) | Where | Secret |
| --- | --- | --- |
| `Identity__ServiceClients__N__ClientId`, `…__ClientSecret` | The identity service: one entry per domain client, and one for the catalog reader | yes |
| `Workflows__Domains__{domain}__ClientId` | Every pool that runs a provider of the domain, and every pool that runs `elsa` | no |
| `Workflows__CatalogClients__N` | Every pool that can answer `/api/workflow-providers` | no |
| `Workflows__Domains__{domain}__ClientSecret` | Only the pools that run `elsa` | yes |
| `Workflows__CatalogReader__ClientId`, `…__ClientSecret` | Only the pools that run `elsa` | the secret |

The host hands module `elsa`, and no other module, the settings under `Workflows:Domains` and `Workflows:CatalogReader`
([Elsa's host keys](/modules/elsa/#secrets-and-settings)). The engine will pick the pair by the **run's** domain (step
5c). The newsroom has no pair there: it stays on `Identity:ElsaClient`. A pair is handed over only when it is complete
and the host gives that client to that domain. Saved module settings and `Modules:Settings` cannot add or replace one.

Give **every client its own random secret** and keep it in the host's secret store, never in the repository or in a
module setting. Nothing checks that two clients have different secrets. If they share one, whoever holds it can sign in
as both.

### Setting up a domain on an existing installation

Upgrading changes nothing by itself, and an installation with no business domain needs no new setting. For a new domain
(here `hr`, with the module `leave`):

1. Create two random secrets. On the identity service, register `workflow-hr` and, the first time, `workflow-catalog` in
   [`Identity:ServiceClients`](/backend/auth-implementation/#service-clients), then restart it. Use the next free
   numbers in the list, and keep the entries you have.
2. On every pool that runs `leave` or `elsa`, set `Workflows__Domains__hr__ClientId=workflow-hr`.
3. On every pool that can answer the catalog, add `workflow-catalog` to `Workflows__CatalogClients__N`.
4. On the pools that run `elsa`, set `Workflows__Domains__hr__ClientSecret`, `Workflows__CatalogReader__ClientId` and
   `Workflows__CatalogReader__ClientSecret`. Restart the pools you changed.
5. Check **Setup errors** on the **Host modules** page. It reports a pair that is only half set, and a client that the
   domain may not use. A missing grant or an unlisted catalog reader does **not** appear there.
6. In each tenant that should run HR workflows, an administrator grants the module's command permission:
   `POST /api/identity/grants` with
   `{ "userId": "workflow-hr", "permission": "leave.workflow.command", "scope": "tenant" }`.

Deleting that grant stops the client's commands and confirmations in the tenant. Until step 5c, these steps only make
the module accept the client: the engine does not use it yet.

:::caution[A registered client can read some things with no grant]
A domain's secret also opens, in **every** tenant, the routes that ask only for a signed-in caller. See
[Service clients](/backend/auth-implementation/#service-clients) before you hand out a secret.
:::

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

For each event, implement `IWorkflowEventHarness` the same way:

```csharp
await WorkflowEventContract.VerifyAsync(new SubmittedHarness(host), ct);
```

It checks that a raised notice is confirmed and can be asked again; that a start keeps its **first** run id, also when
several requests arrive at once; that another caller, an unknown occurrence, another area or record, a signal for another
run and a client without `CommandPermission` are refused **without changing anything**; and that the answer's definition
and payload fit the declaration. It cannot check that the module publishes the notice with its change.

The repository's `tests/WorkflowsFixture.Provider` and `tests/WebApi.Tests/Workflows/ProviderModuleTests.cs` are a
complete example.
