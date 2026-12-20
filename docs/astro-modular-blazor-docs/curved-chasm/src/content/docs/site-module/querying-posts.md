---
title: Using and querying posts
description: "Every way to read posts in ModularBlazor: Content's REST API, the site's public routes, Search, Readers, lookups, events and C#, with an example of each."
sidebar:
  order: 6
---

Posts belong to **Module.Content**. Module.Site owns no posts: it reads Content's anonymous API and turns the answers into web pages. This page lists the ways to read posts that exist in the source today, with one example each.

See also: [overview](/site-module/), [how it works](/site-module/how-it-works/), [classes](/site-module/classes/), [using the module](/site-module/using/), [design guide](/site-module/design-guide/).

:::note
All requests and responses on this page are **built from the source code** (routes, DTOs, serializer defaults). They were **not run against a live server**. Ids, hosts, titles and dates are made up, and long responses are shortened. JSON property names are the camelCase form of the C# records.
:::

## I want to... use this

| I want to... | Use this | Auth |
| --- | --- | --- |
| List the newest published posts in a language | [`GET /api/content/public/lists/{language}`](#1-newest-posts-in-a-language) | Anonymous |
| List the posts of a section | [`GET /api/content/public/lists/{language}/terms/{term}`](#2-posts-of-a-section) | Anonymous |
| List the posts with a tag | [`GET /api/content/public/lists/{language}/concepts/{concept}`](#3-posts-with-a-tag) | Anonymous |
| List an author's posts | [`GET /api/content/public/lists/{language}/authors/{author}`](#authors-and-post-kinds) | Anonymous |
| List the posts of one post kind | [`GET /api/content/public/lists/{language}?kind={key}`](#authors-and-post-kinds) | Anonymous |
| Get list items as ready HTML cards | [`?display=card`](#4-list-items-as-html-cards) | Anonymous |
| Get one post as a list card | [`?post={publicId}`](#5-one-post-as-a-list-item) | Anonymous |
| Walk all published posts and their addresses | [`GET /api/content/public`](#6-all-published-posts-and-their-addresses) | Anonymous |
| Get a post by its public id | [`GET /api/content/public/{publicId}`](#7-a-post-by-public-id) | Anonymous |
| Find the post at a URL or slug | [`GET /api/content/public/resolve`](#8-a-post-by-address-slug) | Anonymous |
| Get a post rendered as HTML | [`GET /api/content/public/{publicId}/render`](#9-a-post-rendered-as-html) | Anonymous |
| Get a post's designed page or AMP page | [`GET /api/contentdesigner/render/{publicId}`](#10-the-designed-page-and-the-amp-page) | Anonymous |
| Get related posts for a page | [`GET /api/seo/related`](#11-related-posts-moduleseo) | Anonymous |
| Show posts to readers on the web | [The site's public routes](#12-the-sites-public-routes) | Anonymous |
| Read feeds or sitemaps | [Crawl files](#13-feeds-sitemaps-robotstxt-llmstxt) | Anonymous |
| Search published posts by text (back office) | [`POST /api/search/query`](#14-full-text-and-hybrid-search) | `search.query` |
| Find posts similar to a post | [`POST /api/search/related`](#15-posts-like-a-post) | `search.query` |
| Find passages similar to a draft | [`POST /api/search/similar-text`](#16-passages-close-to-a-text) | `search.query` |
| List my posts, my reviews, the desk | [`GET /api/content/posts?view=`](#17-working-posts-by-view) | Signed in |
| Read one post with its draft and history | [`GET /api/content/posts/{id}`](#18-one-working-post) | Signed in |
| Preview an unpublished post | [`GET /api/content/posts/{id}/render`](#19-preview-of-a-working-post) | Signed in |
| List post kinds, categories, presses | [`/kinds`, `/categories`, `/presses`](#20-kinds-categories-presses) | Signed in |
| List the shared contents posts are made of | [`GET /api/content/contents`](#21-shared-contents) | Signed in |
| Fill a post picker or autocomplete | [`/api/content/lookups/posts`](#22-lookups) | Signed in |
| Poll what changed in the tenant | [`GET /api/content/events`](#23-the-tenant-event-feed) | `content.events` |
| Poll what changed in one post | [`GET /api/content/posts/{id}/events`](#24-one-posts-event-feed) | Signed in |
| React when a post is published | [Integration events](#25-integration-events) | Module subscription |
| Read posts inside Module.Site in C# | [`ISiteSource`](#26-in-process-c-isitesource) | In process |
| Read posts from another module in C# | [HTTP through the gateway](#27-c-from-another-module-or-service) | Anonymous for published posts |
| Serve apps and public frontends at scale | [Readers API](#28-readers-public-api) | Anonymous, per site host |
| See what was exported to Readers | [`GET /api/readers/posts`](#29-export-state-modulereaders) | `readers.read` |
| Load posts from browser JavaScript | [Client-side fetch](#30-client-side-javascript) | Anonymous |

## Conventions for the examples

- `https://api.example.com` is the platform **gateway**. `https://news.example.com` is a **site host**. `https://readers.example.com` is the **Readers service**.
- The tenant comes from the host name or from the `X-Tenant` header. The examples use `X-Tenant: acme`.
- On a site host the gateway removes a client's `X-Tenant` and sends everything to Module.Site, so the `/api/...` calls below go to the gateway, not to the site host.
- `$TOKEN` is an access token of a user or service client of the platform.
- Errors from Content are problem documents (`application/problem+json`).

## Public reads from Content

These return **published data only**: the immutable snapshot readers get, never a draft.

### 1. Newest posts in a language

`GET /api/content/public/lists/{language}`

| Parameter | Meaning |
| --- | --- |
| `language` (path) | The language folder: `ar`, `en`, `en-gb` |
| `page` | From 1. Default 1 |
| `pageSize` | 1 to 100. Default 20 |
| `display`, `heading`, `device` | See [example 4](#4-list-items-as-html-cards) |
| `post` | See [example 5](#5-one-post-as-a-list-item) |

Sorting is fixed: newest first, by the day each post first went live. There is no sort parameter.

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/lists/en?page=1&pageSize=2"
```

```json
{
  "language": "en",
  "page": 1,
  "pageSize": 2,
  "total": 134,
  "display": null,
  "term": null,
  "concept": null,
  "items": [
    {
      "publicId": "k3v9q2",
      "postKind": "post.news",
      "title": "City opens a new metro line",
      "summary": "Trains run from Saturday.",
      "leadImage": {
        "fileId": "8a1f",
        "url": "/api/storage/public/acme/8a1f",
        "width": 1600,
        "height": 900,
        "alt": "A train at the platform",
        "image": null
      },
      "firstPublishedAt": "2026-12-14T08:30:00+00:00",
      "publishedAt": "2026-12-14T10:05:00+00:00",
      "updatedAt": "2026-12-14T10:05:00+00:00",
      "path": "/en/news/2026/12/14/k3v9q2",
      "addresses": [
        { "culture": "ar", "path": "/ar/news/2026/12/14/k3v9q2" },
        { "culture": "en", "path": "/en/news/2026/12/14/k3v9q2" }
      ],
      "noIndex": false,
      "canonical": null,
      "canonicalElsewhere": false,
      "html": null
    }
  ],
  "device": "default",
  "amp": false
}
```

A malformed language, a `page` below 1 or a `pageSize` outside 1 to 100 is a validation error.

### 2. Posts of a section

`GET /api/content/public/lists/{language}/terms/{term}`

`term` is a Taxonomies term **id or slug**. Same `page`, `pageSize`, `display`, `heading`, `device`. `404` when the term does not exist, `503` when Taxonomies cannot be asked.

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/lists/en/terms/politics?pageSize=10"
```

The response is the same as above, with `term` filled in:

```json
{
  "language": "en",
  "page": 1,
  "pageSize": 10,
  "total": 42,
  "display": null,
  "term": {
    "id": "12",
    "name": "Politics",
    "slug": "politics",
    "description": "Elections, parliament and government.",
    "nameLanguage": "en",
    "slugInLanguage": false,
    "type": null,
    "sameAs": null
  },
  "concept": null,
  "items": [],
  "device": "default",
  "amp": false
}
```

### 3. Posts with a tag

`GET /api/content/public/lists/{language}/concepts/{concept}`

`concept` is a Keywords concept **id or slug**. `404` when it does not exist, `503` when Keywords cannot be asked.

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/lists/en/concepts/cairo-metro"
```

```json
{
  "language": "en",
  "page": 1,
  "pageSize": 20,
  "total": 7,
  "display": null,
  "term": null,
  "concept": {
    "id": "9",
    "name": "Cairo Metro",
    "slug": "cairo-metro",
    "description": "The city's underground railway.",
    "nameLanguage": "en",
    "slugInLanguage": false,
    "type": "Place",
    "sameAs": ["https://www.wikidata.org/wiki/Q1025418"]
  },
  "items": [],
  "device": "default",
  "amp": false
}
```

### Authors and post kinds

`GET /api/content/public/lists/{language}/authors/{author}` lists a published author's posts, newest first, with `author`
filled in. `{author}` is the author's address or one of their names; `404` when there is no such author. It takes the same
`page`, `pageSize`, `display`, `heading` and `device` as the other lists.

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/lists/en/authors/mona-adel?pageSize=10"
```

```json
{
  "language": "en", "page": 1, "pageSize": 10, "total": 3,
  "author": {
    "id": "mona-adel", "name": "Mona Adel", "slug": "mona-adel", "description": "Transport reporter.",
    "type": "Person", "sameAs": ["https://example.org/mona"], "image": null,
    "links": [ { "label": "Website", "url": "https://example.org/mona" } ]
  },
  "items": []
}
```

The author records themselves are at `GET /api/content/public/authors/{language}` (all) and
`GET /api/content/public/authors/{language}/{slug}` (an array with one, `404` when unpublished or unknown). Each has
`slug`, `language`, `name`, `bio`, `photoUrl` and `links`.

On the all-posts route, `?kind={key}` narrows the list to one post kind. `GET /api/content/public/kinds` lists the kinds that
have a list page:

```bash
curl -H "X-Tenant: acme" "https://api.example.com/api/content/public/kinds"
curl -H "X-Tenant: acme" "https://api.example.com/api/content/public/lists/en?kind=post.recipe"
```

```json
[ { "key": "post.recipe", "urlPrefix": "recipes", "names": { "en": "Recipes", "ar": "وصفات" } } ]
```

### 4. List items as HTML cards

Add `display` to any of the three list routes and each item's `html` is filled with the post rendered in that DynamicFields list display.

| Parameter | Meaning |
| --- | --- |
| `display` | `card`, `teaser`, `list-item`, or a list display key of the tenant |
| `heading` | Heading level of each item's title, 2 to 6. Default 2 |
| `device` | `default`, `mobile`, `tablet`, `desktop` or `amp` |

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/lists/ar?display=card&heading=3&device=mobile"
```

```json
{
  "language": "ar",
  "page": 1,
  "pageSize": 20,
  "total": 120,
  "display": "card",
  "items": [
    {
      "publicId": "k3v9q2",
      "title": "افتتاح خط مترو جديد",
      "path": "/ar/news/2026/12/14/k3v9q2",
      "html": "<article data-df-display=\"card\">...</article>"
    }
  ],
  "device": "mobile",
  "amp": false
}
```

`amp` is `true` only when `device=amp` and the tenant has AMP on.

### 5. One post as a list item

`GET /api/content/public/lists/{language}?post={publicId}`

The list then holds that one post if it is live in the language, and is empty otherwise. `post` is accepted on the all-posts route only.

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/lists/en?post=k3v9q2&display=teaser"
```

```json
{ "language": "en", "page": 1, "pageSize": 20, "total": 1, "display": "teaser",
  "items": [ { "publicId": "k3v9q2", "title": "City opens a new metro line", "html": "<article>...</article>" } ] }
```

### 6. All published posts and their addresses

`GET /api/content/public`

The sitemap query: published posts that have an address, oldest post first, in a stable order.

| Parameter | Meaning |
| --- | --- |
| `page` | From 1. Default 1 |
| `pageSize` | 1 to 500. Default 100 |
| `prefix` | Only posts under this URL prefix, such as `news` |

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public?page=1&pageSize=100&prefix=news"
```

```json
{
  "page": 1,
  "pageSize": 100,
  "total": 3120,
  "items": [
    {
      "publicId": "k3v9q2",
      "postKind": "post.news",
      "title": "City opens a new metro line",
      "urlPrefix": "news",
      "canonicalPath": "/en/news/2026/12/14/k3v9q2",
      "addresses": [
        { "culture": "en", "path": "/en/news/2026/12/14/k3v9q2" },
        { "culture": "ar", "path": "/ar/news/2026/12/14/k3v9q2" }
      ],
      "languages": ["ar"],
      "publishedAt": "2026-12-14T10:05:00+00:00",
      "updatedAt": "2026-12-14T10:05:00+00:00"
    }
  ]
}
```

### 7. A post by public id

`GET /api/content/public/{publicId}`

`culture` (optional, for example `ar-EG`) applies the published translations of that culture and its parents; what is not translated comes from the post's own text. `legacy-{id}` is accepted as a public id for old posts.

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/k3v9q2?culture=ar"
```

```json
{
  "id": 42,
  "publicId": "k3v9q2",
  "permalink": "/api/content/public/k3v9q2",
  "postKind": "post.news",
  "pressId": "daily",
  "categoryId": "daily-12",
  "title": "City opens a new metro line",
  "publishedAt": "2026-12-14T10:05:00+00:00",
  "schemaId": "post.news",
  "schemaVersion": 3,
  "document": {
    "schemaId": "post.news",
    "schemaVersion": 3,
    "content": { "headline": "افتتاح خط مترو جديد" },
    "style": {},
    "children": [
      {
        "nodeId": "body",
        "postKind": "post.news",
        "schemaId": "block.body",
        "schemaVersion": 1,
        "content": {},
        "style": {},
        "children": []
      }
    ]
  },
  "languages": ["ar"],
  "servedLanguages": ["ar"],
  "urlPrefix": "news",
  "canonicalPath": "/ar/news/2026/12/14/k3v9q2",
  "body": "",
  "concepts": null,
  "linking": null,
  "language": "ar",
  "originalLanguage": "en",
  "addresses": [
    { "culture": "en", "path": "/en/news/2026/12/14/k3v9q2" },
    { "culture": "ar", "path": "/ar/news/2026/12/14/k3v9q2" }
  ]
}
```

`concepts` and `linking` are filled when Keywords and Module.Seo's keyword-link policy could be read.

### 8. A post by address (slug)

`GET /api/content/public/resolve`

There is no "get by slug alone" route. A slug is looked up together with what comes before it in the URL.

| Parameter | Meaning |
| --- | --- |
| `prefix` (required) | Everything before the last segment: `en/news`, `en/news/2026/12/14` |
| `slug` (required) | The last segment: a slug or a public id |
| `culture` | Another language asked for besides the path |

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/resolve?prefix=en/articles&slug=metro-line-opens"
```

The answer is `200` with one of three `status` values.

Found (`post` has the same shape as example 7):

```json
{
  "status": "found",
  "publicId": "k3v9q2",
  "location": null,
  "post": { "id": 42, "publicId": "k3v9q2", "title": "City opens a new metro line" },
  "language": "en"
}
```

Moved (redirect the reader to `location`):

```json
{ "status": "moved", "publicId": "k3v9q2", "location": "/en/articles/new-metro-line", "post": null, "language": "en" }
```

Gone (it was published here and is not any more):

```json
{ "status": "gone", "publicId": "k3v9q2", "location": null, "post": null, "language": null }
```

`404` when no post ever had the address, or the post is not published in that language. Matching is exact, case included.

### 9. A post rendered as HTML

`GET /api/content/public/{publicId}/render`

| Parameter | Meaning |
| --- | --- |
| `display` | A page display key. Default `full`; the starter formats are `full-visual`, `full-skim`, `full-long-read`, `full-listen` |
| `device` | `default`, `mobile`, `tablet`, `desktop`, `amp` |
| `culture` | A language tag such as `ar` or `en-GB` |

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/k3v9q2/render?display=full-skim&culture=en"
```

The response is not JSON. It is a whole HTML document with `Content-Type: text/html; charset=utf-8` and a `Content-Language` header:

```html
<!doctype html>
<html lang="en" dir="ltr">
<head>...</head>
<body>...</body>
</html>
```

A display the post's kind does not have is `404`. `503` when DynamicFields cannot be asked and no cached page exists.

## Public reads from other modules

### 10. The designed page and the AMP page

`GET /api/contentdesigner/render/{publicId}` and `GET /api/contentdesigner/render/{publicId}/amp`

Anonymous. `culture` on both; on the web route also `view` (`mobile`, `tablet`, `desktop`) and `ads=none` (leave the design's ad slots out).

```bash
curl -i -H "X-Tenant: acme" \
  "https://api.example.com/api/contentdesigner/render/k3v9q2?culture=ar&view=desktop"
```

```http
HTTP/1.1 200 OK
Content-Type: text/html; charset=utf-8
X-Design-Outputs: responsive

<!doctype html><html lang="ar" dir="rtl"> ... </html>
```

`X-Design-Outputs` is `responsive`, or the views whose page differs, such as `mobile,desktop`. `404` when the post has no published design.

### 11. Related posts (Module.Seo)

`GET /api/seo/related`

Anonymous. The pinned posts first, then published posts sharing concepts with the page.

| Parameter | Meaning |
| --- | --- |
| `post` | The post the page is for (left out of the answer) |
| `concept` | A concept id; repeatable |
| `pinned`, `hidden` | Posts to put first, or never to show; repeatable |
| `section`, `limit`, `culture` | Section, how many, language |

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/seo/related?post=42&concept=9&limit=3&culture=en"
```

```json
[
  {
    "postId": "57",
    "publicId": "p8s1d4",
    "title": "How the second line was built",
    "url": "/en/articles/second-line",
    "publishedAt": "2026-11-30T07:00:00+00:00",
    "pinned": false,
    "sharedConcepts": ["9"]
  }
]
```

## The site's public routes

### 12. The site's public routes

On a site host, Module.Site answers `GET` and `HEAD`, anonymously, with HTML (inside the platform this is the single route `/api/site/web/{**path}`). These routes do not return JSON.

| Query | Request |
| --- | --- |
| Home of a language | `GET /en/` (`/` answers 301 to the default language) |
| Home, page 2 | `GET /en/?page=2` (`?page=1` answers 301 to `/en/`) |
| Section | `GET /en/politics` (a term id answers 301 to its slug) |
| Tag | `GET /en/tags/cairo-metro` (the `/tags` prefix comes from Module.Seo) |
| Author | `GET /en/authors/mona-adel` (another of the author's names answers 301) |
| Post kind | `GET /en/recipes` (the kind's URL prefix; needs a list page) |
| Post | `GET /en/articles/metro-line-opens` |
| Post in another language | `GET /en/articles/metro-line-opens?lang=ar` answers 301 to the Arabic address |
| Post in a reader format | `GET /en/articles/metro-line-opens?format=full-skim` (`noindex`; `204` when the kind has no such display; `404` when the site does not allow the key; `format=full` answers 301) |
| AMP page | `GET /amp/en/articles/metro-line-opens` (301 to the post while AMP is off) |

```bash
curl -i "https://news.example.com/en/politics?page=2"
```

```http
HTTP/1.1 200 OK
Content-Type: text/html; charset=utf-8
Content-Language: en
Cache-Control: public, max-age=0, must-revalidate
ETag: "3F2A..."

<!doctype html><html lang="en" dir="ltr"><head><meta charset="utf-8"> ...
```

Other answers: `301` for moved posts, `410` for posts taken down, `404` for unknown addresses or a page past the last, `503` with `Retry-After: 30` when Content or Content Designer cannot answer. There is no search results page or date archive route in Module.Site.

### 13. Feeds, sitemaps, robots.txt, llms.txt

On a site host. With Module.Seo active for the tenant, Site forwards all of them to it. Without Seo, only a plain `sitemap.xml` (with numbered `sitemap-{n}.xml` parts) and `robots.txt` exist, and the rest is `404`.

| File | Path |
| --- | --- |
| Sitemap and its parts | `/sitemap.xml`, `/sitemap-*.xml` |
| Feeds of a language | `/en/feed.xml`, `/en/atom.xml` |
| Feeds of a section | `/en/politics/feed.xml`, `/en/politics/atom.xml` |
| Feeds of a tag | `/en/tags/cairo-metro/feed.xml`, `/en/tags/cairo-metro/atom.xml` |
| Crawler files | `/robots.txt`, `/.well-known/tdmrep.json`, `/llms.txt` |

```bash
curl "https://news.example.com/sitemap.xml"
```

Without Module.Seo the answer is a standard sitemap of the addresses from [example 6](#6-all-published-posts-and-their-addresses):

```xml
<?xml version="1.0" encoding="utf-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" ...>
  <url>
    <loc>https://news.example.com/en/news/2026/12/14/k3v9q2</loc>
    ...
  </url>
</urlset>
```

## Search (Module.Search)

Module.Search indexes published posts per tenant. All three queries are `POST` with a JSON body and need the `search.query` permission.

### 14. Full-text and hybrid search

`POST /api/search/query`

| Field | Meaning |
| --- | --- |
| `text` | Required, 2 to 200 characters |
| `culture` | One language, such as `ar`; leave out for all, one hit per post |
| `kind` | A post kind, such as `post.news` |
| `categoryId` | A category id |
| `page`, `pageSize` | Defaults 1 and 20; only the first 10,000 results can be paged |
| `mode` | `bm25` for text only, or `hybrid` (the default when the index has vectors) |

```bash
curl -X POST "https://api.example.com/api/search/query" \
  -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" -H "Content-Type: application/json" \
  -d '{ "text": "metro line", "culture": "en", "kind": "post.news", "pageSize": 10 }'
```

```json
{
  "page": 1,
  "pageSize": 10,
  "total": 3,
  "items": [
    {
      "publicId": "k3v9q2",
      "postId": 42,
      "culture": "en",
      "kind": "post.news",
      "categoryId": "daily-12",
      "title": [ { "text": "City opens a new ", "marked": false }, { "text": "metro line", "marked": true } ],
      "snippet": [ { "text": "Trains run from Saturday.", "marked": false } ],
      "permalink": "/en/news/2026/12/14/k3v9q2",
      "publishedAt": "2026-12-14T10:05:00+00:00",
      "score": 7.42
    }
  ],
  "mode": "bm25"
}
```

`title` and `snippet` are runs of text with the matched words marked. Results are ordered by relevance; there is no sort field.

### 15. Posts like a post

`POST /api/search/related`

Name the post by `publicId` or `postId`. `take` is 1 to 20, default 5. `culture` and `mode` are optional.

```bash
curl -X POST "https://api.example.com/api/search/related" \
  -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" -H "Content-Type: application/json" \
  -d '{ "publicId": "k3v9q2", "culture": "en", "take": 3 }'
```

The response is an array of the same hit objects as in example 14. `404` when the post is not in the index.

### 16. Passages close to a text

`POST /api/search/similar-text`

| Field | Range, default |
| --- | --- |
| `text` | 20 to 4000 characters |
| `culture` | Guessed from the text when left out |
| `maxPassages`, `maxPosts` | 1 to 10, default 5 |
| `maxPassageChars` | 100 to 1000, default 600 |
| `maxTotalChars` | 200 to 8000, default 4000 |
| `excludePublicId`, `mode` | A post to leave out; `bm25` or `hybrid` |

```bash
curl -X POST "https://api.example.com/api/search/similar-text" \
  -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" -H "Content-Type: application/json" \
  -d '{ "text": "The transport ministry announced a new underground line today.", "maxPosts": 2 }'
```

```json
{
  "mode": "hybrid",
  "culture": "en",
  "passages": [
    { "publicId": "k3v9q2", "postId": 42, "culture": "en", "title": "City opens a new metro line",
      "permalink": "/en/news/2026/12/14/k3v9q2", "ordinal": 2, "text": "The line has twelve stations...", "score": 0.031 }
  ],
  "posts": [
    { "publicId": "k3v9q2", "postId": 42, "culture": "en", "kind": "post.news", "title": "City opens a new metro line",
      "permalink": "/en/news/2026/12/14/k3v9q2", "publishedAt": "2026-12-14T10:05:00+00:00", "score": 0.032 }
  ]
}
```

## Signed-in reads from Content

These see working copies. Every one needs a signed-in caller in a tenant, and Content checks what that caller may see.

### 17. Working posts by view

`GET /api/content/posts?view=`

`view` is one of `Mine` (default: posts you own), `Queue` (submitted or accepted, where you hold `content.accept` or `content.assign`), `Review` (in review and assigned to you) or `Desk` (approved, scheduled or awaiting desk re-approval, where you hold `content.publish`). There is no paging parameter. `/api/content/articles` and `/api/content/works` are undocumented compatibility aliases of `/api/content/posts`.

```bash
curl -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" \
  "https://api.example.com/api/content/posts?view=Review"
```

```json
[
  {
    "id": 43,
    "postKind": "post.article",
    "pressId": "daily",
    "categoryId": "daily-12",
    "title": "What the new line means for commuters",
    "ownerId": "user-17",
    "state": "InReview",
    "version": 6,
    "acceptedAt": "2026-12-14T07:10:00+00:00",
    "acceptedShiftId": null,
    "assigneeId": "user-23",
    "submittedAt": "2026-12-14T06:55:00+00:00",
    "scheduledFor": null,
    "transferredFromShift": null,
    "updatedAt": "2026-12-14T09:40:00+00:00",
    "unitId": null
  }
]
```

### 18. One working post

`GET /api/content/posts/{id}` (`id` is the numeric post id).

```bash
curl -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" \
  "https://api.example.com/api/content/posts/43"
```

```json
{
  "id": 43,
  "postKind": "post.article",
  "pressId": "daily",
  "categoryId": "daily-12",
  "title": "What the new line means for commuters",
  "body": "",
  "ownerId": "user-17",
  "state": "InReview",
  "version": 6,
  "publicId": "m2x7c5",
  "permalink": "/api/content/public/m2x7c5",
  "schemaId": "post.article",
  "schemaVersion": 2,
  "document": { "schemaId": "post.article", "schemaVersion": 2, "content": {}, "style": {}, "children": [] },
  "translations": [],
  "contents": [],
  "slugs": { "en": "new-line-commuters" },
  "urlPrefix": "articles",
  "canonicalPath": null,
  "categories": ["daily-12"],
  "history": [
    { "at": "2026-12-14T06:55:00+00:00", "actor": "user-17", "action": "submit", "state": "Submitted", "detail": null }
  ],
  "actions": { "approve": true, "publish": false, "editValues": true }
}
```

This is a subset of `PostDetail`. Related signed-in reads on the same post: `/revisions`, `/diff?from=&to=` and `/tree?side=`.

### 19. Preview of a working post

`GET /api/content/posts/{id}/render`

Same `display`, `device` and `culture` as example 9, plus `displays=draft` to render with display drafts (for callers who may edit the post, otherwise 403). Never cached, never indexed. A post you may not see is `404`.

```bash
curl -i -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" \
  "https://api.example.com/api/content/posts/43/render?device=mobile"
```

```http
HTTP/1.1 200 OK
Content-Type: text/html; charset=utf-8
Cache-Control: private, no-store
X-Robots-Tag: noindex
X-Content-Displays: published
```

### 20. Kinds, categories, presses

| Route | Returns |
| --- | --- |
| `GET /api/content/kinds` | The post kinds (published DynamicFields root post fields): `key`, `title`, `urlPrefix`, `schemaType`, `version`, `urlPattern`, ... |
| `GET /api/content/categories?pressId=daily` | Categories of one press, or of all: `id`, `pressId`, `name`, `nameEn`, `nameAr`, `termId` |
| `GET /api/content/presses` | Presses: `id`, `name` |

```bash
curl -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" \
  "https://api.example.com/api/content/categories?pressId=daily"
```

```json
[
  { "id": "daily-12", "pressId": "daily", "name": "Politics", "nameEn": "Politics", "nameAr": "سياسة", "termId": 12 }
]
```

### 21. Shared contents

`GET /api/content/contents` lists the contents (the blocks of work that posts are composed from) the caller may see, newest change first.

Parameters: `sectionId`, `stage`, `assigneeId`, `fieldKey`, `unitId`, `archived` (default `false`), `skip` (default 0), `take` (default 50, maximum 200). `GET /api/content/contents/{id}` returns one with its values.

```bash
curl -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" \
  "https://api.example.com/api/content/contents?stage=accepted&take=20"
```

```json
[
  {
    "id": "3a7c1d2e-0000-0000-0000-000000000001",
    "nodeId": "n1",
    "fieldKey": "block.paragraph",
    "fieldVersion": 1,
    "postKind": "post.article",
    "pressId": "daily",
    "categoryId": "daily-12",
    "sectionId": null,
    "assigneeId": "user-23",
    "createdBy": "user-17",
    "stage": "accepted",
    "revision": 4,
    "acceptedRevision": 4,
    "version": 9,
    "updatedAt": "2026-12-14T09:40:00+00:00",
    "archived": false,
    "unitId": null,
    "title": "Opening paragraph",
    "dueAt": null,
    "lock": null
  }
]
```

### 22. Lookups

The platform serves Content's lookup `posts` for pickers and autocompletes. It needs a signed-in user and no permission. Search and query list **live** posts only, newest first; resolving keys also answers posts that were published once and are not live any more.

| Request | Meaning |
| --- | --- |
| `GET /api/content/lookups/posts?q=&skip=&take=` | Search on headline and public id |
| `GET /api/content/lookups/posts/keys?keys=12,40` | Texts of saved post ids |
| `POST /api/content/lookups/posts/query` | Search with filters on `Kind`, `CategoryId`, `Language`, `PublishedAt` |

```bash
curl -X POST "https://api.example.com/api/content/lookups/posts/query" \
  -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" -H "Content-Type: application/json" \
  -d '{
        "q": "metro",
        "filters": [ { "field": "PublishedAt", "op": "between", "values": ["2026-12-01", "2026-12-15"] } ],
        "take": 10,
        "includeTotal": true
      }'
```

```json
{
  "items": [
    {
      "key": "42",
      "text": "City opens a new metro line",
      "extra": { "PublicId": "k3v9q2", "PublishedAt": "2026-12-14T10:05:00.0000000+00:00", "Live": "true" }
    }
  ],
  "hasMore": false,
  "total": 1
}
```

`content.categories` and `content.presses` are lookups too, at `/api/content/lookups/categories` and `/api/content/lookups/presses`.

## Changes and events

### 23. The tenant event feed

`GET /api/content/events?after=&take=`

Needs `content.events` for the whole tenant (made for workflow services). `after` is the last event id you handled (default 0), `take` is 1 to 500 (default 100). Oldest first; the newest few seconds are held back (`Content:EventDelay`).

```bash
curl -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" \
  "https://api.example.com/api/content/events?after=1500&take=50"
```

```json
{
  "events": [
    {
      "id": 1501,
      "type": "post.state-changed",
      "postId": 43,
      "contentId": null,
      "version": 7,
      "revision": null,
      "stage": null,
      "postState": "Approved",
      "by": "user-23",
      "at": "2026-12-14T11:02:00+00:00",
      "detail": null
    }
  ],
  "last": 1501,
  "more": false
}
```

Poll again with `after` set to `last`.

### 24. One post's event feed

`GET /api/content/posts/{id}/events?after=&take=`

The same shape, for one post and the contents it uses, for a caller who may see the post (otherwise `404`). Content also sends a nudge on the live topic `content:post:{id}` (message type `post.changed`, payload `eventId`, `type`, `contentId`) when the feed has a new row.

```bash
curl -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" \
  "https://api.example.com/api/content/posts/43/events?after=0"
```

### 25. Integration events

Content publishes events through the platform's outbox. The ones that matter for published posts:

| Type | When | Data record |
| --- | --- | --- |
| `content.post-published.v1` | A post that had no live version has one now | `PostPublication` |
| `content.post-updated.v1` | The live version changed (republished, translations, filing, withdrawn file) | `PostPublication` |
| `content.post-unpublished.v1` | The live version was taken down | `PostUnpublished` |

The records are in the NuGet package `soft.square.net.Content.Contracts`. A module lists the types in its manifest's `Subscriptions` and registers a handler, as Module.Site does:

```csharp
// Registration
services.AddIntegrationHandler<PostWentLiveHandler>(ContentEventTypes.PostPublished);

// Handler
public sealed class PostWentLiveHandler : IIntegrationEventHandler
{
    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var post = envelope.DataAs<PostPublication>();
        // post.PublicId, post.Permalink, post.Addresses, post.Languages ...
        return Task.CompletedTask;
    }
}
```

The event data as JSON:

```json
{
  "postId": 42,
  "publicId": "k3v9q2",
  "version": 9,
  "change": "published",
  "postKind": "post.news",
  "title": "City opens a new metro line",
  "pressId": "daily",
  "primaryCategoryId": "daily-12",
  "categories": ["daily-12"],
  "unitId": null,
  "unitPath": null,
  "publicPath": "/api/content/public/k3v9q2",
  "permalink": "/news/2026/12/14/k3v9q2",
  "urlPrefix": "news",
  "addresses": [ { "culture": null, "path": "/news/2026/12/14/k3v9q2" } ],
  "redirectsFrom": [],
  "languages": ["ar"],
  "ownerId": "user-17",
  "writerIds": ["user-17"],
  "publishedAt": "2026-12-14T10:05:00+00:00",
  "updatedAt": "2026-12-14T10:05:00+00:00",
  "by": "user-23"
}
```

`ownerId`, `writerIds` and `by` are user ids and must not reach readers. The event carries no text of the post: read it with example 7.

## In-process C#

### 26. In-process C#: ISiteSource

Inside Module.Site, all reads of published posts go through `ISiteSource` (`UseCases/Sources/ISiteSource.cs`), registered scoped as `CachingSiteSource` over `ContentSiteSource`. It is for code in Module.Site; it is not a contract other modules can inject.

| Method | Returns |
| --- | --- |
| `ResolveAsync(path, culture, ct)` | `SiteResolution`: `Status` (`Found`, `Moved`, `Gone`, `NotFound`), `PublicId`, `Location`, `Culture`, `Post` |
| `GetPostAsync(publicId, culture, ct)` | `SitePost?` |
| `GetViewAsync(publicId, culture, view, ct)` | `SiteDesignPage?`: `Html`, `PerView` |
| `GetFormatAsync(publicId, culture, format, ct)` | `string?` (HTML) |
| `ListPublishedAsync(page, pageSize, ct)` | `SiteListPage`: `Total`, `Items` |
| `ListAsync(query, ct)` | `SiteList?`: `Language`, `Page`, `PageSize`, `Total`, `Subject`, `Items`, `Pages`. `SiteListKind` is `All`, `Term`, `Concept`, `Author` or `PostKind` |
| `ListKindsAsync(ct)` | The post kinds with a list page: `SitePostKind` (`Key`, `UrlPrefix`, `Names`) |

```csharp
public sealed class LatestPolitics(ISiteSource source)
{
    public async Task<IReadOnlyList<string>> TitlesAsync(CancellationToken ct)
    {
        var list = await source.ListAsync(
            new SiteListQuery("en", SiteListKind.Term, "politics", Page: 1, PageSize: 5), ct);
        return list is null ? [] : [.. list.Items.Select(i => i.Title)]; // null: no such term
    }
}
```

Every method throws `SiteSourceException` when the source cannot answer. Do not treat that as "not found".

### 27. C# from another module or service

`Content.Contracts` holds events, work-item types and the live topic only. There is **no in-process query interface** for reading posts from another module; modules such as Site, Search and Readers call Content's HTTP API through the gateway. The same in a few lines:

```csharp
var http = new HttpClient { BaseAddress = new Uri("https://api.example.com/") };
http.DefaultRequestHeaders.Add("X-Tenant", "acme");

using var response = await http.GetAsync("api/content/public/k3v9q2?culture=ar", ct);
if (response.StatusCode == HttpStatusCode.NotFound) return null;
response.EnsureSuccessStatusCode();
var post = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
var title = post.GetProperty("title").GetString();
```

## Readers

### 28. Readers public API

The Readers service is a separate, cacheable read model for apps and public frontends. Module.Readers exports published posts to it. The tenant is chosen by the site host: the request's host, or the `X-Readers-Site` header. (Server-to-server calls can use `X-Tenant` together with the shared secret in `X-Readers-Key`.)

| Route | Parameters | Returns |
| --- | --- | --- |
| `GET /v1/resolve` | `path`, `culture` | `{ publicId, culture }`; 301 for an old address, 410 for a removed one |
| `GET /v1/posts/{publicId}` | `culture` | The post as JSON (`ReaderDocument`) |
| `GET /v1/posts/{publicId}/html` | `culture` | The rendered HTML view |
| `GET /v1/posts/{publicId}/amp` | `culture` | The AMP view |
| `GET /v1/posts/{publicId}/blocks` | `culture` | The body as structured blocks for native apps |
| `GET /v1/posts/{publicId}/related` | `culture`, `take` (default 6, max 20) | `{ items: [card] }` |
| `GET /v1/home` | `culture`, `cursor`, `take` (default 20, max 50) | `{ items: [card], next }` |
| `GET /v1/sections/{id}/posts` | same | same |
| `GET /v1/topics/{conceptId}/posts` | same; `conceptId` is a number | same |
| `GET /v1/authors/{id}/posts` | same | same |
| `GET /v1/categories/{id}/posts` | same | same |
| `GET /v1/sections` | `culture` | `{ items: [{ id, name, posts, latestAt, inNavigation }] }` |
| `GET /v1/site` | `culture` | Name, cultures, branding, navigation |
| `POST /v1/search` | Body: `q`, `culture`, `scope` (`all`, `current`, `archive`), `section`, `kind`, `year`, `topic`, `take`, `cursor` | `query`, `culture`, `total`, `fuzzy`, `items`, `next`, `topics`, `facets`; 503 when search is off |
| `GET /v1/search/suggest` | `q`, `culture` | `{ topics, posts }` |
| `GET /v1/sitemap.xml`, `GET /v1/news-sitemap.xml` | | XML |
| `GET /v1/live/missed` | `after`, `culture`, `take`, `follow` (repeatable) | Messages missed since `after`; the live channel itself is SignalR at `/hubs/readers` |

Lists are newest first and use a **cursor**: pass `next` back as `cursor`; `next` is `null` on the last page.

```bash
curl -H "X-Readers-Site: news.example.com" \
  "https://readers.example.com/v1/sections/daily-12/posts?culture=en&take=2"
```

```json
{
  "items": [
    {
      "publicId": "k3v9q2",
      "title": "City opens a new metro line",
      "summary": "Trains run from Saturday.",
      "permalink": "/en/news/2026/12/14/k3v9q2",
      "leadMedia": { "id": "8a1f", "url": "https://media.example.com/8a1f", "alt": "A train at the platform", "width": 1600, "height": 900, "role": "lead", "sizes": null },
      "publishedAt": "2026-12-14T10:05:00+00:00",
      "section": { "id": "daily-12", "name": "Politics" },
      "kind": "post.news",
      "readingMinutes": 3,
      "archived": false
    }
  ],
  "next": "NjM4..."
}
```

One post (`ReaderDocument`):

```bash
curl -H "X-Readers-Site: news.example.com" \
  "https://readers.example.com/v1/posts/k3v9q2?culture=en"
```

```json
{
  "publicId": "k3v9q2",
  "postId": 42,
  "culture": "en",
  "version": 1797242700000,
  "kind": "post.news",
  "permalink": "/en/news/2026/12/14/k3v9q2",
  "slug": "k3v9q2",
  "prefix": "news/2026/12/14",
  "title": "City opens a new metro line",
  "summary": "Trains run from Saturday.",
  "publishedAt": "2026-12-14T10:05:00+00:00",
  "updatedAt": "2026-12-14T10:05:00+00:00",
  "languages": ["en", "ar"],
  "section": { "id": "daily-12", "name": "Politics" },
  "categories": [ { "id": "daily-12", "name": "Politics", "primary": true } ],
  "keywords": [ { "conceptId": 9, "label": "Cairo Metro" } ],
  "authors": [ { "id": "a1", "name": "Staff writer" } ],
  "media": [],
  "document": { "schemaId": "post.news", "content": {}, "children": [] },
  "seo": { "description": "Trains run from Saturday.", "canonical": null, "jsonLd": null },
  "redirectsFrom": [],
  "archived": false,
  "archivedAt": null,
  "readingMinutes": 3
}
```

Module.Site does not read posts from Readers today. `ISiteSource` is shaped so that such an implementation can be added later.

### 29. Export state (Module.Readers)

Module.Readers is the on-premises side that sends posts to the Readers service. Its API tells you what was sent; it is not a way to read post text.

| Route | Permission |
| --- | --- |
| `GET /api/readers/status` | `readers.read` |
| `GET /api/readers/posts?filter=&page=&pageSize=` (`filter`: `All`, `Published`, `Removed`, `Pending`, `Failing`; default page size 25) | `readers.read` |
| `GET /api/readers/posts/{postId}` | `readers.read` |

```bash
curl -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" \
  "https://api.example.com/api/readers/posts?filter=Published&pageSize=1"
```

```json
{
  "items": [
    {
      "postId": 42,
      "publicId": "k3v9q2",
      "status": "Published",
      "title": "City opens a new metro line",
      "permalink": "/en/news/2026/12/14/k3v9q2",
      "cultures": ["ar", "en"],
      "lastExportedAt": "2026-12-14T10:06:12+00:00",
      "pending": false,
      "resync": false,
      "attempts": 0,
      "nextAttemptAt": null,
      "lastError": null,
      "warnings": null
    }
  ],
  "total": 3120,
  "page": 1,
  "pageSize": 1
}
```

## From the browser

### 30. Client-side JavaScript

For a public web frontend, call the **Readers API**: it sends CORS headers for the tenant's own site hosts (over https), allows `GET` and `HEAD`, and exposes `ETag` and `Location`.

```js
const url = new URL('https://readers.example.com/v1/home');
url.searchParams.set('culture', 'en');
url.searchParams.set('take', '10');

const response = await fetch(url, {
  headers: { 'X-Readers-Site': 'news.example.com' },
});
if (!response.ok) throw new Error(`Readers answered ${response.status}`);

const { items, next } = await response.json();
for (const post of items) console.log(post.title, post.permalink);
```

Content's `/api/content/public/...` routes can be fetched the same way from a page that is **same-origin with the gateway**, or from one your deployment has allowed with CORS; Content adds no CORS policy of its own. A site host does not expose them: there, `/api/content/...` goes to Module.Site as a page address. The pages Module.Site draws itself also send a Content-Security-Policy that blocks `fetch` on undesigned post pages unless the policy is changed (see the [design guide](/site-module/design-guide/)).

## What does not exist

Checked in the source of Content, Site, Search, Readers, Module.Readers, Seo and Content Designer:

- **No GraphQL** endpoint.
- **No OData** endpoint, and no `$filter` or `$orderby` anywhere.
- **No gRPC** service for posts.
- **No free-form filtering or sorting on Content's public API.** No sort parameter and no date range; the only narrowing is by section, tag, [author or post kind](#authors-and-post-kinds). Date, kind, category and language filters exist in the signed-in [lookup](#22-lookups); kind and category in [Search](#14-full-text-and-hybrid-search); author lists also in [Readers](#28-readers-public-api).
- **No "get by slug only" route.** A slug needs its prefix: see [example 8](#8-a-post-by-address-slug).
- **No JSON on the site host.** Module.Site's post and list routes return HTML.
- **No search page on the site.** Search is an API of Module.Search (permission needed) or of Readers (public).
- **No in-process Content query contract** for other modules.
