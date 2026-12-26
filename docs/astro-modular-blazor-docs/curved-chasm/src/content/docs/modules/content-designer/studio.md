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
Read from the module's `main` (up to PR #165).
:::

## The design v1 screens

The new Studio follows one design with two screens, **Designer** and **Writer**, switched in the title bar, which also
shows the post's title and kind, whether it is published and saved, and the live state. Someone who has only the Writer
workspace sees no switch, and the choice is remembered. The classic Studio is not restyled.

- Toolbars show icons only, each named by its tooltip.
- **ع** and **EN** buttons switch the canvas between Arabic and English. The other language shows the post's translation,
  and text typed there goes to that translation; values that are not text are saved to the content itself.
- One button fills the window and goes full screen (Ctrl+Shift+F).
- In Properties, **This view** or **All views** says where a change applies. **All views** changes every view that has its
  own design; linked views follow, and none is forked.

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
| Editor | Canvas, Contents, Structure, Problems, Workflow, Activity, Properties, AI, SEO, History | Templates, Blocks palette (Toolbox), Ad slots |
| Designer | Canvas, Output, All views, Structure, Toolbox, Templates, Problems, JSON-LD, Formats, Properties, Ad slots, History | Contents, AI, SEO, Workflow, Activity |
| Admin | Canvas, Output, All views, Contents, Structure, Toolbox, Templates, Problems, Workflow, Activity, JSON-LD, Formats, Properties, History, AI, SEO, Ad slots, Layout manager | none |

A pane you have no right to is not offered at all: the Toolbox needs `structure`; Output, JSON-LD and Formats need
`source`; All views needs `views`; the Layout manager needs `layouts.manage`.

## The Writer screen

The Writer has no dock. It is a screen of its own: a rail, the same canvas as the writing page, and one side column for
the chosen tab. A tab shows only when your rights and the tenant's Layout manager offer its pane.

| Tab | Holds |
| --- | --- |
| **Write** | **Ready to send** (steps to do, and problems with **Fix** links), the selected part's properties, and a card that opens the AI assistant |
| **Add** | The post's own blocks that the view does not show yet |
| **Media** | The post's contents |
| **AI**, **SEO** | The panels of those modules, when installed |
| **Notes** | Activity, history and workflow |

**Opening it for a post.** The address takes `?workspace=writer` (or another workspace the user has), which opens in that
workspace for this visit without changing the one they keep, and `returnTo` (an address inside the app), where the back
arrow goes. The person who made a post may arrange it while Content lets them edit it and it is in no unit; they still
need `contentdesigner.arrange` in its press and do not get the publish right.

**Writing a new story.** A new post's body is empty, so the Write and Add tabs offer **Add to the story**: paragraph,
heading, picture and quote, each written in Dynamic Fields' editor and created in the post through Content only when
saved there, after the selected block or at the end. **Story details** opens the post's own values (summary, main
picture, author, date) in the same editor. Content decides who may; a refused save opens the editor again with what was
typed, and the headline step counts a list of authors as written. The selected block's panel grows with its content, and
the floating format bar's icons are light on its dark background. Checked in the Arabic demo (write a post, add a picture
and summary, check, send); a refused save and the panel fixes were not all tried.

A format bar appears over selected text (bold, italic, link, heading, list, as the value's rich-text right allows).
Without `contentdesigner.structure` the layout and ad slots are read only.

One top bar holds the views, undo, redo, check, save and publish, and a menu with view options, full screen, Ctrl+K, the
workspaces and the classic Studio. A writer without the publish right sees no Publish button. The Writer has no dock
layout, so named layouts and Reset layout are not offered there.

### Send to desk

**Send to desk** is Content's own submit (`POST /api/content/posts/{id}/submit`). It shows only when Content allows it,
saves unsaved changes first (nothing is sent if the save is refused) and shows a refusal in Content's words. The title
bar says whether the post is being written or is at the desk. Errors in Ready to send do not block sending. A post owned
by a running workflow is refused while the tenant's workflow commands are on.

The AI card only opens the assistant: a card that suggests text on its own is not built.

## Widgets

With the [Widgets module](https://github.com/soft-square-net/ModularBlazor.Module.Widgets), holders of `widgets.place`
get a **Widget area** block in the Toolbox (area `post.sidebar` or `post.after-body`) and a **Widgets** pane, where a
post can hide an area or single widgets and insert an area block. The list of the site's widgets also needs
`widgets.read`. The page gets only the marker where widgets go; AMP pages get it only for `post.after-body`. If Widgets
does not answer, the pane says so and designing continues. The pane was tested against a mocked Widgets API.

## Toolbar, search and shortcuts

The toolbar is grouped: Navigate, Edit, Insert (with **Block** and **Ad slot**, which open those panes), View, Check
(with a problem count), Publish, Window. A command you may not use is left out.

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

- [Field values in the Studio and on pages](/modules/content-designer/field-values/)
- [Views and pages per device](/modules/content-designer/views/)
- [Template library](/modules/content-designer/templates/)
- [Ad slots in designs](/modules/content-designer/ad-slots/)
