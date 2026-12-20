---
title: How it works
description: "The life of a request in Module.Site, from URL to HTML: routing, sources, caching, SEO, formats, device views, AMP, ads, widgets, page templates, author and post-kind pages, video and newsletter pages."
sidebar:
  order: 2
---

## The entry point

A reader asks `https://news.example/en/politics/some-story`. The gateway knows that host name as a site host, removes
any `X-Tenant` header the client sent, and forwards the request to `/api/site/web/en/politics/some-story`. The platform
resolves the tenant from the host name.

In the module, `SiteRoutes` maps three groups of anonymous routes:

- `GET` and `HEAD /api/site/web/{**path}` (`PublicPage`): every page and file of the site.
- `/api/site/web/_ads/...` (`AdsProxy`): three header-bidding calls, forwarded to the Ads Server.
- `/api/site/web/_audience/...` (`AudienceProxy`): four newsletter calls, forwarded to the Audience service.

`PublicPage` turns the HTTP request into a `SiteRequest` (path, `?lang=`, `?format=`, `?page=`, host, scheme, device),
calls `SitePages.GetAsync`, and writes the resulting `SiteResponse` back with its headers and ETag.

## Routing

`SitePages` tries the rules in a fixed order. The first one that matches answers.

```mermaid
flowchart TD
  A["GET /{path}"] --> B{"/site-formats.js?"}
  B -->|yes| B1["200 the script<br/>immutable"]
  B -->|no| C{"app-link file<br/>or ads.txt?"}
  C -->|yes| C1["ask Readers or the Ads Server<br/>no host redirect"]
  C -->|no| D["read Module.Seo settings<br/>(cached)"]
  D --> E{"wrong host?"}
  E -->|yes| E1["301 to the language host<br/>or the primary host"]
  E -->|no| F{"manual redirect?"}
  F -->|yes| F1["301, 302 or 410"]
  F -->|no| G{"newsletter page?"}
  G -->|yes| G1["sign-up, confirm, unsubscribe, ad-id<br/>or 404 while it is off"]
  G -->|no| H{"path is /?"}
  H -->|yes| H1["301 to /{language}/"]
  H -->|no| I{"crawl file or feed?"}
  I -->|yes| I1["Module.Seo's file<br/>or Site's plain sitemap, robots.txt"]
  I -->|no| J{"starts with /amp/?"}
  J -->|yes| J1["AMP page<br/>or 301 while AMP is off"]
  J -->|no| K{"home, section, tag<br/>or author path?"}
  K -->|yes| K1["list page<br/>with ?page="]
  K -->|no| L{"?format= present?"}
  L -->|yes| L1["format variant, noindex"]
  L -->|no| M["ask Content to resolve the address<br/>(a post-kind prefix with a slash<br/>is tried when no post is there)"]
  M -->|found| N["render the post page"]
  M -->|moved| O["301"]
  M -->|gone| P["410"]
  M -->|not found| Q["404"]
```

Details that matter:

- **One spelling per page.** The language folder is lower case, the home page is `/{language}/` with its slash, every
  other page has no trailing slash. Other spellings get a 301. `?page=1` gets a 301 to the page without it.
- **What counts as a list page.** After a known language: one segment is the home page, two segments are a section
  (`/{language}/{term-slug}`), `/{language}{tagPrefix}/{slug}` is a tag page and `/{language}/authors/{address}` is an
  [author's page](#author-and-post-kind-pages). Anything longer is a post address. Because the author rule comes first, a
  post address prefix named `authors` would be shadowed by it.
  (`/{language}/{term-slug}`), and `/{language}{tagPrefix}/{slug}` is a tag page. Anything longer is a post address.
- **A section or tag with no posts is a 404**, and so is a `?page=` past the last page. A term asked by its id is a 301 to its slug.
- **A [post kind's page](#author-and-post-kind-pages)** (`/{language}/{urlPrefix}`) is only looked for when no section, tag or
  author page with posts answers at that address.
- **`/` never depends on the reader's IP or browser.** It goes to `?lang=` if that is a site language, else the language
  whose own host the request came on, else the first language of the site.
- **A source that cannot answer makes a 503** with `Retry-After: 30` and `Cache-Control: no-store`. It is never turned into a 404 or into the default template.

## Sources

All posts and lists are read through one interface, `ISiteSource`. Its implementation, `ContentSiteSource`, calls Content
and ContentDesigner through the gateway at `Site:ApiBaseUrl`. `CachingSiteSource` wraps it. The shared HTTP client sends
no token and no cookie, follows no redirect and refuses answers over 8 MB.

How the answers of an upstream are read:

| Upstream | "There is nothing" | "The module is not there" | Failure |
| --- | --- | --- | --- |
| Content | 404 with `application/problem+json` | (a plain 404 is a failure: Content is required) | 503 to the reader |
| ContentDesigner render | 404 or 401: no design, use the default template | same | 503 to the reader |
| Module.Seo | problem 404 | plain 404 or 401: Site's own settings and files | last known settings, asked again after 10 seconds |
| SiteTemplates module | problem 404: no template for this kind of page | plain 404 or 401 | built-in layout (fails open), the last answer is used, asked again after 10 seconds |
| Ads Server | problem 404: no ads on this page | plain 404 or 401 | page without ads (fails open), asked again after 10 seconds |
| Widgets module | problem 404: no widgets | plain 404 or 401 | page without widgets (fails open), asked again after 10 seconds |
| Audience service | (its own answers are passed on) | plain 404 or 401: 404 | 503 |

A 401 means "not installed" because the platform answers an unmapped `/api` route with its authentication challenge,
and all of these public routes are anonymous.

## Rendering a post page

```mermaid
flowchart TD
  A["Content: found,<br/>post in its language"] --> B["read the format settings<br/>(web page only)"]
  B --> C["ask Widgets for the page's boxes<br/>(fails open)"]
  C --> D{"ContentDesigner has<br/>a published design?"}
  D -->|yes| E{"design has a page<br/>per view?"}
  E -->|"yes, tablet or desktop"| F["ask again with view="]
  E -->|no| G["use the designed HTML"]
  F --> G
  D -->|"no (404 or 401)"| H["DefaultTemplate + CSP"]
  G --> I["language folder in tag links"]
  H --> I
  I --> J["one JSON-LD graph:<br/>article, breadcrumbs, publisher"]
  J --> K["visible breadcrumbs<br/>(not on AMP)"]
  K --> L["noindex + staging ribbon<br/>if the site is not indexable"]
  L --> M["reader-formats script<br/>(if on, not on AMP)"]
  M --> V["video player script<br/>(if a video asks, not on AMP)"]
  V --> N["widget markers and after-body list<br/>(designed pages)"]
  N --> O["display ads last<br/>(not on AMP)"]
  O --> P["SiteResponse 200<br/>then ETag or 304"]
```

## Caching and invalidation

There are two caches, and they are different things.

**Inside the module**, `SiteCache` keeps upstream answers in memory, per replica, for at most `Site:CacheSeconds`.
Most keys contain the tenant and the tenant's **stamp**, a random GUID stored in the `cache_stamps` table. Replacing the
stamp retires every answer filed under the old one at once.

```mermaid
sequenceDiagram
  participant C as Content, ContentDesigner,<br/>Widgets, SiteTemplates or Readers
  participant B as Event bus
  participant R1 as Site replica 1
  participant DB as Tenant database
  participant R2 as Site replica 2
  C->>B: content.post-published.v1 (or another subscribed event)
  B->>R1: deliver to one replica
  R1->>DB: new stamp, and whether the post is gone
  R2->>DB: read the stamp, at most every StampCheckSeconds
  DB-->>R2: the new stamp
  Note over R2: keys with the old stamp are no longer used
  R2->>C: read the page again
```

The subscribed events are:

| Event | Effect |
| --- | --- |
| `content.post-published.v1`, `content.post-updated.v1` | New stamp. The post is recorded as published |
| `content.post-unpublished.v1` | New stamp. The post is recorded as gone (used for the old AMP addresses `/amp/{publicId}/{slug}`) |
| `contentdesigner.design-*.v1` | New stamp |
| `widgets.changed.v1` | New stamp |
| `sitetemplates.changed.v1` | New stamp, so a saved template shows at once |
| `readers.site-settings-changed.v1` | If it carries newer `formats`: they are stored and the stamp is renewed |

What is cached under what:

- **Under the stamp:** address resolutions (including "not found"), posts, designed views (each device view is its own
  entry), format variants, lists, the plain sitemap's pages, widgets, page templates, post kinds, format settings, Seo head values and Seo crawl files.
- **Under Seo's settings `version` only:** manual redirects and the publication profile.
- **Under neither:** Seo's settings themselves and the Ads Server's answers. They refresh when `Site:CacheSeconds` passes,
  so switching ads off for a post can take that long to show.
- **Not cached:** failures and everything from the Audience service.
- **If the stamp cannot be read**, the stamped cache is bypassed.
- **Post kinds raise no event.** A change of a kind's list page, name or prefix shows after `Site:CacheSeconds`.
- Requests that find the stamp due for a re-read share one database read per tenant.

**Toward browsers and CDNs**, `PublicResult` sets `Cache-Control`:

| Answer | `Cache-Control` |
| --- | --- |
| A page | `public, max-age=0, must-revalidate`, or `public, max-age=N` when `Site:BrowserCacheSeconds` is above 0 |
| A file forwarded from Seo, the Ads Server or Readers | Its own `Cache-Control`, when it sent one |
| A redirect, 404, 410 | `no-cache` |
| A 503, a newsletter page | `no-store` |
| `/site-formats.js` | `public, max-age=31536000, immutable` |

Every 200 body gets an `ETag`, and a matching `If-None-Match` gets a 304. A post page with ads and a CSP nonce has a new
body each time, so it gets no 304.

## SEO

With Module.Seo active for the tenant, its `settings.json` decides the site's languages and their order, the primary host
and per-language hosts, whether AMP is on, the tag prefix, whether `llms.txt` is served and whether the site may be indexed.
Without it, `Site:Languages` and `Site:DefaultCulture` decide the languages, AMP is off, the tag prefix is `/tags` and no host redirects happen.

- A site is **indexable only if the host allows it** (the platform's `IEnvironmentIndexing`) **and Seo does**. Otherwise every
  answer has `X-Robots-Tag: noindex`, web pages show a "staging" ribbon and the plain `robots.txt` is `Disallow: /`.
- List pages get title and description from Seo's `head.json`, or Site writes its own. Each page of a list is its own canonical.
  Author pages are the exception: Module.Seo has no head values for authors, so Site writes `{name} – {site name}`
  and uses the biography as the description.
- Post pages get one JSON-LD script in the head, with the article, the breadcrumb trail (Home, section, post) and the
  publisher. Values a design already has are not replaced.
- The plain sitemap holds 500 posts per file. With more, `/sitemap.xml` is an index of `/sitemap-{n}.xml`.

## Reader formats

A format is another page display of the same post (`full-visual`, `full-skim`, `full-long-read`, `full-listen` by default).
The server always sends the post's own page. When the tenant's mode is not `off`, the page also carries an inert JSON
block and `/site-formats.js`. The script scores the allowed formats in the browser and may fetch
`{post path}?format={key}` and swap it in.

A variant is Content's render in that display, with `noindex` and the post's own address as canonical. `?format=full` is
a 301 to the post. A key that is not allowed is a 404. An allowed key the post's kind has no display for is a **204**, so
the script keeps the page it has. Consent modes are described in [Using the module](/site-module/using/#reader-formats).

## Device views

The URL is the same for every device. `DeviceViews` reads `Sec-CH-UA-Mobile` and the user agent and picks Mobile, Tablet or
Desktop. Site first asks ContentDesigner for the page without `view`. Only if the answer says the design has per-view outputs
(header `X-Design-Outputs` other than `responsive`) and the device is Tablet or Desktop does it ask again with
`view=tablet` or `view=desktop`. Such a page is sent with `Vary: Sec-CH-UA-Mobile, User-Agent`. Every HTML page sends
`Accept-CH: Sec-CH-UA-Mobile`.

## AMP

`/amp/{language}/...` is the AMP page of the post at `/{language}/...`, only while Seo's `amp` is on. While it is off the
address is a 301 to the post. The old form `/amp/{publicId}/{slug}` is a 301 to the post (or to its AMP page), and a 410 when
Content no longer has the post and Site recorded its takedown.

An AMP page gets no ads, no format script, no visible breadcrumbs, no ribbon and no widget sidebar. The AMP form of the
default template has not been checked with the AMP validator.

## Ads

For a post's web page, `SiteAds` asks the Ads Server `GET /api/ads/public/page` with the post's id, section term,
language, up to 10 tags taken from the page's keyword links, and the slots the design placed with Ad slot blocks. If the
answer has ads, `AdsInjection` adds the config, MudTail's ads plugin and empty slot elements. On the default template the
Content-Security-Policy is replaced by a nonce-based one with `'strict-dynamic'`. Designed pages carry no policy from Site.
If there is no answer, ad markers in the design are removed and the page is otherwise unchanged.

## Widgets

For home, section, tag and post pages (not author or post-kind pages), `SiteWidgets` asks the
[Widgets module](/modules/widgets/) for finished HTML fragments per area.
Unsafe fragments (scripts, frames, forms, event handlers and similar, or over 20,000 characters) are dropped by Site.
Site's own pages show a sidebar column. A designed post keeps its layout: empty `mud-widget-area` blocks in the design are
filled, and without an after-body marker the `post.after-body` list is added before `</body>`, unless the page already
lists related posts.

## Author and post-kind pages

| | Author page | Post-kind page |
| --- | --- | --- |
| Address | `/{language}/authors/{address}` | `/{language}/{urlPrefix}` (the prefix may hold a slash) |
| Comes from | Content, `/api/content/public/lists/{language}/authors/{slug}` | Content, `/api/content/public/kinds` and `/api/content/public/lists/{language}?kind={key}` |
| Shows | Photo, name, biography and links of a published author, then their posts | The kind's name in the language, else English, else its key, then its posts |
| With no posts | The page stands | 404 |
| Widgets, feeds, template | None | None |

An author found by another of their names answers 301 to the record's own address. With a Content that has no `kinds`
endpoint, there are no post-kind pages and the site is as before. To make bylines link to author pages, set
`Content:Render:AuthorUrlTemplate` in Module.Content to `https://{your-site}/{language}/authors/{slug}`.

## Page templates

With the [SiteTemplates module](/modules/site-templates/) active for the tenant, the home, section and tag pages are laid out
as rows of regions. Site asks `GET /api/sitetemplates/public/page?kind={home|section|tag}&lang=` once per page, then asks
Content for each fixed list (together, not one after another).

- A template needs exactly one `main` region. Its `limit` and `display` override `Site:ListPageSize` and `Site:ListDisplay`.
- A post shows once: a fixed list skips what an earlier region showed, and on page 1 the main list drops what was shown above it.
- Page 2 and later keep only the main list and the sidebar areas.
- A region with nothing to show (a list that fails or is empty, a section or concept that is gone) is left out, and the rest
  of its row takes the space.
- A Widgets area shows only where the template places it.
- Without the module or without a template for the page, the built-in layout is used. Regions are rows of 12 columns from
  48rem up and stack below that.

## Video player

A post's web page (not AMP) whose HTML holds `data-mud="video"` (a video shown "as video-player" by DynamicFields) gets
MudTail's player script, `/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.video.site.js`, in its head. The default
template's policy is then the one that allows `'self'` scripts and `https:` media. Without the script (an older host) the
browser's own player stays.

## Audience (newsletter pages)

With `Site:Audience:Enabled`, `/newsletter`, `/newsletter/confirm`, `/newsletter/unsubscribe` and `/newsletter/ad-id` (with
or without a language folder) are rendered by `AudiencePages`, in Arabic or English. They are never indexed or cached and
have their own nonce-based policy. The consent texts are read from the Audience service for the sign-up form. The page's
script then calls `/_audience/...` on the same origin, and `AudienceProxy` forwards only the four known calls, with the
reader's address in one configurable header and nothing else of the request.
