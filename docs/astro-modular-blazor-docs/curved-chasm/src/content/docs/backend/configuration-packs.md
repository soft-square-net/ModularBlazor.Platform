---
title: Configuration packs
description: One versioned file with the fields, displays and templates a tenant needs for one use, installed from the admin page or from a tenant seed, all or nothing, with a report first.
sidebar:
  order: 17
---

A **configuration pack** carries what a tenant needs for one use, for example a news article kind: its fields (with
form modes), their displays, document templates and block templates. It is one JSON file with a version. Nothing in it
is a database id, so it can go from any tenant to any other.

## The file

```json
{
  "format": "modularblazor.configuration-pack",
  "formatVersion": 1,
  "id": "news.article",
  "version": 1,
  "name": { "ar": "خبر صحفي", "en": "News article" },
  "description": { "ar": "…", "en": "…" },
  "parts": [
    { "module": "dynamicfields", "content": { } },
    { "module": "contentdesigner", "content": { },
      "requires": [ { "type": "dynamicfields.field", "key": "post.news" } ] }
  ]
}
```

- `id` is lowercase words of a-z and 0-9 joined by `.` or `-`. `name` needs `ar` and `en`.
- There is at most one part per module. Each module alone reads and writes its part's `content`: see
  [DynamicFields' part](https://github.com/soft-square-net/ModularBlazor.Module.DynamicFields/blob/master/docs/configuration-packs.md)
  and [ContentDesigner's](https://github.com/soft-square-net/ModularBlazor.Module.ContentDesigner/blob/main/docs/configuration-packs.md).
- `requires` names what a part needs from another module, in the pack or already in the tenant.
- A pack is at most 8 MB. A newer `formatVersion` than the host knows is refused.

Module.Media has nothing to put in a pack: its kinds of file (image, video, audio, document) follow from the content
type and are the same in every tenant. Media **fields** travel in DynamicFields' part.

## What a report says

Installing always plans first. A plan changes nothing and lists every item with one action:

| Action | Meaning |
|---|---|
| `create` | It is not here: it is made. |
| `update` | It is here and differs, and you chose the pack's. |
| `skip` | It is here the same already. |
| `conflict` | It cannot simply be made. The tenant's item is kept, unless the item is *replaceable* and you replace it. An item that *blocks* (a URL prefix another field holds, a missing field or module) stops the whole pack. |

Installing the same pack again changes nothing.

## Nothing half installed

1. Parts are planned in dependency order. Each is told what the parts before it will bring.
2. If any item blocks, nothing is installed.
3. Each module saves its part in one transaction.
4. If a part fails, the parts installed before it are undone, newest first. If an undo itself fails, the report says
   which module to check and the host logs the undo token.
5. The install carries the preview's stamp. If the tenant changed since, it answers `409` and changes nothing.

## The admin page and the API

**Configuration packs** (`/packs`) is in the menu of the tenant's admins (`access.grants.manage`). Choose a file, read
the report, tick what to replace, install. Or choose the tenant's items, name the pack and download it.

| Route (host, tenant of the token) | |
|---|---|
| `GET /api/admin/packs/catalog` | What each module can put in a pack. |
| `POST /api/admin/packs/export` `{ id, version, name, selection: [{ type, key }] }` | The pack. What the chosen items require is added. |
| `POST /api/admin/packs/preview` `{ pack, replace }` | The report. |
| `POST /api/admin/packs/install` `{ pack, replace, stamp }` | Installs as previewed. |

Each module also checks the caller's own rights (for example `dynamicfields.manage`). A tenant admin without them sees
items that block and say which right is missing.

## From a tenant seed

A [tenant seed](/backend/tenant-seeds/) can carry packs:

```csharp
var seed = new TenantSeed(/* … */) { Packs = [newsArticle] };
```

After the tenant's modules initialize, the host installs them in order as the platform itself (no user, so no user's
rights are checked). It replaces nothing. A pack that cannot be installed makes the seed `Failed` with the reason, and
the next cycle tries again. The modules must be loaded on the reconciling replica: with no user there is no token to
call another pool with.

The Organization connector does not fill `Packs` yet.

## Taking part from a module

Declare the provider (the key **is** the module id) and register it:

```csharp
Providers = [new ModuleProvider(ProviderContracts.ConfigurationPack, "dynamicfields")]
// services
services.AddScoped<IConfigurationPackContributor, DynamicFieldsPackContributor>();
```

`IConfigurationPackContributor` has `ListAsync`, `ExportAsync`, `PlanAsync`, `ApplyAsync` and `UndoAsync`. The host
calls it in process, or over `providers/configuration-pack/{module}` when the module runs in another pool
(`Providers:RemoteBaseUrl`). A module must:

- check the caller's rights unless the request says `System` (only the host sets it, in process);
- change nothing in `PlanAsync`;
- save all of its part or nothing in `ApplyAsync`, and return an `Undo` token for what it changed;
- answer `skip` for what the tenant already has.

One operation may take `Providers:PackTimeout` (two minutes).
