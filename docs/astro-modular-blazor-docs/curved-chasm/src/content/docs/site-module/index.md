---
title: The Site module
description: What Module.Site is, what it depends on, and which page of this section to read for your job.
sidebar:
  order: 1
  label: Overview
---

**Module.Site** (repository `ModularBlazor.Module.Site`, module id `site`) is the public website of a tenant. It is a
runtime module of the platform. Readers ask it for a URL and get back finished HTML: there is no Blazor, no sign-in and
no client module on the public pages.

It holds no content of its own. For each request it reads **published data** from other modules over their anonymous
HTTP APIs, with the tenant in the `X-Tenant` header, then assembles the answer:

| Part of the page | Comes from | Needed? |
| --- | --- | --- |
| Posts, addresses, moved and taken-down addresses, lists of posts | Content, `/api/content/public` | Yes |
| The designed page of a post | ContentDesigner, `/api/contentdesigner/render` | No. Without a design, Site uses its own default template |
| Site settings, manual redirects, head values, crawl files and feeds | Module.Seo, `/api/seo/site` | No. Site has plain fallbacks |
| Display ads, house ads, video ad plans and `ads.txt` | Ads Server, `/api/ads/public` | No. Pages are served without ads |
| Sidebar and after-body boxes, and the slider | [Widgets module](/modules/widgets/), `/api/widgets/public` | No. Pages are served without widgets |
| Layout of the home, section, tag, author, post-kind and undesigned post pages | [SiteTemplates module](/modules/site-templates/), `/api/sitetemplates/public/page` | No. Pages keep the built-in layout |
| Tournament pages and the match card on match reports | Tournament module, `/api/tournament/public` | No. Off by default (`Site:Tournaments:Enabled`) |
| Pages of any other module (for example property listings) | That module's pages endpoint, set in `Site:ModulePages` | No. Off until configured |
| Newsletter sign-up pages | Audience service, `/api/audience/public` | No. Off by default |
| Which reader formats a tenant allows | Module.Readers, by integration event | No. `Site:Formats:*` settings apply |
| App-link files for Android and Apple | The Readers service, `Site:ReadersApiUrl` | No. They answer 404 |

In its own tenant database (schema `site`) the module keeps only three small things: a cache stamp, which posts were
taken down, and the reader-format settings Module.Readers sent.

## Who reads which page

| You want to | Read |
| --- | --- |
| Understand what happens between a URL and the HTML that comes back | [How it works](/site-module/how-it-works/) |
| Find the class that does something, or review the code | [Classes](/site-module/classes/) |
| Install it, configure it, point a domain at it, or fix a site that does not answer | [Using the module](/site-module/using/) |
| Design the pages of posts so they work well on this site | [Design guide](/site-module/design-guide/) |
| Choose which posts appear on the home, section and tag pages, or query them | [Querying posts](/site-module/querying-posts/) |
| See the tournament pages, module pages and the other features added since 20 December | [How it works](/site-module/how-it-works/#tournaments) |

For a one-page summary of the module next to the other modules of the platform, see [Modules: Site](/modules/site/).

## The layers

The code is in four projects, in Clean Architecture order:

- `WebApi.Modules.Site.Core`: the three stored aggregates and their rules.
- `WebApi.Modules.Site.UseCases`: what each address answers, the cache, the page assembly, the default template, the event handlers.
- `WebApi.Modules.Site.Infrastructure`: the HTTP clients of the other modules and the tenant database.
- `WebApi.Modules.Site.Web`: the manifest, service registration and the anonymous endpoints. This is the assembly the platform loads.

:::note[Source]
These pages were written from `ModularBlazor.Module.Site` `main` at commit `4b9833e` (pull request 50, 2026-12-26), by reading the code.
The module was not run while writing them. The tournament, module-page, house-ad, video-ad and slider features were not
tried in a browser or against the other modules' running services.
:::
