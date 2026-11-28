---
title: Upgrading a module to preview.9
description: What changes for a runtime module on ModularBlazor 1.0.0-preview.9 - user names, the My work core module, work-item types and removed work items.
sidebar:
  order: 20
---

Version `1.0.0-preview.9` adds user names and the **My work** core module. A module that uses neither only bumps its
packages: no migration, no code change. It ships the same six packages as preview.8.

## 1. Bump the packages (every module)

In `global.json`, set `soft.square.net.ModularBlazor.Module.Sdk` to `1.0.0-preview.9`, and set
`ModularBlazorPlatformVersion` to `1.0.0-preview.9` where a project reads it. Build and run the tests.

A module built against preview.8 still loads on a preview.9 host. `WorkItemSnapshot` keeps its constructor
(`Sequence` is a new optional property).

## 2. Modules that publish work items

- **Declare each type** in the manifest with `WorkItemTypes`: the item's page (`PagePattern`) and the closed states.
  Without it, items are listed with no page, and finished ones stay in the list. See
  [My work: what a module declares](/backend/my-work/#what-a-module-declares).
- **Publish `work-item-removed`** with `PublishWorkItemRemoved` when an item is deleted or archived. See
  [Removing an item](/backend/my-work/#removing-an-item).
- Optionally set `Sequence` on every event of an item.
- A module that does this must run on a **preview.9 host**: older hosts have neither the manifest property nor the
  event type in their contracts.

## 3. Show names instead of ids

Inject `IUserNameService` in client pages, or `IUserNames` in server code that handles a signed-in request. See
[User names](/backend/user-names/). These need a preview.9 host (WebApi, Blazor client **and** identity service).

## 4. Deploying the platform

- **Upgrade the identity service first**, or together with the WebApi. An older one has no `user-names` endpoint, and
  `POST /api/identity/users/names` then answers 503.
- The WebApi calls the identity service at `Auth:Authority`. Set `Auth:UserNames:BaseUrl` if it needs an internal address.
- `mywork` is a new **core module**. A pool with a `Modules:Enabled` list applies it only if the list names `mywork`.
  It creates the schema `mywork` in each tenant database, and needs the broker to hear modules in other pools.
- Route `/api/my-work` in your gateway to a pool that applies `mywork`, if the gateway routes by module.
- The list starts empty: it fills from events published once `mywork` runs.

## 5. Removed: the identity module's user directory

`GET /api/identity/users` and `GET /api/identity/users/{userName}` are gone and now answer 404. They gave every
signed-in caller, of any tenant or none, the users listed in the `identity` module's settings, **with their email
addresses and roles**. The platform did not call them.

- To show people's names, use [User names](/backend/user-names/): display names only, for active members of the tenant.
- To manage a tenant's members, use the identity service's admin API (the Identity admin module).
- The `Identity:Users:*` settings are removed too, with the public types `UserDirectory`, `UserAccount` and
  `IdentityModuleOptions`. When the host upgrades the core module, it drops the stored values of those settings.
- If you entered real people there, any signed-in user of a release up to preview.8 could read them.

## Checklist

- [ ] Platform packages on `1.0.0-preview.9`; build and tests pass.
- [ ] Work-item modules declare `WorkItemTypes` and publish `work-item-removed`.
- [ ] Identity service, WebApi and Blazor client run preview.9.
- [ ] `mywork` is applied by one or more pools.
- [ ] Nothing of yours calls `GET /api/identity/users` or `/users/{userName}`.
