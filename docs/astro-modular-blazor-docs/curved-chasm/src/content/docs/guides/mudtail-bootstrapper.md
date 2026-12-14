---
title: MudTail Bootstrapper
description: "Pick the MudTail parts you use and build one matching CSS file and one JavaScript file."
sidebar:
  order: 21
---

The bootstrapper (`src/MudTail/scripts/bootstrap/`) builds one stylesheet and one script that hold the
[Lite](/guides/mudtail-lite/) core and only the parts you pick. Use it when a page needs, say, tabs and a data table,
and should not carry the dock or the code editor.

## Use it

Run these in `src/MudTail`, after `npm install`:

```powershell
npm run bootstrap -- list                                  # the components, and what each requires
npm run bootstrap -- resolve datatable tabs                # what the selection pulls in, and what it leaves out
npm run bootstrap -- build my-admin datatable lookups      # writes dist/bootstrap/my-admin/
```

A build writes `<name>.css`, `<name>.js` and `report.json` (the selection, the added requirements and the sizes).
A bundle name is lowercase letters, digits and dashes. `--out <dir>` changes the output folder. Selecting nothing gives
the core alone. A misspelled id is an error, so no part is silently dropped.

## Using the output

Load the stylesheet with a `<link>` and the script as a module. The script keeps `gsap`, `lucide` and
`monaco-editor` as **bare imports**, so pass it through your bundler or give the page an import map.

```js
import { initTheme, MudDataTable } from './dist/bootstrap/my-admin/my-admin.js';
import './dist/bootstrap/my-admin/my-admin.css';

initTheme();
```

The bundle contains the core. Do not load `mudtail` or `mudtail/lite` on the same page: that would be a second copy of
the theme, locale and icons.

## What is in the core

Theme tokens, base, grid, typography, buttons, forms, cards, the tooltip, i18n, icons, the `data-mud` behaviours and
the plugin system.

## Components

| Id | Requires (added for you) |
| --- | --- |
| `accordion`, `tabs`, `dialogs`, `drawers`, `windows`, `progress` | none |
| `loading` | `progress` |
| `edit-form` | `dialogs`, `loading` |
| `datatable` | `edit-form`, `dialogs`, `loading` |
| `lookups`, `stat-hero`, `tree`, `dock`, `richtext`, `monaco`, `designer` | none |
| `explorer` | `tree` |
| `image-editor` | `loading`, `progress` |
| `appbar`, `df-blocks`, `site` | none; stylesheet only |

Requirements are followed all the way: `datatable` also brings `progress`, through `loading`.

`site` is the public-site styles (editorial, sports, gallery, the site shell). The scripts for lightbox, ticker,
mega-nav and reveal are already in the core. `monaco` still needs Monaco and its workers served by your host.

## How it is built

The stylesheet is a generated SCSS file that `@use`s the chosen partials, compiled by sass. The script is a generated
module that re-exports the chosen Lite entries, bundled by Vite, which removes unused code. The sources are the same as
the full and Lite builds.

`manifest.mjs` lists each part: its stylesheet partials, script entries, modules, `requires` and marker class names.
A new Lite part needs a line there; a test checks this.

## Limits

- **Not selectable:** the Animator, video, XR, ads and maps plugins, which are separate builds.
- **Not selectable yet:** the [Journal Entry Grid](/guides/mudtail-journal-grid/). It is on `main` but missing from the
  manifest, so the manifest's completeness test is expected to fail until a line is added.
- **Samples do not work on a fresh checkout:** `npm run build:bootstrap` and the `samples` command read
  `scripts/bootstrap/samples.json`, which is not in the repository (a `*.json` rule in `.gitignore` excludes it). The
  generator test imports the same file. Use `build <name> <ids…>` instead.
- The core script always contains a few utility selectors such as `mud-appbar`, `mud-toolbar`, `mud-drawer` and
  `mud-tabs`. Only an unselected part's **stylesheet** is guaranteed to be absent.
