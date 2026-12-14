---
title: Template library
description: The Studio's Templates pane lists field templates (DynamicFields displays) and post templates (document templates), with filters, live previews, apply with a dry run, and saving a design or a look as a template.
sidebar:
  order: 4
---

The **Templates** pane is in both Studios. What it lists follows your selection on the canvas:

| Selected | Lists | Owned by |
| --- | --- | --- |
| A content | **Field templates**: the [displays](/modules/dynamic-fields/displays/) of its field | DynamicFields |
| A region or nothing | **Post templates**: the document templates of the post's kind | ContentDesigner |

A breadcrumb moves from the field up to the post. A content inside another, or one shown through the body with no place
of its own in the view, takes no template of its own: the pane says so and offers to select its holder.

## Find a template

- Search folds Arabic spelling variants, and matches are highlighted.
- Filter chips: **All**, **Used** (field templates), **Organization**, **Starter**, **Mine**, **Fits** the current view,
  **Ready for AMP**, and tags. Your choice is remembered.
- Cards draw a preview when they scroll into view; post templates draw as small pages. Lists load 20 at a time.
- Hovering or focusing a field template shows it on the canvas as a dashed preview that changes nothing.

Keyboard: arrows move (mirrored in right to left), Home and End jump, Enter applies to this view, Shift+Enter to every
view, Esc clears the preview.

## Apply

- **Field template**: **Apply to this field** (this view) or **All views**. Each is one undo step.
- **Post template**: **Apply…** opens a window built from a dry run, which shows the views that would change and the
  template each content would get, then applies everything as one undo step. The API is
  `POST /api/contentdesigner/posts/{postId}/design/apply-template?dryRun=true` with `{ version, templateId, views? }`.

A user who may not arrange the post sees no apply or save button.

## Save

| Button | Creates | Needs |
| --- | --- | --- |
| **Save current look as template…** (a content) | A **draft** display in DynamicFields, applied to the content | `dynamicfields.displays.draft` (or `dynamicfields.displays`) |
| **Save this post's design as template** | A document template of the post's kind (the post's own contents are not kept) | `contentdesigner.templates` |

## Post template details

A document template has a name and description in Arabic and English, up to 20 tags of up to 50 characters, an optional
preview image and a default flag per kind. It can be listed by other modules through the
[lookups](/backend/lookups/) `contentdesigner.templates` (filters for kind, default, tags and origin) and
`contentdesigner.template-tags`, both with `contentdesigner.read`.

| Dialog | For | Needs |
| --- | --- | --- |
| `Module.ContentDesigner/pick-post-template` | Pick a post template (`picker:post-template`) | `contentdesigner.read` |
| `Module.ContentDesigner/apply-post-template` | The apply window | `contentdesigner.arrange` |
| `Module.ContentDesigner/save-post-template` | Save the design as a template | `contentdesigner.templates` |

The field-template pickers belong to DynamicFields; see
[Template library](/modules/dynamic-fields/displays/#template-library).

`ContentDesigner:Studio:DefaultCulture` (default `ar`) sets the language, and so the direction, of a post that has
none of its own.
