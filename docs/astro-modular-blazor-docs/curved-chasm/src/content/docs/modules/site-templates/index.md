---
title: Site templates
description: "The SiteTemplates runtime module: lay out the public site's home, section and tag pages as rows of regions, with versions, history and a preview."
---

**SiteTemplates** (repository
[`ModularBlazor.Module.SiteTemplates`](https://github.com/soft-square-net/ModularBlazor.Module.SiteTemplates), module id
`sitetemplates`, schema `sitetemplates`) decides how the [public site](/modules/site/) lays out its home, section, tag, author and post-kind pages, and the
posts that have no design of their own. It holds no HTML, CSS or script: a template says which lists to show and where. Site draws it. It is built on
Platform `1.0.0-preview.26`. These pages were written from the source at commit `f5c98d5` (pull request 2, 2026-12-20); the
module was not run while writing them.

Designed posts stay with [Content Designer](/modules/content-designer/): a template for the `post` kind applies only to a
post that has no design.

## A template

One per page kind (`home`, `section`, `tag`, `author`, `kind` and `post`), at most 12 rows and 12 regions. A row has 1 to 3 regions whose widths, in
twelfths, add up to at most 12. Every template has exactly one `main` region.

| Region | Takes | Shows |
| --- | --- | --- |
| `main` | `display`, `limit` (1 to 100) | The page's own list, with paging |
| `posts` | `source`, `display`, `limit` (1 to 20), `title` | A fixed list: `latest`, a section `term`, a post `kind` or a `concept` |
| `widgets` | `area` | One area of the [Widgets](/modules/widgets/) module that belongs to the page kind |
| `text` | `title`, `text` per language | A heading and plain text, without `<` or `>` |

The page kinds:

| Kind | Page | `main` region | Widget areas |
| --- | --- | --- | --- |
| `home` | The home page | The latest posts | `home.after-list`, `home.sidebar` |
| `section` | A section page | The section's posts | `section.sidebar` |
| `tag` | A tag page | The concept's posts | `tag.sidebar` |
| `author` | An author's page | The author's posts (the photo, biography and links stay above the rows) | none |
| `kind` | The list page of a post kind (a content type) | The kind's posts | none |
| `post` | A post that has no design of its own | **The article** | `post.sidebar`, `post.after-body` |

Each widget area can be placed once. A text region with no words in the asked language is left out.

On a `post` template, other lists never repeat the post itself, its AMP page keeps one column, and a designed post keeps its
design. How Site draws the rows (repeated posts, page 2, missing sources) is in
[How it works](/site-module/how-it-works/#page-templates). Without the module, or without a template for a page kind, the
page keeps the built-in layout.

## Admin pages

The menu entry **Site templates** opens `/sitetemplates`: rows and blocks as forms for each page kind, suggestions for
sections, topics and post types, a preview in Arabic or English, and `/sitetemplates/history` with restore. A page without a
template can start from "a list and a sidebar" or "the list alone". The suggestions come from Taxonomies, Keywords and
Content with the signed-in user's rights; when a module is absent or refuses, the value can still be typed.

A save names the version it was opened at (409 if someone saved since) and publishes `sitetemplates.changed.v1`
(`{ tenant, version }`), on which Site renews the tenant's cache.

## API

Under `/api/sitetemplates`. See [permissions](/modules/site-templates/permissions/).

| Method and route | What |
| --- | --- |
| `GET /templates`, `PUT /templates` | The current templates (version 0: none saved), or save the next version |
| `GET /templates/history`, `GET /templates/history/{version}` | The history and one version |
| `POST /templates/restore/{version}` | Save an earlier version again |
| `GET /public/page?kind=&lang=` | Anonymous (`kind` is one of the six above): one page kind's template in one language; 404 problem `No template: ...` when it has none; `no-store` |

## Settings and install

The only module setting is `SiteTemplates:MaxPageSize` (default `100`). Upload the server module (the build output of
`WebApi.Modules.SiteTemplates.Web`) on **Host Modules** and activate it, then on **Client Modules** the API client
`soft.square.net.WebApi.Modules.SiteTemplates.Client.dll` and the admin pages `soft.square.net.Module.SiteTemplates.dll`.
On the site, `Site:Templates:Enabled=false` turns templates off.
