---
title: The new Studio
description: The second Studio route of ContentDesigner, with one dock, four role workspaces (Writer, Editor, Designer, Admin), a grouped toolbar, Ctrl+K, saved layouts and tenant defaults, and the switch that turns it on.
sidebar:
  order: 2
---

The new Studio lives next to the classic one, at `/contentdesigner/studio-new/{postId}`. The classic route
(`/contentdesigner/studio/{postId}`) still works. Both use the same panes, server and data; only the shell differs.
The interface is Arabic and right to left by default, and English follows the user's UI language.

:::note[Status]
Read from the module's `main` (up to PR #129). A further visual redesign (icon-only toolbars, translated post text in
the Studio, language buttons on the canvas) is **not on `main`** yet, so this page does not describe it.
:::

## Turn it on

The tenant setting `newStudio` says whether the new Studio is offered:

| Value | Effect |
| --- | --- |
| `off` | Only the classic Studio. This is the value for tenants that existed before the setting |
| `on` | The new Studio is the default; a user can go back to the classic one. New tenants start with this |
| `new-users` | The new Studio is the default for users who never opened the classic one and have not chosen |

It is changed through the API only (there is no admin page for it): `PUT /api/contentdesigner/studio-settings` with
`{ "newStudio": "on" }`. That needs `contentdesigner.layouts.manage` (a tenant admin has it through
`access.grants.manage`, see [permissions](/modules/content-designer/permissions/)). `GET` on the same route needs
`contentdesigner.read`.

Each user's own choice is remembered. The classic Studio shows **Try the new Studio** when it is offered; the new one
has **Switch to the classic Studio** in its Layout menu.

## Workspaces

A workspace is a named default layout of one dock. The Studio picks the highest one your rights allow, and you can
switch to any lower one from the **Layout** menu, with Ctrl+K, or with Alt+1 to Alt+4. The choice is remembered.

| Workspace | Offered when you hold | Alt |
| --- | --- | --- |
| Writer | anything less than the rows below | 1 |
| Editor | `contentdesigner.arrange` on the post | 2 |
| Designer | `contentdesigner.structure` and `contentdesigner.views` | 3 |
| Admin | `contentdesigner.layouts.manage` | 4 |

While `ContentDesigner:Studio:ImplyNewPermissions` is `true` (the default), `arrange` also gives `structure` and
`views`, so everyone who may arrange a post starts in **Designer**.

The default panes (open, or folded into a side strip). Panes from other modules (AI assistant, SEO, Ad slots) appear
only when that module is installed.

| Workspace | Open | Folded |
| --- | --- | --- |
| Writer | Canvas, Tasks, Contents, Ready to send, Properties, AI, SEO, Activity | History, Workflow |
| Editor | Canvas, Contents, Structure, Problems, Workflow, Activity, Properties, AI, SEO, History | Templates, Blocks palette (Toolbox), Ad slots |
| Designer | Canvas, Output, All views, Structure, Toolbox, Templates, Problems, JSON-LD, Formats, Properties, Ad slots, History | Contents, AI, SEO, Workflow, Activity |
| Admin | Canvas, Output, All views, Contents, Structure, Toolbox, Templates, Problems, Workflow, Activity, JSON-LD, Formats, Properties, History, AI, SEO, Ad slots, Layout manager | none |

A pane you have no right to is not offered at all: the Toolbox needs `structure`; Output, JSON-LD and Formats need
`source`; All views needs `views`; the Layout manager needs `layouts.manage`.

## The Writer workspace

A focused canvas for people who write and do not lay out:

- a **task rail**: headline and summary, body, media, SEO basics, ready to send. Each step is to do, done, needs
  attention or optional; a click selects the part or opens the pane;
- **Ready to send**: the same findings as the Problems pane, errors first (they block publishing) and warnings after,
  with a **Fix** link where a finding points at a part;
- **Add block** under the canvas, which places one of the post's own contents that the view does not show yet;
- a **format bar** over selected text (bold, italic, headings, lists apply in place; **Link** opens the editor). What it
  offers follows Content's rich-text right for that content;
- layout and ad slots are shown read only when you lack `contentdesigner.structure`.

## Toolbar, search and shortcuts

The toolbar is grouped: Navigate, Edit, Insert, View, Check, Publish, Window. Labels show from 1280 px; groups that do
not fit fold into a **More commands** menu. A command you may not use is left out.

| Key | Does |
| --- | --- |
| Ctrl+K | Search commands, workspaces and panes (Arabic spelling variants and both digit sets match) |
| Alt+1 to Alt+4 | Writer, Editor, Designer, Admin |
| Alt+0 | Reset layout |
| F8 | Next problem |
| Ctrl+S, Ctrl+Z, Ctrl+Y | Save, undo, redo |
| Ctrl+Shift+F | Focus mode |

Below 700 px the Studio shows one pane at a time, with tabs along the bottom. That layout is not saved.

## Layouts

Which layout a workspace opens with, strongest first:

1. **your own** saved layout, kept per user and workspace;
2. the **tenant default** for that workspace;
3. the built-in layout.

- **Save layout as…** keeps a named layout (at most 10 per workspace, names up to 40 characters, 16 KB each).
- **Reset layout** drops your saved layout.
- A pane added by an update is added to a saved layout; you do not have to reset.
- While you act as another member (Impersonation), the platform refuses to save preferences, and the Studio says that
  layouts are not saved.

### Layout manager (Admin)

In the Admin workspace, holders of `contentdesigner.layouts.manage` choose, for each workspace, which panes are offered
and can **save the current layout as the tenant default** (of the workspace on screen) or restore the built-in one. The
canvas and the Layout manager cannot be hidden. API: `GET /studio-layouts` (`contentdesigner.read`), `PUT` and `DELETE
/studio-layouts/{workspace}` (`contentdesigner.layouts.manage`).

## A post that does not open

The new Studio says whether the post does not exist (404) or you may not see it (403), with a link back to the list.

## See also

- [Views and pages per device](/modules/content-designer/views/)
- [Template library](/modules/content-designer/templates/)
- [Ad slots in designs](/modules/content-designer/ad-slots/)
