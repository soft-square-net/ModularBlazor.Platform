---
title: Classes
description: Every class, record, interface and enum in the source of Module.Site, by project and folder, with its responsibility, main members, callers and source path.
sidebar:
  order: 3
---

This page lists every type declared under `src/` at commit `29f3b4f`, except EF Core migrations, model snapshots and
source-generated code (the other halves of `partial` regex classes). Paths are relative to the repository root. All
namespaces start with `soft.square.net.WebApi.Modules.Site`.

## Core

Project `src/WebApi.Modules.Site.Core`. No references to the other layers.

### CacheAggregate

#### `CacheStamp`
`src/WebApi.Modules.Site.Core/CacheAggregate/CacheStamp.cs` · sealed class, aggregate root, tenant owned

One row per tenant holding a random value that is part of most cache keys. Members: `TenantId`, `Value` (`Guid`),
`ChangedAt`, `Create(now)`, `Renew(now)`. Created and renewed by `SiteState.RenewStampAsync`.

### FormatAggregate

#### `FormatPolicy`
`src/WebApi.Modules.Site.Core/FormatAggregate/FormatPolicy.cs` · sealed class, aggregate root, tenant owned

The tenant's reader-format settings as Module.Readers last sent them. Members: `Consent`, `Exploration`, `Allowed`
(comma-joined), `OccurredAt`, `Create(...)`, `Apply(...)` (returns `false` for an event that is not newer, throws
`DomainException` for values that are too long), constants `ConsentMaxLength` 20 and `AllowedMaxLength` 1400.
Used by `SiteState`.

### PublicationAggregate

#### `PublicationState`
`src/WebApi.Modules.Site.Core/PublicationAggregate/PublicationState.cs` · sealed class, aggregate root, tenant owned

Whether the last event about a post said it is published or gone. Members: `PublicId`, `Version`, `Gone`, `At`,
`Create(...)`, `Apply(version, gone, at)` (ignores a version that is not higher), `PublicIdMaxLength` 64. Written by
`PublicationChangedHandler` through `SiteState`; read only for the old AMP address form `/amp/{publicId}/{slug}`.

## UseCases

Project `src/WebApi.Modules.Site.UseCases`.

### Root

#### `SiteOptions`
`src/WebApi.Modules.Site.UseCases/SiteOptions.cs` · sealed class

The module's settings, bound from section `Site`. Holds the top-level keys and the nested `Formats`, `Ads`, `Widgets`,
`Templates` and `Audience` option objects. Read through `IOptionsMonitor<SiteOptions>` almost everywhere. See
[Using the module](/site-module/using/#configuration) for every key.

### Ads

#### `IAdsSource`
`src/WebApi.Modules.Site.UseCases/Ads/IAdsSource.cs` · interface

The Ads Server as the site sees it: `GetPageAsync`, `GetAdsTxtAsync`, `ForwardAsync`. A null answer means the Ads Server
is not active for the tenant. Implemented by `AdsSiteSource`; called by `SiteAds` and `AdsProxy`.

#### `AdsForward`
Same file · sealed record

One header-bidding call to forward: `Method`, `Path`, `Headers`, `Body`. Constants `Floors`, `Currency`, `Analytics`, the
closed set `Paths`, and `MaxBodyBytes` (8 KB). Built by `AdsProxy`.

#### `AdsReply`
Same file · sealed record

The Ads Server's answer to a forwarded call: status, content type, body, `CacheControl`, `Vary`. Written back by `AdsProxy.ForwardedResult`.

#### `AdsPageQuery`
Same file · sealed record

What is asked for one post page: `PublicId`, `Section`, `Language`, `Placed` (slots the design placed) and `Tags`.
`Clean(tags)` trims, deduplicates, cuts tags to 40 characters and keeps at most 10. Built by `SitePages`.

#### `AdsFile`
Same file · sealed record

An `ads.txt` answer: status, content type, body, `CacheControl`.

#### `AdsState`
Same file · enum

`Absent` (not installed or not active), `Active` (it answered, or its last answer is used), `Unavailable` (it failed and nothing is known).

#### `AdsSlot`
Same file · sealed record

One slot of a page config: `Id`, `Type`, `After`, `Placed`, `Reserve`. Constants `TopBanner`, `InArticle`, `MobileAnchor`. Used by `AdsInjection` and `AdsMarkers`.

#### `AdsReserve`
Same file · sealed record

Height in pixels to keep free for a slot: `Mobile`, `Desktop`.

#### `AdsRejection`
Same file · sealed record

A placed slot the Ads Server refused: `Place`, `Reason`. `SitePages` logs these.

#### `AdsPage`
Same file · sealed partial record

The parsed page config: `Enabled`, `Config` (HTML-safe JSON for the page), `Slots`, `CmpPublisherId`, `PbsOrigin`,
`Rejected`, `None`, and `Parse(json)`, which drops slots with an unsafe id. Created by `AdsSiteSource`.

#### `AdsOptions`
Same file · sealed class

`Site:Ads:*`: `Enabled`, `PluginUrl`, `ForwardHeaders`, and `DefaultPluginUrl`.

#### `AdsMemory`
`src/WebApi.Modules.Site.UseCases/Ads/SiteAds.cs` · sealed class, singleton

Per replica: the last answer for each page (up to `MaxPages` = 10,000, then cleared), the last `ads.txt` per tenant, and
until when a failing Ads Server is not asked (`RetryAfter` = 10 seconds). Used by `SiteAds`.

#### `AdsAnswer`
Same file · sealed record

`State` plus `Page`, where `Page` is set only when the page has ads. Statics `Absent` and `Unavailable`. Returned by `SiteAds.PageAsync`.

#### `SiteAds`
Same file · sealed class, scoped

The Ads Server behind the cache, failing open. `PageAsync(query)` never fails a page. `AdsTxtAsync()` returns the last
answer on failure and throws `SiteSourceException` when there is none. Called by `SitePages`.

### Audience

#### `IAudienceSource`
`src/WebApi.Modules.Site.UseCases/Audience/IAudienceSource.cs` · interface

`GetWordingAsync(language)` for the consent texts and `ForwardAsync(request)` for the four public calls. Implemented by
`AudienceSiteSource`; called by `SitePages` and `AudienceProxy`.

#### `AudienceWording`
Same file · sealed record

The consent texts in force: `Version`, `Language`, `Newsletter`, `AdId`.

#### `AudienceForward`
Same file · sealed record

One call to forward: `Method`, `Path`, `Token`, `Headers`, `Body`. Constants `Subscribe`, `Confirm`, `Unsubscribe`,
`WithdrawAdId`, the closed set `Paths`, and `MaxBodyBytes` (2 KB).

#### `AudienceReply`
Same file · sealed record

The service's answer: status, content type, body.

#### `AudienceOptions`
Same file · sealed class

`Site:Audience:*`: `Enabled`, `ClientIpHeader`, `PrivacyUrl`, `Uid2OptOutUrl`.

### Caching

#### `ICacheStamps`
`src/WebApi.Modules.Site.UseCases/Caching/SiteCache.cs` · interface

`ReadAsync()` returns the current tenant's stamp, or `Guid.Empty` before the first event. Implemented by `SiteState`.

#### `SiteCache`
Same file · sealed class, singleton

One replica's memory cache of upstream answers. `StampAsync(tenant, stamps)` reads the stamp at most every
`StampCheckSeconds` and returns null if it cannot. `GetAsync(key, size, read, ct, keep)` returns a live entry or makes
one shared call for concurrent requests of the same key. Requests that find a tenant's stamp due for a re-read share one
read. Failures are not kept. Used by `CachingSiteSource`,
`SiteSeoReader`, `SiteAds`, `SiteWidgets`, `SiteTemplates` and `SiteFormatsReader`.

It contains the private record `Entry` (cached value and its expiry time).

#### `CachingSiteSource`
`src/WebApi.Modules.Site.UseCases/Caching/CachingSiteSource.cs` · sealed class, scoped

Decorator of `ISiteSource`. Builds keys from tenant, stamp, kind of read, language and address, and serves through
`SiteCache`. This is what `ISiteSource` resolves to in the container. The post kinds (`ListKindsAsync`) are cached too;
no event drops them.

### Events

#### `SiteSubscriptions`
`src/WebApi.Modules.Site.UseCases/Events/PublicationEvents.cs` · static class

The integration event patterns. `All` goes into the module manifest, `Publication` is what `PublicationChangedHandler`
handles, plus the constants `Designs`, `ReadersSite`, `WidgetsChanged`, `TemplatesChanged`. Used by `SiteModule` and `ServiceConfigs`.

#### `ISiteState`
Same file · interface, extends `ICacheStamps`

The module's stored state: `RenewStampAsync`, `RecordAsync`, `IsGoneAsync`, `FormatsAsync`, `SetFormatsAsync`. Implemented by `SiteState`.

#### `PublicationChangedHandler`
Same file · sealed class, integration event handler

Renews the tenant's stamp for every event it receives. For Content's three post events it also records whether the post
is gone. It does not call `SaveChanges`: the platform's inbox saves with the event. Contains the private record
`PostRef` (`PublicId`, `Version` from the event data).

### Formats

#### `FormatScript`
`src/WebApi.Modules.Site.UseCases/Formats/FormatScript.cs` · static partial class

Serves and injects the reader-side chooser. `Text` (the embedded script, minified), `Url` (with a content hash as `?v=`),
`Inject(html, config)`, `PageCsp(beacon)`, `Variant(html, canonical)` (adds `noindex` and the canonical link to a variant)
and `DisplayOf(html)` (reads `data-df-display`). Called by `SitePages` and `ContentSiteSource`.

#### `FormatScript.Config`
Same file · sealed nested record

What the page's script is told: `Mode`, `Exploration`, `Allowed`, `Beacon`, `PublicId`, `Culture`, `Features`.

#### `PostFeatures`
`src/WebApi.Modules.Site.UseCases/Formats/PostFeatures.cs` · sealed partial record

What formats are scored by: `Kind`, `Words`, `Images`, `Galleries`, `Videos`, `Audios`. `Of(post)` counts them from the
published document, recognizing media by the names of blocks and values. `WordsOf(text)` counts words. Called by `SitePages`.

#### `SiteFormats`
`src/WebApi.Modules.Site.UseCases/Formats/SiteFormats.cs` · sealed partial record

One tenant's format settings: `Consent`, `Exploration`, `Allowed`. Constants for the modes `Off`, `Contextual`,
`Personalized`, `Measure` and the `Standard` key `full`. `Of(...)` normalizes input (unknown mode becomes `contextual`,
exploration clamped to 0-50, at most 20 valid keys), `IsKey`, `IsOn`, `Allows`.

#### `FormatOptions`
Same file · sealed class

`Site:Formats:*`: `Consent`, `Exploration`, `Allowed`, `BeaconUrl`. `Defaults()` and `Beacon()` (null unless an absolute http(s) URL).

#### `ISiteFormats`
Same file · interface

`GetAsync()` returns the current tenant's format settings. Called by `SitePages`.

#### `SiteFormatsReader`
Same file · sealed class, scoped

Implements `ISiteFormats`: stored settings if any, else `FormatOptions.Defaults()`, cached under the stamp. If the
settings cannot be read it answers with mode `off`.

#### `FormatSettingsHandler`
Same file · sealed class, integration event handler

Handles `readers.site-settings-changed.v1`: stores newer `formats` and renews the stamp. An event without `formats`
changes nothing. Contains the private records `Settings` and `Formats` (the shape of the event data).

#### `site-formats.js`
`src/WebApi.Modules.Site.UseCases/Formats/site-formats.js` · browser script, embedded resource, served at `/site-formats.js`

Not a .NET type. It reads the JSON block `#site-formats` and:

- **classifies the device** by viewport width: under 768 px mobile, under 1024 px tablet, otherwise desktop.
- **scores each allowed format** (`score`, `choose`): `full` starts at 0.5 and the others at 0.2, with bonuses for many
  images or galleries (`full-visual`), long posts on mobile (`full-skim`), very long posts off mobile (`full-long-read`)
  and audio (`full-listen`). Word counts of Arabic posts are multiplied by 1.2.
- **asks for consent** in the modes `personalized` and `measure` (`banner`), in Arabic or English, and adds a "Reading
  preferences" button (`footer`). Until the reader answers, nothing is swapped.
- **keeps a profile** in `localStorage` under the key `site-formats`, only after a "Yes": views and completions per
  format and average scroll depth. With consent it also shows another allowed format for `exploration` percent of views.
- **swaps the page** (`swap`): fetches `?format={key}` without credentials, replaces the stylesheets and the body. If the
  fetch fails or is not OK, the post's own page stays.
- **sends a beacon** on `pagehide` (`leave`) only in mode `measure`, with a beacon URL and with consent to the counts:
  `publicId`, `format`, `device`, `depthBucket`, `completed`.

In mode `contextual` it reads and writes nothing in the browser and sends nothing.

### Pages

#### `SiteRequest`
`src/WebApi.Modules.Site.UseCases/Pages/SitePages.cs` · sealed record

One request as the use case sees it, free of ASP.NET types: `Path`, `Lang`, `AcceptLanguage`, `BaseUrl`, `Format`, `Host`,
`Scheme`, `Query`, `Page`, `SiteName`, `Device`, `Token`. Built by `PublicPage`.

#### `SiteCaching`
Same file · enum

How the answer may be kept outside: `Page`, `Revalidate`, `Never`, `Immutable`. Turned into `Cache-Control` by `PublicResult`.

#### `SiteResponse`
Same file · sealed record

One answer: `Status`, `ContentType`, `Body`, `Caching`, `Location`, `ContentSecurityPolicy`, `VariesByLanguage`, `NoIndex`,
`CacheControl`, `VariesByView`.

#### `SitePages`
Same file · sealed class, scoped

The heart of the module: decides what each address answers, including author and post-kind pages, and arranges a page's
template rows (each fixed list asked together, no post shown twice). Public members: `GetAsync(request)`, `SectionTerm(categoryId)`,
`AdsTxtPaths`, `AppLinkPaths`, `MaxPage` (10,000). Its private methods cover host redirects, crawl files, list pages, posts,
format variants, AMP, post rendering, breadcrumbs, app-link files, `ads.txt`, newsletter pages and the 404, 410 and 503 pages.
Called only by `PublicPage`.

#### `AdsInjection`
`src/WebApi.Modules.Site.UseCases/Pages/AdsInjection.cs` · static partial class

Puts ads into a post's page. `Apply(html, ads, designed, pluginUrl, nonce)` adds head tags and slot elements,
`Csp(beacon, nonce, pbsOrigin)` builds the policy, `Slot(...)` writes a placeholder, `NewNonce()`, `ReserveCss`. Called by `SitePages` and `AdsMarkers`.

#### `AdsMarkers`
`src/WebApi.Modules.Site.UseCases/Pages/AdsMarkers.cs` · static partial class

Reads the `data-ad-slot` markers ContentDesigner's Ad slot blocks leave in a designed page. `Has`, `Placed` (the values sent
as `placed=`), `Distinct`, `Strip` (remove all), `Resolve` (accepted markers become placeholders), `MaxPlaced` 12. Called by `SitePages` and `AdsInjection`.

#### `AdsMarkers.Marker`
Same file · sealed nested record

One marker: `Code`, `Place`, `After`, `Extra` (the design's own `data-mb-*` attributes).

#### `AudiencePage`
`src/WebApi.Modules.Site.UseCases/Pages/AudiencePages.cs` · enum

Which newsletter page: `Signup`, `Confirm`, `Unsubscribe`, `AdId`.

#### `AudienceText`
Same file · sealed record

The words of the newsletter pages in English and Arabic. `For(culture)`.

#### `AudiencePages`
Same file · static partial class

Matches and renders the newsletter pages, including their inline script and CSS. `Match(segments)`, `IsToken(token)`,
`Render(...)`, `Csp(nonce)`, `NewNonce()`. Called by `SitePages`; `IsToken` also by `AudienceProxy`.

#### `DefaultTemplate`
`src/WebApi.Modules.Site.UseCases/Pages/DefaultTemplate.cs` · sealed partial class, singleton

The HTML Site writes itself: `Post(...)` for a post without a design (web or AMP), `List(model)` for home, section, tag,
author and post-kind pages (with a template's rows when `Layout` is set), `Message(...)` for 404, 410 and 503 pages, `TitleOf(post)`, and the policies `PageCsp`, `AmpCsp`, `ListCsp`. Called by `SitePages`.

#### `Alternate`
Same file · sealed record

A language version of a page for `hreflang` and the language switcher: `Language`, `Href`, and `Default` = `x-default`.

#### `FeedLink`
Same file · sealed record

A feed of a list page: `Type`, `Title`, `Href`, with constants `Rss` and `Atom`.

#### `ListPageModel`
Same file · sealed class

Everything `DefaultTemplate.List` needs: head values, items, paging, breadcrumbs, alternates, feeds, JSON-LD, widgets, the
sidebar area, an author's `Photo` and `Links`, and `Layout` (the arranged template). Built by `SitePages`.

#### `LayoutCell`
Same file · sealed record

One region of a template row with the posts it shows: `Region`, `Items`.

#### `VideoScript`
`src/WebApi.Modules.Site.UseCases/Pages/VideoScript.cs` · static class

MudTail's video player on a post page: `Needed(html)` looks for `data-mud="video"`, `Inject(html)` adds the module script
named by `Url` to the head. Called by `SitePages`, not for AMP.

#### `DeviceViews`
`src/WebApi.Modules.Site.UseCases/Pages/DeviceViews.cs` · static class

`Pick(mobileHint, userAgent)` returns Mobile, Tablet or Desktop. Constants `Vary` and `AcceptClientHints`. Called by `PublicPage` and `PublicResult`.

#### `PostJsonLd`
`src/WebApi.Modules.Site.UseCases/Pages/JsonLdPage.cs` · sealed record

What Site knows of a post page for its structured data: `Trail`, `Section`, `Modified`, `Publisher`, `Language`, `Article`.

#### `PublisherInfo`
Same file · sealed record

The publisher as written in JSON-LD: `Id`, `Url`, `Name`, `AlternateName`, logo and profiles. `Of(origin, profile, fallbackName)` builds it from Seo's profile.

#### `JsonLdPage`
Same file · static partial class

`Apply(html, page)` merges the head's JSON-LD blocks and Site's additions into one `@graph` script, filling only missing
values. `Article(...)` writes the article of a page without a design; `Logo`, `SameAs`. Called by `SitePages`.

#### `PageInjection`
`src/WebApi.Modules.Site.UseCases/Pages/PageInjection.cs` · static partial class

String-level additions to any served page: `InHead`, `AtBodyStart`, `AtBodyEnd`, `Breadcrumbs`, `Ribbon`, `NoIndexMeta`,
`WithAmpLink`, `WithoutAmpLink`, `WithArticleSection`, `LocalizeKeywordLinks`, `KeywordTags`, `HasRelatedList`,
`WithLeadImageSpace` (reserves the lead image's space). Called by `SitePages` and `AdsInjection`.

#### `SiteUrls`
Same file · sealed class

Absolute addresses for one request, on the language's host, the primary host or the request's own address: `Origin(language)`,
`Absolute(language, encodedPath)`, and the static `Home(language)`. Created by `SitePages`.

#### `RichTextSanitizer`
`src/WebApi.Modules.Site.UseCases/Pages/RichTextSanitizer.cs` · sealed class, singleton

Allow-list HTML sanitizer (on `Ganss.Xss.HtmlSanitizer`) for a post's formatted text in the default template: text structure,
tables and links only. One method, `Sanitize(html)`. Called by `DefaultTemplate`.

#### `SiteAddress`
`src/WebApi.Modules.Site.UseCases/Pages/SiteAddress.cs` · static partial class

The rules of public addresses: `IsCulture`, `IsPublicId`, `Segments`, `Encode`, `IsSitePath`, `LastSegment`, `Query`,
`MaxPathLength` 1024, `Amp` = `amp`. Used throughout the module.

#### `Crumb`
`src/WebApi.Modules.Site.UseCases/Pages/SiteJsonLd.cs` · sealed record

One breadcrumb step: `Name` and `Url` (null for the current page).

#### `CollectionPageInfo`
Same file · sealed record

Input for the JSON-LD of a section or tag page: address, name, description, language, subject and site.

#### `SiteJsonLd`
Same file · static class

Builders of schema.org objects: `BreadcrumbList`, `ItemList`, `CollectionPage`, `WebSite`, `Publisher`, `Thing`, `Graph`, and
`Script(node)`, which serializes safely for HTML. Called by `SitePages` and `JsonLdPage`.

#### `SiteText`
`src/WebApi.Modules.Site.UseCases/Pages/SiteText.cs` · sealed record

The words Site itself writes (error pages, breadcrumbs, pager, ribbon), in Arabic for Arabic and in English for every other
language. `For(culture)`, `DirectionOf(culture)`, `NameOf(language)`, `CultureOf(servedLanguage, sample, defaultCulture)`, `PageOf(n)`.

#### `Sitemaps`
`src/WebApi.Modules.Site.UseCases/Pages/Sitemaps.cs` · static class

Writes the plain sitemap used without Module.Seo: `Urls(baseUrl, posts)`, `Index(baseUrl, files)`, `FileCount(posts)`,
`PostsPerFile` 500, `MaxFiles` 50,000. Called by `SitePages`.

### Seo

#### `ISiteSeo`
`src/WebApi.Modules.Site.UseCases/Seo/ISiteSeo.cs` · interface

Module.Seo's public answers: `GetSettingsAsync`, `GetRedirectsAsync`, `GetHeadAsync`, `GetProfileAsync`, `GetFileAsync`. Implemented by `SeoSiteSource`; called by `SiteSeoReader`.

#### `SeoSettings`
Same file · sealed record

`settings.json` as received: `Version`, `Indexable`, `Amp`, `PrimaryHost`, `Hosts`, `Languages`, `TagPrefix`, `ThinTagThreshold`, `LlmsTxt`.

#### `SeoRedirect`
Same file · sealed record

A manual redirect: `From`, `To`, `Status`.

#### `SeoHeadQuery`
Same file · sealed record

What `head.json` is asked: `Page` (`home`, `section` or `tag`, as constants), `Language`, `PageNumber`, `Name`, `Description`, `Concept`.

#### `SeoHead`
Same file · sealed record

A list page's head values: `Title`, `Description`, `NoIndex`, `NoIndexReason`.

#### `SeoFile`
Same file · sealed record

A crawl file as Seo answered it: status, content type, body, `CacheControl`.

#### `SeoImage`
Same file · sealed record

An image of the publication profile: `Url`, `Width`, `Height`.

#### `SeoProfile`
Same file · sealed record

The publication in one language: `Name`, `AlternateName`, `Logo`, `SameAs`.

#### `RedirectTable`
`src/WebApi.Modules.Site.UseCases/Seo/RedirectTable.cs` · sealed class

Seo's manual redirects indexed by path, and by path plus query for rules that have one. Keeps only status 301, 302 and 410
and only safe targets. `Match(path, query)`, `Location(to)`, `Count`, `Size`, `Empty`. Built by `SiteSeoReader`, used by `SitePages`.

#### `SeoMemory`
`src/WebApi.Modules.Site.UseCases/Seo/SiteSeoReader.cs` · sealed class, singleton

Per tenant: Seo's last settings answer on this replica, and until when a failing Seo is not asked (`RetryAfter` = 10 seconds).

#### `SiteSeoReader`
Same file · sealed class, scoped

Module.Seo behind the cache, with fallbacks: `SettingsAsync`, `RedirectsAsync`, `HeadAsync`, `ProfileAsync`, `FileAsync`. It
also reads the host's `IEnvironmentIndexing` (a host without it counts as not indexable). Called by `SitePages`.

#### `SeoState`
`src/WebApi.Modules.Site.UseCases/Seo/SiteSettings.cs` · enum

`Absent` (not active for the tenant), `Active`, `Unavailable` (failed and never answered on this replica).

#### `SiteSettings`
Same file · sealed record

The effective settings of the tenant's site, from Seo where it answered and from `SiteOptions` otherwise: languages, default
language, hosts, AMP, tag prefix, indexable, `llms.txt`. `Of`, `Plain`, `LanguagesOf`, `LanguageOf`, `HostOf`, `IsSiteHost`, `TagSegments`.

### Sources

#### `ISiteSource`
`src/WebApi.Modules.Site.UseCases/Sources/ISiteSource.cs` · interface

Everything the site reads about posts: `ResolveAsync`, `GetPostAsync`, `GetViewAsync`, `GetFormatAsync`, `ListPublishedAsync`,
`ListAsync`, `ListKindsAsync`. Implemented by `ContentSiteSource` and decorated by `CachingSiteSource`; called by `SitePages`
and `SiteTemplates`.

#### `IAppLinkFiles`
`src/WebApi.Modules.Site.UseCases/Sources/IAppLinkFiles.cs` · interface

`GetAsync(host, file)` for `assetlinks.json` and `apple-app-site-association`. Null when no Readers service is configured. Implemented by `ReadersAppLinkFiles`.

#### `AppLinkFile`
Same file · sealed record

An app-link file as answered: status, content type, body, `CacheControl`.

#### `SiteAddressStatus`
`src/WebApi.Modules.Site.UseCases/Sources/SiteModels.cs` · enum

What is at an address: `Found`, `Moved`, `Gone`, `NotFound`.

#### `SiteResolution`
Same file · sealed record

The answer for an address: `Status`, `PublicId`, `Location`, `Culture`, and optionally the `Post` itself.

#### `SitePost`
Same file · sealed record

A published post in one language: `PublicId`, `Title`, `PublishedAt`, `Document` (JSON), `Language`, `UrlPrefix`, `CanonicalPath`,
`Languages`, `Body`, `Summary`, `OriginalLanguage`, `Addresses`, `CategoryId`.

#### `SiteView`
Same file · enum

Which view of a design: `Page`, `Amp`, `Mobile`, `Tablet`, `Desktop`.

#### `SiteDesignPage`
Same file · sealed record

A designed page: `Html` and `PerView` (the design has a page for each view).

#### `SiteLink`
Same file · sealed record

One address of a post: `Culture`, `Path`.

#### `SiteListItem`
Same file · sealed record

A published post for the sitemap: `PublicId`, `Addresses`, `UpdatedAt`.

#### `SiteListPage`
Same file · sealed record

One page of all published posts for the sitemap: `Total`, `Items`.

#### `SiteListKind`
Same file · enum

Which posts a public list holds: `All`, `Term` (a section), `Concept` (a tag), `Author`, `PostKind`.

#### `SitePostKind`
Same file · sealed record

A post kind with a public list page: `Key`, `UrlPrefix`, `Names`, and `NameIn(language)` (the language, else English, else the key).

#### `SiteListQuery`
Same file · sealed record

A request for a page of a list: `Language`, `Kind`, `Subject`, `Page`, `PageSize`, `Display`, `Heading`.

#### `SiteSubject`
Same file · sealed record

The term, concept or author a list is about: `Id`, `Name`, `Slug`, `Description`, `Type`, `SameAs`, `Image`, `Links`.

#### `SiteProfileLink`
Same file · sealed record

A link an author page shows: `Label`, `Url`.

#### `SiteListEntry`
Same file · sealed record

One post in a list: `PublicId`, `Title`, `Summary`, `Path`, `PublishedAt`, `Html` (rendered in the list display).

#### `SiteList`
Same file · sealed record

A page of a list: `Language`, `Page`, `PageSize`, `Total`, `Subject`, `Items`, and the computed `Pages`.

#### `SiteSourceException`
Same file · sealed class, exception

An upstream could not answer. It never means "not found". `SitePages` turns it into a 503, and the fail-open readers catch it.

### Templates

#### `ISiteTemplatesSource`
`src/WebApi.Modules.Site.UseCases/Templates/ISiteTemplatesSource.cs` · interface

`GetPageAsync(kind, language)`: the SiteTemplates module's template of a page, `PageLayout.None` when it has none, null when
the module is not active. Implemented by `SiteTemplatesSiteSource`.

#### `TemplateKinds`
Same file · static class

The page kinds with templates: `home`, `section`, `tag`.

#### `RegionTypes`
Same file · static class

`main`, `posts`, `widgets`, `text`.

#### `LayoutRegion`
Same file · sealed record

One region: `Type`, `Width` (twelfths), `Display`, `Limit`, `Source`, `Value`, `Area`, `Title`, `Text`.

#### `PageLayout`
Same file · sealed record

A template as rows of regions. `Parse(json)` drops unknown regions, bounds the numbers (`MaxRegions` 12, `MaxPosts` 20,
width 1 to 12) and returns `None` unless there is exactly one `main` region. Also `IsEmpty`, `Main`.

#### `TemplatesOptions`
Same file · sealed class

`Site:Templates:*`: one property, `Enabled`.

#### `TemplatesMemory`
`src/WebApi.Modules.Site.UseCases/Templates/SiteTemplates.cs` · sealed class, singleton

Per replica: the last answer for each tenant, page kind and language (up to 10,000) and until when a failing call is not
repeated (10 seconds).

#### `SiteTemplates`
Same file · sealed class, scoped

The templates behind the stamped cache, failing open. `PageAsync(kind, language)` returns the template or null;
`ListAsync(source, query)` returns a fixed list, or null so that its region is left out. Called by `SitePages`.

### Widgets

#### `IWidgetsSource`
`src/WebApi.Modules.Site.UseCases/Widgets/IWidgetsSource.cs` · interface

`GetPageAsync(query)`: the boxes of a page, `WidgetsPage.None` when it has none, null when the Widgets module is not active. Implemented by `WidgetsSiteSource`.

#### `WidgetAreas`
Same file · static class

The closed list of area names: `home.after-list`, `home.sidebar`, `section.sidebar`, `tag.sidebar`, `post.sidebar`, `post.after-body`. `All`, `SidebarOf(kind)`.

#### `WidgetsQuery`
Same file · sealed record

What is asked for a page: `Kind` (`home`, `section`, `tag`, `post`), `Language`, `PublicId`, `Section`.

#### `WidgetsPage`
Same file · sealed partial record

The widgets of one page: HTML per area. `Parse(json)`, `Html(area)`, `IsEmpty`, `None`, and `IsSafe(html)`, the check that drops
fragments with scripts, frames, forms, event handlers and similar, or over `MaxFragment` (20,000 characters).

#### `WidgetsOptions`
Same file · sealed class

`Site:Widgets:*`: one property, `Enabled`.

#### `WidgetsMemory`
`src/WebApi.Modules.Site.UseCases/Widgets/SiteWidgets.cs` · sealed class, singleton

Per replica: the last answer for each page (up to 10,000) and until when a failing Widgets module is not asked (10 seconds).

#### `SiteWidgets`
Same file · sealed class, scoped

The Widgets module behind the stamped cache, failing open. `PageAsync(query)` returns the page's widgets or null. Called by `SitePages`.

#### `WidgetMarkers`
`src/WebApi.Modules.Site.UseCases/Widgets/WidgetMarkers.cs` · static partial class

The empty `mud-widget-area` blocks of a designed post. `Has(html)`, `Has(html, area)`, `Apply(html, widgets, amp)` fills or
removes them. Called by `SitePages`.

## Infrastructure

Project `src/WebApi.Modules.Site.Infrastructure`.

### Root

#### `InfrastructureServiceExtensions`
`src/WebApi.Modules.Site.Infrastructure/InfrastructureServiceExtensions.cs` · static class

`AddInfrastructureServices()` registers the tenant DbContext, integration events with source `site`, the state, the HTTP
client, every upstream source, their memories and readers. Called by `ServiceConfigs`.

### Data

#### `SiteDbContext`
`src/WebApi.Modules.Site.Infrastructure/Data/SiteDbContext.cs` · sealed class, `TenantDbContext`

Schema `site` in each tenant's database. Sets: `CacheStamps`, `PublicationStates`, `FormatPolicies`, plus the platform's
integration inbox and outbox. Migrations exist for PostgreSQL, SQL Server, MySQL and Oracle.

#### `SiteDesignTimeFactory`
`src/WebApi.Modules.Site.Infrastructure/Data/SiteDesignTimeFactory.cs` · internal sealed class

Creates `SiteDbContext` for `dotnet ef`, when migrations are added. Not used at run time.

#### `SiteState`
`src/WebApi.Modules.Site.Infrastructure/Data/SiteState.cs` · sealed class, scoped

Implements `ISiteState` and `ICacheStamps` over `SiteDbContext`. It stages changes and never saves them itself. Called by the event handlers, `SiteCache` users and `SitePages`.

### Data/Config

#### `CacheStampConfiguration`
`src/WebApi.Modules.Site.Infrastructure/Data/Config/SiteConfigurations.cs` · sealed class

EF mapping of `CacheStamp`: table `cache_stamps`, unique index on `TenantId`.

#### `PublicationStateConfiguration`
Same file · sealed class

EF mapping of `PublicationState`: table `publication_states`, unique on tenant and public id, `Version` as concurrency token.

#### `FormatPolicyConfiguration`
Same file · sealed class

EF mapping of `FormatPolicy`: table `format_policies`, column lengths, unique index on `TenantId`.

### Http

#### `SiteHttpClient`
`src/WebApi.Modules.Site.Infrastructure/Http/ContentSiteSource.cs` · sealed class, singleton

The module's one `HttpClient`: no cookies, no redirects, timeout from `Site:RequestTimeoutSeconds`, answers capped at
`MaxResponseBytes` (8 MB). `SendAsync(...)` adds `X-Tenant`, resolves URLs against `Site:ApiBaseUrl` and throws
`SiteSourceException` when the base URL is unset or the call fails. Used by every class in this folder.

#### `ContentSiteSource`
Same file · sealed class, scoped

Implements `ISiteSource` over `/api/content/public/...` and `/api/contentdesigner/render/...`. Maps the upstream JSON to the
models in `SiteModels.cs` and decides what is "not found" and what is a failure.

It contains the private wire records that deserialize Content's JSON, each with only the fields Site reads: `PostWire` (a
post), `ResolvedWire` (the answer of `resolve`), `AddressWire` (culture and path), `SubjectWire` (a term, concept or author), `LinkWire` (an author's link), `KindWire` (a post kind),
`ListItemWire` and `ListWire` (a page of a public list), `ItemWire` and `PageWire` (a page of all published posts).

#### `AdsSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/AdsSiteSource.cs` · sealed class, scoped

Implements `IAdsSource` over `/api/ads/public/...`. Refuses to forward a path outside `AdsForward.Paths`.

#### `AudienceSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/AudienceSiteSource.cs` · sealed class, scoped

Implements `IAudienceSource` over `/api/audience/public/...`, uncached. Contains the private record `WordingWire`, the JSON shape of the wording answer.

#### `ReadersAppLinkFiles`
`src/WebApi.Modules.Site.Infrastructure/Http/ReadersAppLinkFiles.cs` · sealed class, scoped

Implements `IAppLinkFiles` over `{Site:ReadersApiUrl}/.well-known/{file}`, sending the site's host in the header named by the constant `SiteHeader` (`X-Readers-Site`).

#### `SeoSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/SeoSiteSource.cs` · sealed class, scoped

Implements `ISiteSeo` over `/api/seo/site/...`. Contains the private wire records `SettingsWire`, `RedirectsWire`, `ProfileWire`
and `HeadWire` for `settings.json`, `redirects.json`, `profile.json` and `head.json`.

#### `SiteTemplatesSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/SiteTemplatesSiteSource.cs` · sealed class, scoped

Implements `ISiteTemplatesSource` over `/api/sitetemplates/public/page`.

#### `WidgetsSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/WidgetsSiteSource.cs` · sealed class, scoped

Implements `IWidgetsSource` over `/api/widgets/public/page`.

## Web

Project `src/WebApi.Modules.Site.Web`, the entry assembly.

### Root

#### `SiteModule`
`src/WebApi.Modules.Site.Web/SiteModule.cs` · sealed class, `IRuntimeModule`

The composition root the platform loads. Its `Manifest` has id `site`, version `0.1.0`, default settings and the event
subscriptions, and no permissions. `ConfigureServices` calls `ServiceConfigs.AddServiceConfigs`.

#### `SiteRoutes`
`src/WebApi.Modules.Site.Web/SiteRoutes.cs` · sealed class, `ICarterModule`

The module's only Carter module. Maps `PublicPage`, `AudienceProxy` and `AdsProxy` under `/api/site`.

#### `PublicPage`
`src/WebApi.Modules.Site.Web/PublicPage.cs` · static class

Maps anonymous `GET` and `HEAD /web/{**path}`, builds the `SiteRequest` from the HTTP request and returns a `PublicResult`.

#### `PageLanguage`
Same file · static partial class

`Of(html)` reads the `lang` of a page's `<html>` element, for the `Content-Language` header. Used by `PublicResult`.

#### `PublicResult`
Same file · sealed class, `IResult`

Writes a `SiteResponse` as HTTP: status, `Cache-Control`, `Vary`, `X-Robots-Tag`, `Referrer-Policy`, CSP, `Retry-After` on a 503,
and the ETag with 304 handling.

#### `SiteBaseUrl`
`src/WebApi.Modules.Site.Web/SiteBaseUrl.cs` · static class

Works out addresses of the request: `Of(setting, tenant, request)` for the site's absolute base URL, `RequestHost(request)` and
`RequestScheme(request)` from `X-Forwarded-Host` and `X-Forwarded-Proto`. Called by `PublicPage`.

#### `AdsProxy`
`src/WebApi.Modules.Site.Web/AdsProxy.cs` · static class

Maps `GET /web/_ads/floors`, `GET /web/_ads/currency.json` and `POST /web/_ads/analytics` and forwards them through
`IAdsSource`, with the headers in `Site:Ads:ForwardHeaders`. Contains the private class `ForwardedResult` (`IResult`), which writes the `AdsReply`.

#### `AudienceProxy`
`src/WebApi.Modules.Site.Web/AudienceProxy.cs` · static class

Maps the four `/web/_audience/...` calls and forwards them through `IAudienceSource`, adding the reader's address header.
Contains its own private class `ForwardedResult` (`IResult`), which writes the `AudienceReply` with `Cache-Control: no-store`.

### Configurations

#### `ServiceConfigs`
`src/WebApi.Modules.Site.Web/Configurations/ServiceConfigs.cs` · static class

`AddServiceConfigs(services, settings)` binds `SiteOptions`, calls `AddInfrastructureServices`, registers the use-case services
and the integration event handlers. Called by `SiteModule`.
