---
title: Site
description: The Site runtime module, a tenant's public website. Server-rendered home, section, tag, author, post-kind and post pages in language folders, AMP pages, redirects and takedowns, crawl files, ads and newsletter pages, read from anonymous routes.
---

> **Status: implemented** in the repository
> [`ModularBlazor.Module.Site`](https://github.com/soft-square-net/ModularBlazor.Module.Site) (wave 6 B2, PR #1, with
> the gateway rules corrected in PR #2), extended up to PR #50 (2026-12-26); it needs Platform 1.0.0-preview.20 or later. Not checked: AMP validity, and the migrations on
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
| `/` | 301 to the default language's home, `/{language}/` (the first language of Module.Seo's profile, else `Site:DefaultCulture`; on a language's own host, that language) |
| `/{language}/` | The language's home page: Content's latest posts |
| `/{language}/{term-slug}` | A section page. A term asked by id gets a 301 to its slug; a section or tag with no posts is a 404 |
| `/{language}/tags/{slug}` | A tag page (the prefix is Module.Seo's `tagPrefix`) |
| `/{language}/authors/{address}` | An [author's page](/site-module/how-it-works/#author-and-post-kind-pages): photo, biography, links and posts |
| `/{language}/{urlPrefix}` | A post kind's page, for a content type with a list page |
| `/{language}/{prefix}/{slug}` | The published post. 301 when the address moved, 410 when it was taken down, 404 otherwise |
| `/amp/{language}/{prefix}/{slug}` | The AMP page when Seo's `amp` is on, else 301 to the post. The old `/amp/{publicId}/{slug}` gets a 301 |
| `/robots.txt`, `/sitemap*.xml`, `/.well-known/tdmrep.json`, `/llms.txt`, feeds (`feed.xml`, `atom.xml`) | Forwarded to Module.Seo; without it, a plain sitemap and robots.txt, and 404 for the rest |
| `/{path}?format={key}`, `/site-formats.js` | A [reader format](/modules/content-designer/formats/) variant (`noindex`) and its chooser. A format the site allows but the post lacks answers 204; an unknown or disallowed one, 404 |
| `/{language}/tournaments`, `/{language}/tournaments/{id}`, `.../teams/{teamId}`, `.../matches/{number}` | The [tournament pages](#tournaments) of the Tournament module (off by default) |
| `/{language}/{prefix}[/...]` | [Pages of another module](#module-pages), for each `Site:ModulePages` entry |
| `/ads.txt`, `/app-ads.txt` | The tenant's ads.txt, from the [Ads Server](/ads-server/google-ad-manager/#7-adstxt) |
| `/_ads/floors`, `/_ads/currency.json`, `/_ads/plan`, `/_ads/media/{id}`, `POST /_ads/analytics`, `/_ads/house`, `/_ads/house-events`, `/_ads/video-events` | Forwarded to the Ads Server; see [Site and MudTail](/ads-server/site-integration/#the-paths-site-forwards) |
| `/newsletter`, `/newsletter/confirm`, `/newsletter/unsubscribe`, `/newsletter/ad-id` | The newsletter pages, with `Site:Audience:Enabled`; see [below](#newsletter-sign-up) |

The language folder is lower case, the home page ends with a slash and other pages do not; other spellings get a 301.
`?lang=` on a page redirects to that language. List pages take `?page=2`.

Every post and list page has breadcrumbs; post pages carry one JSON-LD script. A post without a design shows its
authors under the title, each linked to their [author page](/site-module/how-it-works/#author-and-post-kind-pages).
Keyword links an editor made in the text go to the keyword's tag page and outlive a renamed keyword. When the site runs on
a non-standard port, absolute links on Seo's primary host keep it (set `Site:PublicBaseUrl` with the port). With Module.Seo, its head values,
manual redirects, primary host, AMP switch and indexing switch apply.

## The page of a post

1. The published design from [ContentDesigner](/modules/content-designer/), served as the renderer wrote it.
2. When the renderer answers 404 (no published design, or ContentDesigner not installed): the **default template**,
   responsive, in the post's language (right to left for Arabic), with canonical and AMP links. It shows the headline,
   summary, date, the standard body fields and the text of blocks. **It shows no images or media**: publish a design for
   those. Formatted text goes through an allow-list sanitizer.
3. Any other renderer answer is a **503** that nothing caches, never the default template.

## Pages per device

A [designed post](/modules/content-designer/views/) may have a different page per view (`X-Design-Outputs` is not
`responsive`). The address stays the same:

- Mobile is told by the `Sec-CH-UA-Mobile: ?1` client hint; the user agent tells Tablet from Desktop and stands in when
  the hint is absent. Nothing known means Desktop. Pages send `Accept-CH: Sec-CH-UA-Mobile`.
- Site asks the renderer without `view` first, and asks again with `view=tablet` or `desktop` only when there are
  per-view pages and the device is one of those. iPadOS Safari gets Desktop.
- A page that depends on the device sends `Vary: Sec-CH-UA-Mobile, User-Agent`, and each view is cached separately.
- AMP does not vary.

On a designed web page, a lead image without `width` and `height` gets them from the page's JSON-LD `ImageObject` of the
same file, else a 16:9 box.

## Ads on post pages

With the [Ads Server](/ads-server/) installed for the tenant, Site adds its page config, ad slots and MudTail's ads
plugin to every post page (never to AMP pages), widens the Content-Security-Policy for Google's ad hosts, and serves
`/ads.txt`. Ads fail safe: without the Ads Server, or when it fails, the page is served unchanged. `Site:Ads:Enabled=false`
turns ads off for every tenant. The post's tags (the tag pages its keyword links point to; at most 10, each cut to 40
characters) go with the request. [Ad slot markers](/modules/content-designer/ad-slots/) in a designed page are replaced
by the accepted slots and removed otherwise. Details: [Site and MudTail](/ads-server/site-integration/).

## Widgets, templates and video

- With the [Widgets](/modules/widgets/) module, the home, section, tag and post pages show boxes (a sidebar and lists).
  Designed posts fill their `widget-area` blocks. `Site:Widgets:Enabled=false` turns them off.
- With the [Widgets](/modules/widgets/) module a **slider** widget also loads MudTail's page slider on the page.
- With the [SiteTemplates](/modules/site-templates/) module, the home, section, tag, author, post-kind and undesigned post pages are laid out as rows of regions.
  `Site:Templates:Enabled=false` turns that off.
- A post page whose display shows a video "as video-player" loads MudTail's [video player](/guides/mudtail-video/).

Without either module the pages are built in, as before. Details: [How it works](/site-module/how-it-works/).

## Tournaments

With the Tournament module and `Site:Tournaments:Enabled=true` (off by default), Site serves the published tournaments at
`/{language}/tournaments` (`Site:Tournaments:Prefix`): the list, a tournament with its tables, bracket, fixtures and teams, a
team's page, and **a page for each match** (`.../matches/{number}`) with its goals, cards and line-ups. The finished HTML
comes from the module; Site draws the frame, in Arabic right to left, without script, with `SportsEvent`, `SportsTeam` and
breadcrumb structured data. A post under `Site:Tournaments:ReportPrefix` (default `match-reports`) shows a card with the
match it reports. Social drafts for recorded results link these match pages (see
[Social](/modules/social/approval/#tournament-results-as-a-source)). Not tried against a running Tournament module. Details:
[How it works](/site-module/how-it-works/#tournaments).

## Module pages

Any module with an anonymous public API that answers Site's page format (`{ title, html, ... }`) can have pages at
`/{language}/{prefix}` by one entry in `Site:ModulePages:{key}`, with no change to Site. Real Estate's property pages and
enquiry form use it. A module's HTML is checked and drawn in Site's frame; forms that post are accepted only when the entry
sets `AcceptForms`, from the site's own pages, with no cookies or headers forwarded. Details and settings:
[How it works](/site-module/how-it-works/#module-pages) and [Using the module](/site-module/using/#module-pages).

## Newsletter sign-up

With the [Audience](/modules/audience/) module and `Site:Audience:Enabled=true` (off by default), Site serves four
server-rendered pages, in Arabic or English, never indexed or cached, with `Referrer-Policy: no-referrer` and their own
Content-Security-Policy (`default-src 'none'`, the page's one script by nonce, `connect-src 'self'`):

| Page | What it is |
| --- | --- |
| `/newsletter` | The sign-up form: **two separate boxes, neither ticked** (the newsletter, and, only after the first is ticked, the email as an anonymous ad ID). The texts come from Audience; the form sends back the wording version it showed, and an older one is refused (409). The answer is always "check your email" |
| `/newsletter/confirm?token=` | The confirmation mail's link. **A button, not the page load**, so a mail scanner confirms nobody |
| `/newsletter/unsubscribe?token=` | Every mail's footer link: unsubscribe, or only stop the ad ID |
| `/newsletter/ad-id?token=` | Stop the ad ID only |

Both opt-out pages link to the UID2 operator's opt-out page when `Site:Audience:Uid2OptOutUrl` is set.

The pages' script calls the site's own origin: `POST /_audience/subscribe`, `GET /_audience/confirm`,
`POST /_audience/unsubscribe` and `POST /_audience/withdraw-ad-id` (the last three with `?token=`). Site forwards only
these four to Audience, with `X-Tenant`. It sends no cookies or other headers of the reader, only the reader's address
in `Site:Audience:ClientIpHeader` (the last `X-Forwarded-For` entry, else the connection's) for Audience's per-client
limit. A sign-up is at most 2 KB (413). Nothing is cached or logged: no email, no token. Without Audience the pages and
calls answer 404; when Audience fails, 503.

When the ad-ID box was ticked, the page keeps a hash of the email in the browser (`mudtail.audience.v1`), which MudTail's
ads plugin may turn into a UID2 token; see [User IDs and reader sign-up](/ads-server/user-ids/#uid2-from-the-readers-newsletter-sign-up).
After a confirmation, an opt-out or a withdrawal the page fires the DOM events `audience:confirmed`,
`audience:unsubscribed` and `audience:ad-id-withdrawn`.

:::danger[Keep it off until the wording is approved]
The consent wording in Audience is a draft. Keep `Site:Audience:Enabled` off until a lawyer and the data controller
approve it.
:::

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
| `Site:DefaultCulture` | `en` | The default language without Module.Seo, and of error pages when the browser names none |
| `Site:Languages` | `en,ar` | The language folders without Module.Seo |
| `Site:ListDisplay`, `Site:ListPageSize` | `card`, `20` | The display of list items, and posts per list page |
| `Site:CacheSeconds` | `60` | How long an answer is kept at most (`0`: no cache) |
| `Site:StampCheckSeconds` | `2` | How often each replica looks for a publication change |
| `Site:BrowserCacheSeconds` | `0` | `0`: browsers and CDNs check every time (ETag, 304) |
| `Site:Ads:Enabled` | `true` | `false`: no ads on any tenant's pages (`/ads.txt` is still served). See [Site and MudTail](/ads-server/site-integration/#site-settings) |
| `Site:Widgets:Enabled`, `Site:Templates:Enabled` | `true` | `false`: no widgets, or no page templates, on any tenant's pages |
| `Site:Ads:PluginUrl`, `Site:Ads:ForwardHeaders` | see the Ads Server docs | The ads plugin's path, and the country headers forwarded with header-bidding calls |
| `Site:Audience:Enabled` | `false` | Serve the newsletter pages and calls |
| `Site:Audience:ClientIpHeader` | `X-Client-IP` | The header that carries the reader's address to Audience; the same name as `Audience:ClientIpHeader` |
| `Site:Audience:Uid2OptOutUrl` | empty | The UID2 operator's opt-out page, linked from the opt-out pages |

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
