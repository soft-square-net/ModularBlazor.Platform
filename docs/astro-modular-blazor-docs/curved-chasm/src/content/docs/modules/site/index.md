---
title: Site
description: The Site runtime module, a tenant's public website. Server-rendered HTML of published posts at their addresses, AMP pages, redirects and 410 for takedowns, a sitemap and robots.txt, read from Content and ContentDesigner's anonymous routes.
---

> **Status: implemented** in the repository
> [`ModularBlazor.Module.Site`](https://github.com/soft-square-net/ModularBlazor.Module.Site) (wave 6 B2, PR #1, with
> the gateway rules corrected in PR #2), on Platform 1.0.0-preview.10. Not checked: AMP validity, and the migrations on
> SQL Server, MySQL and Oracle (PostgreSQL ran live).

**Site** is the public website of a tenant, as a runtime module. Its pages are plain HTML rendered on the server: no
Blazor, no sign-in, no client module. It shows **published data only**: it reads Content's anonymous
`/api/content/public` routes and ContentDesigner's anonymous `/api/contentdesigner/render` routes, and sends the tenant
in `X-Tenant`, with no token or cookie from the reader.

:::note[Reader formats (Personalized Formatter F3)]
The site may show a post in another page format, chosen in the reader's browser after the canonical page loaded
(`/site-formats.js`, `?format={key}` variants that are `noindex`), under a per-tenant consent mode set in
Module.Readers. See [Page formats](/modules/content-designer/formats/#reader-formats-on-the-public-site-modulesite-and-modulereaders-f3).
:::

## What it serves

Paths as a reader sees them on the site's host name:

| Path | Answer |
| --- | --- |
| `/{prefix}/{slug}` | The published post at that address (the prefix may hold slashes; matching is exact). **301** when the address moved, **410** when the post was taken down, 404 otherwise |
| `/amp/{publicId}/{slug}` | The post's AMP page. The slug decides the language; an earlier or wrong slug gets a 301 to the right one |
| `/sitemap.xml` | Every published address, with `hreflang` alternates; above 500 posts, an index of `/sitemap-1.xml`, ... |
| `/robots.txt` | Allows everything and names the sitemap |

`?lang=` asks for a language and is kept on redirects. `/` is a 404: the module has no home or section pages yet.

## The page of a post

1. The published design from [ContentDesigner](/modules/content-designer/), served as the renderer wrote it.
2. When the renderer answers 404 (no published design, or ContentDesigner not installed): the **default template**,
   responsive, in the post's language (right to left for Arabic), with canonical and AMP links. It shows the headline,
   summary, date, the standard body fields and the text of blocks. **It shows no images or media**: publish a design for
   those. Formatted text goes through an allow-list sanitizer.
3. Any other renderer answer is a **503** that nothing caches, never the default template.

## Gateway and tenants

The platform needs no route at the root. The gateway sends the **site's host names** to this module:

| On the site host | Goes to |
| --- | --- |
| `/_content/**` | The WebApi unchanged: it serves public client modules' files there, MudTail's stylesheets among them (after `1.0.0-preview.16`; see [Hosting](/guides/hosting/#public-site-stylesheets)). With `1.0.0-preview.11` to `.16`: `/_content/soft.square.net.UI.MudTail/css/**` to the Blazor client host |
| `/api/storage/public/**`, `/api/storage/links/**` | The WebApi unchanged: public images, and the path a public image redirects to |
| everything else, `/{path}` | The WebApi at `/api/site/web/{path}` |

On every site route the gateway **removes the client's `X-Tenant` header**, so the host name alone chooses the tenant.
Add each site host name to its tenant's **Hosts** on the Tenants page.

:::caution[Route order]
The site routes need orders **below** every other route's (`-1` and `-2`). The platform's `/{**catch-all}` has order 0,
and the lower order wins even over a route that names a host. With positive orders no site route is used: pages answer
401, and the whole WebApi is reachable on the site's host name.
:::

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `Site:ApiBaseUrl` | empty | The gateway's address for Content and ContentDesigner. **Required**: pages answer 503 until it is set. Not a site host name |
| `Site:PublicBaseUrl` | empty | The site's absolute address for the sitemap and robots.txt (`{tenant}` allowed) |
| `Site:DefaultCulture` | `en` | The language when the text does not say, and of error pages |
| `Site:CacheSeconds` | `60` | How long an answer is kept at most (`0`: no cache) |
| `Site:StampCheckSeconds` | `2` | How often each replica looks for a publication change |
| `Site:BrowserCacheSeconds` | `0` | `0`: browsers and CDNs check every time (ETag, 304) |

For designed pages also set, in ContentDesigner: `SiteBaseUrl` (the canonical and AMP links point here),
`AssetUrlTemplate=/api/storage/public/{tenant}/{id}` with the images in a public Storage folder, and its service client
with `dynamicfields.read` in each tenant (for JSON-LD).

## Caching

Answers are cached in memory per tenant and language. Each tenant has one **stamp** in the module's database, part of
every key. Content's `post-published`, `post-updated` and `post-unpublished` events and ContentDesigner's
`design-published` give the tenant a new stamp, which retires everything of that tenant at once. Other replicas see it
within `StampCheckSeconds`; a lost event is bounded by `CacheSeconds`. A takedown is never delayed.

## Installing

Zip the build output of `WebApi.Modules.Site.Web`, upload it on **Host Modules** and activate it (tenant migration
`Initial`). Then set `Site:ApiBaseUrl`, give the tenants their site host names and add the gateway routes. Content is
required; ContentDesigner is optional. The reads go through `ISiteSource`, shaped so a [Readers](/modules/readers/)
implementation can replace Content later (not built).
