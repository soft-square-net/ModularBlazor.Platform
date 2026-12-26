---
title: Upgrading from preview.42 to preview.49
description: "What each Platform preview from preview.43 to preview.49 added (21 to 26 December), and what a host or module has to do: first-start catalog reads, client module settings merge, EF interceptors, Animator player and home pages."
sidebar:
  order: 21
---

Previews `1.0.0-preview.43` to `1.0.0-preview.49` are git tags of the Platform repository, made between 21 and 26
December. A module that uses none of the items below only bumps its packages. This page was written from the tags and
the merged pull requests; whether every package of each tag is published to the feed was not checked.

## What each tag holds

| Tag | Pull requests | What |
| --- | --- | --- |
| preview.43 | #229 to #234 | MudTail calendars (`MudTailCalendar`, `MudTailTaskCalendar`), the document lines grid (`MudTailLinesGrid`, `DocumentLines` records in `ModularBlazor.Abstractions`), docs |
| preview.44 | #235, #236, #237, #240, #241 | House ads and the house bidder in the ads plugin, refresh, the Animator page slider (RTL, accessibility), Google ads in the video player (IMA) |
| preview.45 | #242 to #248 | The page slider documents and standalone build, our video ads counted without consent, dark-theme native controls and select lists, the client module inspector re-read (#247), `ITenantDataKeys` and `TenantDataCipher` |
| preview.46 | #249 | `IFileIngest` (store a file without a browser upload) |
| preview.47 | #250 | Client module settings merge |
| preview.48 | #251 | `TenantEfServices` carries a module's EF interceptors |
| preview.49 | #252 to #257 | `Shell:HomePage` as a list, one current menu entry and a fresh page after Act as, the person field's layout, the keyword link button in the text editor, full-width pictures, display value spacing |

## 1. Bump the packages (every module)

Raise the Platform packages to the preview you need. Pin the version once, as the module's `global.json` does.

## 2. What happens on a host at its first start

- **Client module catalog.** `ClientModuleInspector.CurrentVersion` is now 2. Every installed client module is read
  again once, from its stored files: routes, layouts, menu, contributions, dialogs, file handlers, layout details and
  platform version. Settings an admin edited, the stored files and the assets stay. A version whose files are missing is
  skipped. You no longer have to upload an installed module again after the inspector learns to read something new
  ([details](/guides/blazor-webapi-client/#client-module-management)).
- **Settings the code declares** (styles, scripts, route prefixes, dependencies, layout, name) are merged three ways
  with what the admin edited. Modules installed before this have no baseline: single settings stay, lists only gain what
  the code declares, so an entry an admin removed earlier may come back once.
- Scripts and styles of `UI.MudTail` itself are files of that module: a host that installed it keeps the old ones until
  it is uploaded again ([Client module re-upload](/guides/mudtail-in-astro/#recent-mudtail-changes)).

Neither was tried on a real host with many installed modules.

## 3. Modules that need a change

| If your module | Do |
| --- | --- |
| Registers a singleton EF `IInterceptor` on `AddTenantDbContext` | Needs preview.48 or later; before, EF threw at first use ([tenancy data](/backend/tenancy-data/)) |
| Fetches files on its own (an import feed) | Use `IFileIngest` from preview.46 ([provider contracts](/backend/provider-contracts/#file-ingest)); handle `NoStorage` |
| Wants per-tenant encryption of stored text | `ITenantDataKeys` and `TenantDataCipher` from preview.45; store the wrapped key in your own tenant database |
| Plays Animator scenes with `mudtail/animator/player` | `registerAnimatorPlugins` is no longer exported, `await api.prepare(scene)` before `createPlayer()`, and copy the player's chunk files with it |

## 4. Hosts

- `Shell:HomePage` may name several pages separated by commas ([menus](/guides/menus/#the-home-page)).
- Starting or ending Act as now makes the current page again, and `/` waits for the new menu.
- Pages that load `mudtail.min.css` and show a Dynamic Fields display get tighter: the display's **Spacing** alone sets the
  gap between values.
