---
title: Using the module
description: "How to install and configure Module.Site: every setting with its default, required services, the public URLs, admin steps and troubleshooting."
sidebar:
  order: 4
---

## What you need first

| Requirement | Why |
| --- | --- |
| The platform, `1.0.0-preview.20` or later | Site uses `IEnvironmentIndexing`. On a host without it, every site counts as **not indexable** |
| Content, active for the tenant | Posts, addresses and lists. Without it pages answer 503 |
| A gateway that can route host names to the module | Site serves everything under `/api/site/web/` |
| A tenant database (PostgreSQL, SQL Server, MySQL or Oracle) | For the module's three tables. The repository's notes say only PostgreSQL ran live |

Optional, each on its own: ContentDesigner (designed post pages), Module.Storage (public images of designs), Module.Seo,
the Ads Server, the [Widgets](/modules/widgets/) module, the [SiteTemplates](/modules/site-templates/) module, the Audience
service, Module.Readers and the Readers service, the Tournament module (tournament pages), and any module that serves
[public pages](#module-pages) (for example Real Estate). Author pages and post-kind pages need a Module.Content that serves author
lists and `/api/content/public/kinds`.

## Permissions

**None.** The manifest declares no permissions, and every route of the module is anonymous. Readers need no account and no
grant. Uploading a module and changing its settings are platform administrator actions on the platform's own pages.

One grant outside Site matters for designed pages: ContentDesigner's service client needs `dynamicfields.read` in each
tenant, or ContentDesigner cannot write the JSON-LD of its pages (from the module's README, not checked against ContentDesigner).

## Install and enable

1. Build the solution. Restoring the platform packages needs a token with `read:packages` in the environment variable
   `GITHUB_PACKAGES_TOKEN`.

   ```bash
   dotnet build ModularBlazor.Module.Site.slnx -c Release
   ```

2. Zip the build output of `WebApi.Modules.Site.Web` (`bin/Release/net10.0`).
3. Upload the zip on the **Host Modules** page and activate the module. The tenant migrations run per tenant and create schema `site`.
4. Set `Site:ApiBaseUrl` to the gateway's address. Until then every page answers 503.
5. On the **Tenants** page, add each site host name to its tenant's **Hosts**.
6. Add the gateway routes below.
7. Open `https://<site host>/`. It should answer 301 to `/<language>/`.

For local development the module's build folder can be loaded with `Modules:Local:site`.

### Gateway routes

| On the site host | Send to |
| --- | --- |
| `/_content/**` | The WebApi, unchanged (stylesheets of designed pages and the ads plugin) |
| `/api/storage/public/**`, `/api/storage/links/**` | The WebApi, unchanged (public images) |
| everything else, `/{path}` | The WebApi at `/api/site/web/{path}`, query kept |

The README's YARP example, in Aspire:

```csharp
yarp.AddRoute("/{**catch-all}", webApi).WithMatchHosts(siteHosts).WithOrder(-1)
    .WithTransformPathPrefix("/api/site/web")
    .WithTransformRequestHeaderRemove("X-Tenant");
yarp.AddRoute("/_content/{**catch-all}", webApi).WithMatchHosts(siteHosts).WithOrder(-2);
foreach (var path in new[] { "/api/storage/public/{**catch-all}", "/api/storage/links/{**catch-all}" })
    yarp.AddRoute(path, webApi).WithMatchHosts(siteHosts).WithOrder(-2)
        .WithTransformRequestHeaderRemove("X-Tenant");
```

:::caution
Remove the client's `X-Tenant` on site routes, so the host name alone chooses the tenant. Keep the route orders **below**
those of all other routes, or the platform's catch-all wins: pages answer 401 and the WebApi becomes reachable on the site's host name.
:::

## Configuration

All keys are in section `Site` of the module's settings, set on the Host Modules page. Keys marked "manifest" are also
declared as default settings in `SiteModule`; the others have their default in the options classes only.

### General

| Key | Default | Manifest | Meaning |
| --- | --- | --- | --- |
| `Site:ApiBaseUrl` | empty | yes | **Required.** Absolute `http(s)` address of the gateway, used to call Content, ContentDesigner, Seo, the Ads Server, Widgets, SiteTemplates, Audience, the Tournament module and any module with [pages](#module-pages). It is also the one origin a redirect from the Ads Server may be followed to (a house creative's picture). Must not be a site host name |
| `Site:PublicBaseUrl` | empty | yes | The site's absolute address for the plain sitemap and `robots.txt`, and for absolute links when Seo names no host. `{tenant}` is replaced by the tenant id. Empty: the request's host if it is one of the tenant's hosts, else the tenant's first host. **Its port is kept** in the links on Seo's primary host when that is the same host, so set it with the port on a site that runs on a non-standard one |
| `Site:DefaultCulture` | `en` | yes | Default language without Seo (moved to the front of `Site:Languages` when it is one of them), language of error pages when nothing else says, and a hint for the language of a post that names none |
| `Site:Languages` | `en,ar` | yes | Language folders, comma separated, for a tenant without Module.Seo or whose Seo profile names no language |
| `Site:ListDisplay` | `card` | yes | The display Content renders list items in, for example `card`, `teaser`, `list-item` |
| `Site:ListPageSize` | `20` | yes | Posts per home, section or tag page. Clamped to 1-100 |
| `Site:ReadersApiUrl` | empty | no | Address of the Readers service. When set, `/.well-known/assetlinks.json` and `/.well-known/apple-app-site-association` are answered from it. Empty: 404 |
| `Site:RequestTimeoutSeconds` | `10` | yes | Timeout of one upstream call. Clamped to 1-100. **Read when the module loads** |

### Caching

| Key | Default | Manifest | Meaning |
| --- | --- | --- | --- |
| `Site:CacheSeconds` | `60` | yes | Longest time an upstream answer is reused in memory. `0` turns the cache off |
| `Site:StampCheckSeconds` | `2` | yes | How often a replica re-reads the tenant's cache stamp. `0`: on every request |
| `Site:CacheSizeMegabytes` | `64` | yes | Memory limit of the cache on one replica, all tenants together. **Read when the module loads** |
| `Site:BrowserCacheSeconds` | `0` | yes | `max-age` of pages for browsers and CDNs. At `0` they revalidate every time. Above it, they may keep serving a taken-down post for that long |

### Reader formats

These apply to a tenant for which Module.Readers has sent no settings, except the beacon address, which always comes from here.

| Key | Default | Manifest | Meaning |
| --- | --- | --- | --- |
| `Site:Formats:Consent` | `contextual` | yes | `off`, `contextual`, `personalized` or `measure`. An unknown value counts as `contextual` |
| `Site:Formats:Exploration` | `10` | yes | Percent of views of a consenting reader that show another allowed format. Clamped to 0-50 |
| `Site:Formats:Allowed` | `full,full-visual,full-skim,full-long-read,full-listen` | yes | Allowed format keys, comma separated. Keys must look like `full` or `full-some-name`. At most 20 |
| `Site:Formats:BeaconUrl` | empty | yes | Absolute `http(s)` address the `measure` mode sends its anonymous counts to. Empty: nothing is ever sent |

The modes: `off` adds no script. `contextual` chooses from the screen width, language and the post, and stores and sends
nothing. `personalized` asks the reader first and keeps a profile in their browser after a "Yes". `measure` is the same plus
one anonymous beacon per view, only with consent.

### Widgets

| Key | Default | Manifest | Meaning |
| --- | --- | --- | --- |
| `Site:Widgets:Enabled` | `true` | yes | `false`: no tenant's pages show widgets |

### Page templates

| Key | Default | Manifest | Meaning |
| --- | --- | --- | --- |
| `Site:Templates:Enabled` | `true` | yes | `false`: every page keeps the built-in layout, whatever the SiteTemplates module says |

### Tournaments

| Key | Default | Manifest | Meaning |
| --- | --- | --- | --- |
| `Site:Tournaments:Enabled` | `false` | no | Serve the [tournament pages](/site-module/how-it-works/#tournaments). Needs the Tournament module |
| `Site:Tournaments:Prefix` | `tournaments` | no | The folder after the language |
| `Site:Tournaments:ReportPrefix` | `match-reports` | no | The URL prefix of the match-report post kind. A post under it shows a card with its match. Empty: no card |
| `Site:Tournaments:ArabicDigits` | `false` | no | Arabic-Indic digits on Arabic pages |

### Module pages

One entry per module under `Site:ModulePages:{key}`, empty by default:

```json
"Site": { "ModulePages": { "realestate": { "Enabled": true, "Prefix": "properties", "Api": "api/realestate/public/pages",
  "Titles": { "ar": "العقارات", "en": "Properties" } } } }
```

| Key | Default | Meaning |
| --- | --- | --- |
| `Enabled` | `false` | `false`: no pages, the addresses are ordinary ones |
| `Prefix` | empty | The folder after the language: one word, lower case. Required |
| `Api` | empty | The module's pages endpoint, relative to the gateway. Required |
| `AcceptForms` | `false` | Allow `<form method="post">` inside the module's own folder, and forward the posted fields |
| `Titles` | empty | The section's name in the navigation, by language, when the module sends none |

How a module answers, and what Site refuses, is in [How it works](/site-module/how-it-works/#module-pages). Real Estate's
enquiry form uses `AcceptForms`.

### Ads

| Key | Default | Manifest | Meaning |
| --- | --- | --- | --- |
| `Site:Ads:Enabled` | `true` | no | `false`: no ads on post pages and the `/_ads/` calls answer 404. `/ads.txt` and `/app-ads.txt` are still served |
| `Site:Ads:PluginUrl` | `/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.ads.site.js` | no | Path of MudTail's ads plugin on the site's own host. A value that is not a site path is ignored and the default is used |
| `Site:Ads:ForwardHeaders` | `CF-IPCountry`, `CloudFront-Viewer-Country`, `X-Vercel-IP-Country`, `X-Country-Code`, `X-Geo-Country` | no | Request headers passed on to the Ads Server with the header-bidding calls. An array (`Site:Ads:ForwardHeaders:0`, `:1`, ...). Whether values you set replace or extend the defaults is up to the .NET configuration binder and was not verified |

### Audience (newsletter)

| Key | Default | Manifest | Meaning |
| --- | --- | --- | --- |
| `Site:Audience:Enabled` | `false` | no | Turns on the newsletter pages and the four `/_audience/` calls. The README says to keep it off until the consent wording is approved |
| `Site:Audience:ClientIpHeader` | `X-Client-IP` | no | Header in which the reader's address is sent to the Audience service, for its per-client limit. Use the same name in the service's `Audience:ClientIpHeader` and strip it from outside requests. Empty: not sent |
| `Site:Audience:PrivacyUrl` | empty | no | Privacy policy link on the sign-up form: a site path such as `/privacy`, or an https address. Empty: no link |
| `Site:Audience:Uid2OptOutUrl` | empty | no | The UID2 operator's opt-out page, linked from the opt-out pages. An https address. Empty: no link |

## Public URLs

As a reader sees them on the site's host name. All are `GET` and `HEAD` unless said otherwise.

| URL | Answer |
| --- | --- |
| `/` | 301 to `/{language}/` |
| `/{language}/` | Home page. `?page=2` and on |
| `/{language}/{term-slug}` | Section page. `?page=2` and on |
| `/{language}/tags/{slug}` | Tag page. The `/tags` part is Seo's `tagPrefix` |
| `/{language}/authors/{address}` | [Author page](/site-module/how-it-works/#author-and-post-kind-pages). `?page=2` and on. 404 for an unknown or unpublished author |
| `/{language}/{urlPrefix}` | Post-kind page, for a content type with a list page. `?page=2` and on. 404 with no posts |
| `/{language}/{prefix}/{slug}` | A published post. 301 if moved, 410 if taken down |
| `/{language}/{prefix}/{slug}?format={key}` | The post in a reader format, `noindex`. 204 if the post has no such display, 404 if the key is not allowed |
| `/amp/{language}/{prefix}/{slug}` | AMP page while Seo's `amp` is on, else 301 to the post |
| `/amp/{publicId}/{slug}` | Old AMP form: 301 to the post or its AMP page |
| `/robots.txt`, `/sitemap.xml`, `/sitemap-{n}.xml` | Seo's files, or Site's plain ones without Seo |
| `/.well-known/tdmrep.json`, `/llms.txt` | Seo's files, 404 without Seo. `/llms.txt` also needs Seo's `llmsTxt` on |
| `/{language}/feed.xml`, `/{language}/atom.xml`, and the same under a section or tag page | Seo's feeds, 404 without Seo |
| `/.well-known/assetlinks.json`, `/.well-known/apple-app-site-association` | From `Site:ReadersApiUrl`, else 404 |
| `/ads.txt`, `/app-ads.txt` | From the Ads Server, else 404 |
| `/_ads/floors`, `/_ads/currency.json`, `/_ads/plan?section=&lang=&post=&duration=&device=&page=` | Forwarded to the Ads Server (the plan's answer is `private, no-store`) |
| `POST /_ads/analytics`, `POST /_ads/house`, `POST /_ads/house-events` | Forwarded to the Ads Server, body at most 8 KB |
| `POST /_ads/video-events` | Forwarded to the Ads Server, body at most 32 KB |
| `/_ads/media/{id}` | A house creative's picture from the Ads Server. `id` is a whole number from 1 up; the Ads Server's redirect to the gateway is followed on the server |
| `/{language}/tournaments`, `/{language}/tournaments/{id}`, `.../teams/{teamId}`, `.../matches/{number}` | [Tournament pages](/site-module/how-it-works/#tournaments), with `Site:Tournaments:Enabled` |
| `/{language}/{prefix}[/...]`, and `POST` of a form to it | [A module's pages](/site-module/how-it-works/#module-pages), per `Site:ModulePages` entry |
| `/newsletter`, `/newsletter/confirm?token=`, `/newsletter/unsubscribe?token=`, `/newsletter/ad-id?token=` | Newsletter pages, also under a language folder. 404 while Audience is off |
| `POST /_audience/subscribe` | Forwarded to the Audience service, body at most 2 KB |
| `GET /_audience/confirm?token=`, `POST /_audience/unsubscribe?token=`, `POST /_audience/withdraw-ad-id?token=` | Forwarded to the Audience service |
| `/site-formats.js` | The reader-formats script |

## Admin steps

Site has no admin pages of its own. Day-to-day changes are made elsewhere:

| You want to | Do it in |
| --- | --- |
| Publish, move or take down a post | Content. Site follows through events, within seconds |
| Change how a post looks | ContentDesigner: publish a design. See the [design guide](/site-module/design-guide/) |
| Change languages, hosts, AMP, indexing, redirects, feeds, `llms.txt` | Module.Seo |
| Give a tenant a domain | Tenants page, **Hosts** |
| Turn ads on, edit `ads.txt` | The [Ads Server](/ads-server/) |
| Add sidebar or after-post boxes | The [Widgets](/modules/widgets/) module |
| Lay out the home, section and tag pages | [SiteTemplates](/modules/site-templates/) |
| Give a post kind its own page | Module.Content, content types: turn on the kind's list page |
| Show author pages | Module.Content, Authors: publish the author. Set `Content:Render:AuthorUrlTemplate` so bylines link here |
| Choose the reader-format mode of a tenant | Module.Readers (Site settings, "Reader formats", per the README) |
| Tune caching, list size, timeouts | Host Modules page, the settings above |

## Troubleshooting

**Every page is a 503.** Site could not get an answer from a required source. The log line is
`The site could not answer /{Path}` with the cause. Check, in order: `Site:ApiBaseUrl` is set to an absolute `http(s)` URL
(the message says so if not), the gateway is reachable from the WebApi, Content is active for the tenant (a plain 404 from
Content's route is a failure, not "no posts"), and `Site:RequestTimeoutSeconds` is long enough.

**Only designed posts are 503.** ContentDesigner answered something other than 200, 404 or 401, returned a non-HTML or empty
page, or could not be reached. Site deliberately does not fall back to the default template here.

**A post shows without its design.** ContentDesigner answered 404 or 401: there is no published design for the post in that
language, or ContentDesigner is not active for the tenant.

**Pages answer 401.** The request did not reach the module's routes. Check the gateway's route orders (see the caution above).

**The sitemap is a 404.** Without Seo, the plain sitemap needs a base URL (set `Site:PublicBaseUrl` or add a host to the
tenant) and an indexable site.

**Every page says "staging" or has `noindex`.** The host's `IEnvironmentIndexing` says the environment is not indexable (or
the platform is too old to say), or Seo's `indexable` is off.

**A change does not appear.** A publication event renews the stamp, and replicas notice within `Site:StampCheckSeconds`.
Changes with no event (Seo settings, ads settings, a lost event) wait up to `Site:CacheSeconds`. ContentDesigner has its own
render cache as well. If `Site:BrowserCacheSeconds` is above 0, browsers and CDNs add that time.

**A section or tag is a 404.** It has no published posts in that language, or its slug is `newsletter`: the newsletter
paths are matched before list pages even while Audience is off.

**An author or post-kind page is a 404.** The author is not published under Content's Authors, or the kind has no list page
or no posts in that language, or Content has no `kinds` endpoint yet. A section or tag page with posts at the same address
wins over a kind's page.

**A template does not show.** Check `Site:Templates:Enabled`, that SiteTemplates is active for the tenant and has a template
for that kind of page (`home`, `section`, `tag`). A warning `SiteTemplates could not answer for a ... page` means the call
failed. A template without exactly one main region counts as no template.

**A language folder is a 404.** The language is not one of the site's languages: Seo's profile languages, or `Site:Languages` without Seo.

**AMP addresses redirect to the normal page.** Seo's `amp` is off, or Seo is not active for the tenant.

**A redirect from Seo is ignored.** Site applies only rules with status 301, 302 or 410, whose `from` starts with `/` and
whose target is a site path or an `http(s)` address. A 308 rule is dropped.

**No ads.** Check `Site:Ads:Enabled`, that the Ads Server is active for the tenant and returns slots for the page, and that the
page is not AMP. A warning `The Ads Server could not answer for post ...` means the call failed. An information line
`The Ads Server did not accept the ad slot ...` names a slot from the design that was refused.

**No widgets.** Check `Site:Widgets:Enabled` and that the Widgets module is active. A fragment containing a script, style, frame,
form, comment or event handler, or over 20,000 characters, is dropped. A designed post shows a sidebar only where the design has a `mud-widget-area` block.

**No reader formats.** The tenant's mode is `off`, the settings could not be read (Site then uses `off`), the page is AMP, or the
post's kind has no such display (the variant answers 204).

**The newsletter page is a 404 or 503.** 404: `Site:Audience:Enabled` is false or the Audience service is not active. 503: the service failed.

See also [How it works](/site-module/how-it-works/) for the order in which requests are decided.
