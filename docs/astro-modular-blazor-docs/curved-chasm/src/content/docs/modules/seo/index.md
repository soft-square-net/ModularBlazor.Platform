---
title: SEO
description: The SEO runtime module (Module.Seo). The tenant's SEO policy and publication profile, checks on each post's rendered page before it is published, keyword links, cornerstones, suggestions and the orphan report.
---

> **Status: implemented** in the repository
> [`ModularBlazor.Module.Seo`](https://github.com/soft-square-net/ModularBlazor.Module.Seo) (`main`, wave 9c of its
> rollout, with "Suggest with AI" in the panel). The full design and what is built are in the repository's `docs/` folder (`design.md`, `policy.md`,
> `checks.md`, `panel.md`, `links.md`, `suggestions.md`).

**SEO** is a runtime module (id, route prefix and schema `seo`). It owns:

- **The SEO policy**: rules and their levels (warn or block) and limits, per post kind and language, versioned, starting
  from a starter policy; and the **publication profile** per language.
- **The checks** on a post's rendered page: `POST /api/seo/check` for the editors' panel, and a **publish check** that
  Content asks before a version goes live. A blocking finding stops publishing unless someone with
  `content.publish-override` publishes anyway, with a reason.
  The checks read values as the field's [value rules](/modules/dynamic-fields/) leave them: a hidden value counts as
  missing and a calculated one as present, in each language. The panel's search and social previews apply the same
  show-when rules and formulas (not yet the kind's sharing defaults). The panel's client module is two assemblies,
  `soft.square.net.Module.Seo.dll` and `soft.square.net.DynamicFields.Rendering.dll`, uploaded together as a .zip; with
  the first alone the previews show stored values.
- **Links**: `Seo.Linking` adds keyword links to a rendered body; the link graph, **cornerstones** and the
  `seo.related` display node.
- **Suggestions**: keyword suggestions from cheap sources (text match, used together, section), link suggestions and the
  **orphan report**.
- **The SEO panel** that Content's post page and the ContentDesigner studio host.

It provides `PublishCheck` and three `KeywordSuggester` providers through the platform's
[provider contracts](/backend/provider-contracts/), and follows Content's publication events for the link graph.

Its permissions are on [Permissions, roles and scopes](/modules/seo/permissions/).

**Errors answer in the caller's language** (PR #27). Every problem details answer from the module's endpoints follows the
request's language, set by the platform from `?culture=` or `Accept-Language`. The title comes from the status (400, 401,
403, 404, 409, 503, 500) in the same words as Content, and the detail is the use case's own message, in Arabic from the
module's `i18n/ar.json` (check, suggestions, links and cornerstones, policy with its validation problems, redirects, site
head and site files, and the 409s). For example, with `Accept-Language: ar`, `POST /api/seo/check` answers 503 in Arabic
when Content or DynamicFields cannot be reached. Status codes, extensions and the OpenAPI document did not change. The two
"could not be reached" messages stay English inside the check's `Result`, because the publish check tells them apart by
that text; only the problem details are translated.

## The site (phase 3, wave 9c)

Since wave 9c the module also owns the site as crawlers see it (the repository's `docs/site.md`). Waves 10–11 (sitemaps,
feeds, `llms.txt`, Site and Content reading these answers) come next.

- **Site settings** in the policy (`site`): per crawler group allowed or blocked (`search` and `ai-answers` allowed,
  `ai-training` blocked by default), overrides per crawler (`GPTBot: true`), paths kept out, extra `robots.txt` lines,
  the **thin-tag threshold** (a tag page with fewer posts is `noindex`; default 3) and whether `llms.txt` is served.
- **Publication settings** (`publication`): **AMP** (off for new tenants; Content reads it) and the **primary host**,
  to which other site hosts answer 301. The profile gains the home page's description per language; tag pages live
  at `/tags` (`/ar/tags/{slug}`).
- **Manual redirects** (`/api/seo/redirects`; reading for any member, changes with `seo.policy`): 301, 302 or 410 from
  an old path (with its query, if any) to a site path or an http(s) address. Chains are refused; at most
  `Seo:MaxRedirects` (20 000) per tenant. Content's address history still answers posts' own old addresses.
- **Anonymous answers** under `/api/seo/site/` (tenant from the host or `X-Tenant`): `settings.json` (version,
  `indexable`, `amp`, hosts per language, languages, tag prefix), `redirects.json`, `head.json?page=home|section|tag`
  (title, description, `noindex` with its reason), `profile.json?language=` (the publication's name, other name, logo and
  `sameAs` in a language, for the JSON-LD `publisher`), `robots.txt` by crawler group, and `.well-known/tdmrep.json` (the
  W3C TDM reservation, `1` while AI training is blocked). All follow the host's indexable flag: off, `robots.txt`
  disallows everything and every head is `noindex`.
- **News sitemap**: `site.newsSitemapLeaveOutKinds` (default none) keeps posts of the chosen kinds out of
  `/sitemap-news.xml`. They stay indexable and in the other sitemaps and feeds. Set it per kind on **Site and crawlers**.
- Screens: **Site and crawlers**, **Redirects**, and the profile changes, in Arabic and English.

## JSON-LD in the page's head

Every published page carries its structured data as **one** `<script type="application/ld+json">` in its `<head>`, on the
web page and on the AMP page (AMP allows it as a non-executable script). Module.Site writes it: the designed article
(ContentDesigner, through DynamicFields' `PageHead`) and the breadcrumb trail as one `@graph`; the home page has `WebSite`,
the publisher and an `ItemList`; section and tag pages a `CollectionPage`.

- **From the post's own values**: headline, description, image, `datePublished`, author, `inLanguage` and the rest come
  from the post and its SEO values (per language); nothing is made up, and no empty value is written.
- **From Module.Seo's publication profile** (`profile.json`, in the page's language): the `publisher`
  (`NewsMediaOrganization`) with its name, other name, `logo` and `sameAs`. Without a profile the article keeps the
  publisher its design has.
- **`dateModified`** is when the version readers see went live, unless the article has its own.
- **Safe in the page**: letters (Arabic) are written as they are; `<`, `>`, `&` and the line separators U+2028/U+2029 are
  escaped, so no value can end the script. Addresses are absolute, on the tenant's public host.

Check a page with the browser's "view source", or with Google's Rich Results Test (it needs the public internet).
