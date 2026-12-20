---
title: Changing the site's design
description: "A developer guide to the public site's look: where the HTML and CSS come from, what you can change without code, and which files to edit."
sidebar:
  order: 5
---

Module.Site does not have one theme. Different pages get their HTML from different places, so the first step of any design change is to find out **who draws the page you are looking at**. This page explains that, then walks through common changes.

See also: [overview](/site-module/), [how it works](/site-module/how-it-works/), [classes](/site-module/classes/), [using the module](/site-module/using/), [querying posts](/site-module/querying-posts/).

Paths that start with `src/` or `tests/` are in the `ModularBlazor.Module.Site` repository unless another module is named.

## Where the HTML and CSS come from

| What you see | HTML from | CSS from |
| --- | --- | --- |
| Home, section, tag, author and post-kind pages: header, heading, grid, pager | `DefaultTemplate.List` in `src/WebApi.Modules.Site.UseCases/Pages/DefaultTemplate.cs` | The constants `Css` and `ListCss` in the same file, inline |
| Each card inside those lists | Content, which renders the post kind's **list display** (`Site:ListDisplay`, `card` by default) through DynamicFields | The page's inline CSS (`ListCss` styles `.site-list`); the display writes markup only |
| Rows of a page laid out by a [SiteTemplates](/modules/site-templates/) template | `DefaultTemplate.List` (the arranged branch), for home, section and tag pages | `Css`, `ListCss` and `LayoutCss`, plus `WidgetCss` when a widgets region shows |
| A post **with** a published Content Designer design | `GET /api/contentdesigner/render/{publicId}` (Module.ContentDesigner) | `ContentDesigner:Stylesheets`, MudTail's core and editorial stylesheets by default |
| A post **with** a published design that has a `format` | Content's render of that `full-*` display, served through Content Designer's render route | As rendered |
| A post **without** a published design | `DefaultTemplate.Post` | `Css`, plus `WidgetCss` when the page has widgets |
| A post's AMP page, with a design | `GET /api/contentdesigner/render/{publicId}/amp` | A generated `<style amp-custom>`, colored by the tenant's brand (`GET /api/branding`) |
| A post's AMP page, without a design | `DefaultTemplate.Post` with `amp: true` | `Css` in `<style amp-custom>` |
| `?format={key}` variants | Content's `GET /api/content/public/{publicId}/render?display={key}` | As rendered |
| 404, 410 and 503 pages | `DefaultTemplate.Message` | `Css` |
| Newsletter pages | `AudiencePages.Render` in `Pages/AudiencePages.cs` | Their own, in that file |
| Breadcrumbs, staging ribbon | `PageInjection` in `Pages/PageInjection.cs`, added to any page | Inline styles written by `PageInjection` |
| Widgets | Finished HTML fragments from Module.Widgets, placed by `DefaultTemplate` or `WidgetMarkers` | `WidgetCss` on the site's own pages; the design's CSS on designed pages |
| Display ads | Empty slots added by `AdsInjection` (and `AdsMarkers` for designed pages) | Filled in the browser by MudTail's ads plugin |

The order of precedence for a post's web page is in `SitePages.RenderAsync`:

```mermaid
flowchart TD
    A[Post address resolved] --> B{Published design?}
    B -->|yes| C[Content Designer HTML]
    C --> D{Design has pages per view<br/>and the reader is on tablet or desktop?}
    D -->|yes| E[Ask again with view=tablet or desktop]
    D -->|no| F[Use that page]
    B -->|"no (404 or 401)"| G[DefaultTemplate.Post]
    B -->|"any other answer"| H[503, nothing cached]
    E --> I[Add keyword links, JSON-LD, breadcrumbs,<br/>widgets, format script, ads]
    F --> I
    G --> I
```

A renderer that fails never falls back to the default template. If you see the plain template on a post that should be designed, the render route answered 404 or 401: check that the design is published for that tenant.

## Without code, or with code

| Change | Code? | Where |
| --- | --- | --- |
| Layout of one post's page, per device and for AMP | No | Content Designer studio: `/contentdesigner/studio/{postId}` (`contentdesigner.arrange`, then `contentdesigner.publish`) |
| Starting layout of new designs of a post kind | No | A default document template in Content Designer (`contentdesigner.templates`) |
| How a block or field looks on every designed page | No | The field's display in DynamicFields (`dynamicfields.displays`) |
| What a list card contains | No | The kind's `card` display in DynamicFields |
| Which list display the site uses | No | `Site:ListDisplay` on the Host Modules page |
| Posts per list page | No | `Site:ListPageSize` |
| Reader formats offered | No | Site settings in Module.Readers, or `Site:Formats:*` |
| Which widgets show in which areas | No | [Widgets](/modules/widgets/) |
| Rows, fixed lists and text blocks on the home, section and tag pages | No | [SiteTemplates](/modules/site-templates/) (`sitetemplates.manage`) |
| A page for a post kind (`/{language}/{urlPrefix}`) | No | Module.Content, the content type's list page |
| Stylesheets of designed pages | No | `ContentDesigner:Stylesheets` |
| Brand colors and font of designed AMP pages | No | The tenant's branding |
| Site name, page titles and descriptions of list pages | No | Module.Seo's settings (the tenant name is used without it) |
| Colors or font of list pages and undesigned posts | **Yes** | `DefaultTemplate.Css`, `ListCss` |
| Header of list pages | **Yes** | `DefaultTemplate.List` |
| Structure of an undesigned post page | **Yes** | `DefaultTemplate.Post` |
| Words the site writes itself (Home, Previous, Page not found) | **Yes** | `Pages/SiteText.cs` |
| A new kind of URL | **Yes** | `Pages/SitePages.cs` |
| Breadcrumb look or position | **Yes** | `Pages/PageInjection.cs` |
| Where automatic ad slots go | **Yes** | `Pages/AdsInjection.cs` (designed pages can place ad slot blocks without code) |

## Example 1: change the colors

The home, section, tag pages and undesigned posts share one string, `DefaultTemplate.Css`. To give links and the page a brand color, edit it:

```csharp
private const string Css =
    "body{margin:0;font:1.125rem/1.7 system-ui,-apple-system,'Segoe UI',Tahoma,Arial,sans-serif;color:#1b1b1b;background:#fffdf8}" +
    "a{color:#0b5d4b}" +
    // ... the other rules stay ...
    "@media (prefers-color-scheme:dark){body{color:#eee;background:#121212}.meta{color:#aaa}.summary{color:#ccc}a{color:#7fd8c3}}";
```

Things to keep in mind:

- Change the `prefers-color-scheme:dark` rules together with the light ones. `ListCss` and `WidgetCss` have dark rules of their own.
- This is compiled into the module. Every tenant that runs the build gets the same colors; there is no per-tenant color setting for these pages.
- Designed pages do not use this string.
- Update the golden files (see [How to test](#how-to-test)): the CSS is part of them.

## Example 2: change the font

For a system font stack, edit the `font:` shorthand in `Css` as above.

A **web font** needs one more step, because the pages send a strict Content-Security-Policy:

| Policy | Used by | Fonts allowed today |
| --- | --- | --- |
| `DefaultTemplate.ListCsp` | Home, section, tag pages | `font-src 'self' data:` |
| `DefaultTemplate.PageCsp` | Undesigned post pages, error pages | None (`default-src 'none'`, no `font-src`) |
| `FormatScript.PageCsp(...)` | Undesigned post pages with the format chooser on | Check `Formats/FormatScript.cs` |
| `AdsInjection.Csp(...)` | Undesigned post pages while ads show | Check `Pages/AdsInjection.cs` |
| `DefaultTemplate.AmpCsp` | Undesigned AMP pages | None |

So a self-hosted font would:

1. be served from a path the gateway passes through on the site's hosts (for example under `/_content/**`, which the gateway already forwards);
2. get an `@font-face` rule in `Css`;
3. need `font-src 'self'` added to **each** web policy above that applies, otherwise it works on list pages and silently fails on posts (or works until ads are switched on).

## Example 3: change the header

Only list pages have a header. It is written in `DefaultTemplate.List`, starting at `<header class="site-head">`: the site name, then the language switcher. To add a tagline under the name:

```csharp
html.Append("<header class=\"site-head\"><a class=\"site-name\" href=\"").Append(Encode(page.HomeHref)).Append("\">")
    .Append(Encode(page.SiteName)).Append("</a>")
    .Append("<span class=\"site-tagline\">").Append(Encode(text.Tagline)).Append("</span>");
```

1. Add `public string Tagline { get; init; } = "";` to `SiteText` and fill it in **both** the `English` and `Arabic` instances. (`var text = SiteText.For(page.Culture);` is already there, just above.)
2. Add a `.site-tagline{...}` rule to `ListCss`.
3. HTML-encode every value with `Encode`. Nothing in this template is trusted markup except what Content already rendered.
4. Run the tests and refresh the eight golden files.

Post pages have no header: they start with the breadcrumbs (added by `PageInjection`) and, when undesigned, the language switcher. A header there means editing `DefaultTemplate.Post` for undesigned posts, and the designs or templates for designed ones.

## Example 4: change the post page layout

First decide which post page you mean.

**One designed post.** No code: open the studio, arrange the Mobile view (Tablet, Desktop and AMP can follow it or have their own design), check, publish.

**All future posts of a kind.** No code: arrange one post, save it as a document template and make it the kind's default. Designs that already exist do not change.

**Undesigned posts.** Code, in `DefaultTemplate.Post`. The method writes, in order: head, language switcher, `<h1>`, the date line, the summary, the body values, the blocks, then `post.after-body` widgets and the sidebar. For example, to show the summary above the date, move the line

```csharp
if (summary is not null) html.Append("<p class=\"summary\">").Append(Encode(summary)).Append("</p>");
```

above the `var date = ...` statement. Two constraints:

- The same method draws the AMP page (`amp == true`), so check both.
- `AdsInjection` puts the `top-banner` after the article's `<h1>` and counts paragraphs of the first `<article>` for in-article slots, not counting the date line and summary. Run `AdsInjectionTests` after moving elements.

The default template intentionally shows **no images or media**: a published document arrives without its field definitions, so only values that are surely text are printed. Publish a design for posts that need images.

## Example 5: change the list cards

There are three levels, from cheapest to most involved.

1. **Pick another display.** Set `Site:ListDisplay` to `teaser` or `list-item` (the starter list displays), or to a list display key the tenant created.
2. **Change what the display shows.** In DynamicFields, open the post kind's `card` display, edit its tree (for example leave out the summary or move the image), save the draft and publish. Do it for each post kind that appears in your lists: a display belongs to one field.
3. **Change the grid around the cards.** That is code: the `.site-list` rule in `DefaultTemplate.ListCss` is a grid of `minmax(16rem,1fr)` columns. For wider cards:

```csharp
".site-list{list-style:none;margin:1.5rem 0;padding:0;display:grid;gap:2rem;grid-template-columns:repeat(auto-fill,minmax(22rem,1fr))}" +
```

When Content returns an item without HTML, `DefaultTemplate.List` falls back to a plain `<article>` with an `<h2>` link and the summary. Change that branch too if you restyle the cards' own markup.

## Example 6: add a new page type

Before writing code, check whether it needs to be one. An "About us" page can simply be a published post of a kind whose URL prefix is, say, `pages`: it is served at `/en/pages/about` with no change at all.

If it really is a new kind of URL, routing is in `SitePages.AnswerAsync`. Order matters: **any two-segment path `/{language}/{something}` is already a section page** (or, with no posts there, a post kind's page), so a new two-segment route must be matched before the list-page block.

A sketch for a `/{language}/colophon` page:

```csharp
// SitePages.AnswerAsync, before the "ListOf(segments, settings)" block
if (segments.Length == 2 && settings.LanguageOf(segments[0]) is { } pageLanguage && segments[1] == "colophon")
{
    if (segments[0] != pageLanguage || trailing) return Redirect($"/{pageLanguage}/colophon");
    return new SiteResponse(200, SiteResponse.Html, template.Colophon(pageLanguage), SiteCaching.Page,
        ContentSecurityPolicy: DefaultTemplate.PageCsp);
}
```

```csharp
// DefaultTemplate
public string Colophon(string culture)
{
    var text = SiteText.For(culture);
    var html = Head(culture, text.ColophonTitle, null, amp: false);
    Style(html, amp: false);
    html.Append("</head><body><main><h1>").Append(Encode(text.ColophonTitle)).Append("</h1><p>")
        .Append(Encode(text.ColophonText)).Append("</p></main></body></html>");
    return html.ToString();
}
```

Then:

- add the two words to `SiteText` in English and Arabic;
- remember that a term with the slug `colophon` would now be unreachable as a section;
- decide on canonical, `hreflang` and whether it belongs in the sitemap (the sitemaps come from Content or Module.Seo and will not list it);
- add tests beside `ListPageTests`, including the trailing slash and the upper-case language redirect.

These snippets are written against the source and were not compiled.

## Right to left

- `<html dir>` comes from `SiteText.DirectionOf(culture)`: `rtl` for `ar`, `he`, `fa`, `ur`, `ps`, `sd`, `ug`, `yi`, `dv`, `ckb`.
- The template's CSS uses logical properties (`margin-inline`, `padding-inline-start`, `border-inline-start`, `text-align:start`), so Arabic mirrors without a second stylesheet. Keep new rules logical: no `left`, `right`, `margin-left`.
- Numeric dates are isolated with `dir="ltr"` on the `<time>` element.
- The site's own words exist in English and Arabic only: `SiteText.For` returns Arabic for `ar*` and English for every other language. Adding French means adding a third `SiteText` instance and extending `For`.
- List pages have golden files in both directions. Look at the `.ar.html` diff as carefully as the `.en.html` one.

## Caching pitfalls

When a change "does not show", it is usually one of these.

| Symptom | Why | What to do |
| --- | --- | --- |
| Code change not visible | The module DLL was not replaced | Build `WebApi.Modules.Site.Web`, upload and activate it on the Host Modules page |
| New display revision not on list pages | Site caches Content's answers for `Site:CacheSeconds` (60) and does not subscribe to `dynamicfields.display-published.v1`; DynamicFields also has a display cache | Wait, or set `Site:CacheSeconds` to `0` while you work |
| Block template or Content Designer setting change not on a designed page | Content Designer caches rendered pages for `ContentDesigner:RenderCacheMinutes` (10) and announces no event for these | Wait, or set it to `0` while you work |
| New brand color not on an AMP page | Content Designer keeps the brand for 5 minutes | Wait |
| Published design shows at once, a setting does not | Publication, design and widget events give the tenant a new cache stamp; settings changes do not | Wait `CacheSeconds` |
| Another replica still shows the old page | Each replica re-reads the stamp every `Site:StampCheckSeconds` (2) | Wait a few seconds |
| Browser or CDN shows the old page | `Site:BrowserCacheSeconds` above `0` lets them reuse it without asking | Keep it at `0` while working |
| `304` in the network tab | The ETag is a hash of the body; same body, same ETag | Nothing: a changed body gets a new ETag |
| Desktop change invisible on your phone emulator, or the reverse | A design with pages per view is chosen by `Sec-CH-UA-Mobile` and the user agent (`DeviceViews.Pick`), each view cached apart | Test with the right client hint and user agent |
| A CDN serves the mobile page to desktops | Such pages send `Vary: Sec-CH-UA-Mobile, User-Agent`; the CDN must honor it | Configure the CDN to respect `Vary` |

## How to test

Restoring packages needs a token with `read:packages` in the environment variable `GITHUB_PACKAGES_TOKEN`.

```bash
dotnet test ModularBlazor.Module.Site.slnx
```

Unit tests only, which is where all the rendering tests are:

```bash
dotnet test tests/WebApi.Modules.Site.UnitTests
```

Useful test classes, under `tests/WebApi.Modules.Site.UnitTests/Pages/`:

| You changed | Run |
| --- | --- |
| List pages, header, `ListCss` | `ListPageTests` |
| Undesigned post page | `DefaultTemplateTests`, `PostPageTests`, `PostJsonLdTests` |
| AMP | `AmpTests` |
| Pages per view | `DeviceViewTests` |
| Formats | `FormatPageTests` |
| Ads placement | `AdsInjectionTests`, `AdsMarkersTests`, `AdsTagsTests` |
| Widgets | `WidgetsTests` |
| Template layout | `TemplateTests` |
| Video player script | `VideoScriptTests` |
| Breadcrumbs, `noindex` | `BreadcrumbAndIndexingTests` |

```bash
dotnet test tests/WebApi.Modules.Site.UnitTests --filter "FullyQualifiedName~ListPageTests"
```

### Golden files

The home, section and tag pages in English and Arabic, and a home page laid out by a template, are compared with eight files
in `tests/WebApi.Modules.Site.UnitTests/Golden/` (`home.en.html`, `home.ar.html`, `section.*.html`, `tag.*.html`,
`home-template.*.html`). After an intended change, regenerate them and **read the diff**:

```bash
UPDATE_GOLDEN=1 dotnet test tests/WebApi.Modules.Site.UnitTests --filter "FullyQualifiedName~ListPageTests"
git diff tests/WebApi.Modules.Site.UnitTests/Golden
```

PowerShell:

```powershell
$env:UPDATE_GOLDEN = "1"
dotnet test tests/WebApi.Modules.Site.UnitTests --filter "FullyQualifiedName~ListPageTests"
Remove-Item Env:UPDATE_GOLDEN
```

While `UPDATE_GOLDEN` is `1` the comparison is skipped, so unset it and run the tests once more before you commit.

The tests use fake sources. They tell you nothing about a designed page's look or about a display you edited in DynamicFields: check those in a browser, in both languages, on a phone width and a desktop width.
