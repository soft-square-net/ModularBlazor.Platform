---
title: Widgets
description: "The Widgets runtime module: sidebar, home widgets and related posts of the public site, edited per tenant with history and restore, and switched off per post."
---

**Widgets** (repository
[`ModularBlazor.Module.Widgets`](https://github.com/soft-square-net/ModularBlazor.Module.Widgets), module id `widgets`,
schema `widgets`) fills the named areas of the [public site](/modules/site/) with a sidebar, home-page lists and related
posts. Site asks it once per page and places finished HTML fragments; the module's settings stay its own. It is built on
Platform `1.0.0-preview.34`. These pages were written from the source; the module was not run while writing them.

## Areas

A closed list. The part before the dot is the page kind: `home`, `section`, `tag` or `post`.

`home.after-list`, `home.sidebar`, `section.sidebar`, `tag.sidebar`, `post.sidebar`, `post.after-body`

## Widget types

Each widget has an `id` (unique in the settings), a `type`, `enabled`, a `title` per language (none: no heading) and `options`.

| Type | Options | Shows |
| --- | --- | --- |
| `latest` | `limit` 1 to 20 (default 5), `termId` (optional) | The newest posts, of all or of one section term. On a post page, never that post |
| `section` | `termId` (required), `limit` | The newest posts of a section term |
| `related` | `limit` | Posts related to the post, from Module.Seo's `/api/seo/related`. When Seo gives none: the newest of the post's section, and when that gives none, the newest of all. Only in `post.*` areas |
| `slider` | `limit`, `termId` (optional), `hold` 0 to 60 seconds (default 6; 0: the reader moves it), `direction` (`auto`, `ltr`, `rtl`) | The newest posts as a slideshow: headline, summary, lead image and link each. In any area. Without script it stays a plain list |
| `standings` | `tournamentId` (required), `teamId`, `limit` | The top rows of each table of a published tournament, as the Tournament module's own finished HTML. `teamId` keeps only the table that team is in |
| `next-matches` | `tournamentId` (required), `teamId`, `limit` | The next matches not yet played, of the tournament or of one team. Same source |
| `featured-properties` | `purpose` (`sale` or `rent`), `city`, `propertyType`, `base`, `limit` (at most 12 shown) | Cards of the featured listings on the market of the Real Estate module. `base` is where the site shows listings (default `/{language}/properties`) |
| `latest-properties` | the same | The newest listings on the market. Same source |
| `text` | `text` per language, at most 1000 characters, no `<` or `>` | One paragraph per line |

A widget whose source fails or has nothing is left out; the others stay. The tournament and property types are also left
out when their module is not installed.

### The slider

The `slider` widget writes a list marked `data-mud="page-slider"`. The [public site](/site-module/how-it-works/#widgets) adds
MudTail's slider script to a page that holds one, which turns the list into a slideshow (`hold` and `direction` become
`data-hold` and `data-direction`); without the script, or without JavaScript, the page keeps the plain list. Not tried in a
browser.

## Settings are versioned

A tenant keeps one settings document. A tenant that never saved is at **version 0**, the starter: the newest posts
("Latest news" / «آخر الأخبار») in `home.sidebar` and `post.sidebar`, and a related list ("Read also" / «اقرأ أيضًا») in
`post.after-body`. Each save is the next version; earlier ones stay in the history with who, when and a note. A save names
the version it was based on and is refused (409) if someone saved since. Restoring saves an earlier version again as the newest.
A save allows at most 20 widgets per area and 100 in all.

Saving publishes `widgets.changed.v1` (`{ tenant, version }`, plus `postPublicId` for a post's override), on which Site
renews the tenant's cache, so a change shows at once.

## Per post

In the Content Designer studio, holders of `widgets.place` get a **Widgets** pane for the open post. It switches off
`post.sidebar`, `post.after-body` or single widgets on that post. The same permission lets them place a `widget-area` block
in a design, which Site later fills. See [Content Designer](/modules/content-designer/).

## Admin pages

The menu entry **Widgets** opens `/widgets` (per area: add, reorder, switch off, Arabic and English titles, options) and
`/widgets/history` (versions, open, restore). The pages open for any signed-in user and the API decides what they may do.

## API

Under `/api/widgets`. See [permissions](/modules/widgets/permissions/) for who may call what.

| Method and route | What |
| --- | --- |
| `GET /settings`, `PUT /settings` | Read, or save the next version (`{ version, areas, comment? }`) |
| `GET /settings/history`, `GET /settings/history/{version}` | The history and one version |
| `POST /settings/restore/{version}` | Save an earlier version again |
| `GET`, `PUT`, `DELETE /posts/{post}/overrides` | What is switched off on one post |
| `GET /public/page?kind=&post=&section=&lang=` | Anonymous: the page's widgets |

The public answer is `{ version, areas: { "<area>": [ { id, type, html } ] } }`. `html` is encoded, without script, `style`
attributes or event handlers. A page with no widgets is a 404 problem whose detail starts `No widgets: `.

## Settings and install

| Setting | Default | Meaning |
| --- | --- | --- |
| `Widgets:ApiBaseUrl` | empty | The gateway's address, used to read Content's lists and Seo's related posts. Empty: only text widgets can show |
| `Widgets:RequestTimeoutSeconds` | `5` | Timeout of one call to Content or Seo |
| `Widgets:MaxPageSize` | `100` | Largest history page |

Zip the build output of `WebApi.Modules.Widgets.Web`, upload it on **Host Modules** and activate it, then set
`Widgets:ApiBaseUrl`. On **Client Modules** upload `soft.square.net.WebApi.Modules.Widgets.Client.dll` first, then
`soft.square.net.Module.Widgets.dll`. On the site, `Site:Widgets:Enabled=false` turns widgets off for every tenant.
