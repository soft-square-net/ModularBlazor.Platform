---
title: استخدام المنشورات والاستعلام عنها
description: "كل طرق قراءة المنشورات في ModularBlazor: REST في Content، مسارات الموقع العامة، البحث، Readers، القوائم المرجعية، الاحداث و C#، بمثال لكل منها."
sidebar:
  order: 6
---

المنشورات ملك **Module.Content**. لا يملك Module.Site اي منشورات: هو يقرأ API المجهول في Content ويحول الاجابات الى صفحات ويب. هذه الصفحة تسرد طرق القراءة الموجودة في المصدر اليوم، بمثال لكل طريقة.

انظر ايضا: [نظرة عامة](/ar/site-module/)، [كيف يعمل](/ar/site-module/how-it-works/)، [الفئات](/ar/site-module/classes/)، [استخدام الوحدة](/ar/site-module/using/)، [دليل التصميم](/ar/site-module/design-guide/).

:::note
كل الطلبات والاجابات في هذه الصفحة **مبنية من الكود المصدري** (المسارات و DTOs وافتراضات التسلسل). **لم تشغل على خادم حي**. المعرفات والنطاقات والعناوين والتواريخ مختلقة، والاجابات الطويلة مختصرة. اسماء خصائص JSON هي صيغة camelCase لسجلات C#.
:::

## اريد ان... استخدم هذا

| اريد ان... | استخدم هذا | المصادقة |
| --- | --- | --- |
| اسرد احدث المنشورات بلغة | [`GET /api/content/public/lists/{language}`](#1-احدث-المنشورات-بلغة) | مجهول |
| اسرد منشورات قسم | [`GET /api/content/public/lists/{language}/terms/{term}`](#2-منشورات-قسم) | مجهول |
| اسرد منشورات وسم | [`GET /api/content/public/lists/{language}/concepts/{concept}`](#3-منشورات-وسم) | مجهول |
| اسرد منشورات مؤلف | [`GET /api/content/public/lists/{language}/authors/{author}`](#المؤلفون-وانواع-المنشورات) | مجهول |
| اسرد منشورات نوع واحد | [`GET /api/content/public/lists/{language}?kind={key}`](#المؤلفون-وانواع-المنشورات) | مجهول |
| احصل على عناصر القائمة بطاقات HTML جاهزة | [`?display=card`](#4-عناصر-القائمة-بطاقات-html) | مجهول |
| احصل على منشور واحد كبطاقة قائمة | [`?post={publicId}`](#5-منشور-واحد-كعنصر-قائمة) | مجهول |
| امر على كل المنشورات وعناوينها | [`GET /api/content/public`](#6-كل-المنشورات-وعناوينها) | مجهول |
| اجلب منشورا بمعرفه العام | [`GET /api/content/public/{publicId}`](#7-منشور-بالمعرف-العام) | مجهول |
| اجد المنشور عند رابط او slug | [`GET /api/content/public/resolve`](#8-منشور-بالعنوان-slug) | مجهول |
| احصل على منشور مرسوم HTML | [`GET /api/content/public/{publicId}/render`](#9-منشور-مرسوم-html) | مجهول |
| احصل على الصفحة المصممة او صفحة AMP | [`GET /api/contentdesigner/render/{publicId}`](#10-الصفحة-المصممة-وصفحة-amp) | مجهول |
| احصل على منشورات ذات صلة لصفحة | [`GET /api/seo/related`](#11-منشورات-ذات-صلة-moduleseo) | مجهول |
| اعرض المنشورات للقراء على الويب | [مسارات الموقع العامة](#12-مسارات-الموقع-العامة) | مجهول |
| اقرأ الخلاصات او خرائط الموقع | [ملفات الزحف](#13-الخلاصات-وخرائط-الموقع-و-robotstxt-و-llmstxt) | مجهول |
| ابحث في المنشورات بالنص (لوحة التحكم) | [`POST /api/search/query`](#14-بحث-نصي-وهجين) | `search.query` |
| اجد منشورات تشبه منشورا | [`POST /api/search/related`](#15-منشورات-تشبه-منشورا) | `search.query` |
| اجد فقرات تشبه مسودة | [`POST /api/search/similar-text`](#16-فقرات-قريبة-من-نص) | `search.query` |
| اسرد منشوراتي او مراجعاتي او الديسك | [`GET /api/content/posts?view=`](#17-منشورات-العمل-حسب-العرض) | مسجل الدخول |
| اقرأ منشورا بمسودته وتاريخه | [`GET /api/content/posts/{id}`](#18-منشور-عمل-واحد) | مسجل الدخول |
| اعاين منشورا غير منشور | [`GET /api/content/posts/{id}/render`](#19-معاينة-منشور-عمل) | مسجل الدخول |
| اسرد الانواع والتصنيفات والاصدارات | [`/kinds` و `/categories` و `/presses`](#20-الانواع-والتصنيفات-والاصدارات) | مسجل الدخول |
| اسرد المحتويات المشتركة التي تتكون منها المنشورات | [`GET /api/content/contents`](#21-المحتويات-المشتركة) | مسجل الدخول |
| املأ منتقي منشورات او اكمالا تلقائيا | [`/api/content/lookups/posts`](#22-القوائم-المرجعية-lookups) | مسجل الدخول |
| استطلع ما تغير في المستأجر | [`GET /api/content/events`](#23-خلاصة-احداث-المستأجر) | `content.events` |
| استطلع ما تغير في منشور واحد | [`GET /api/content/posts/{id}/events`](#24-خلاصة-احداث-منشور-واحد) | مسجل الدخول |
| اتفاعل عند نشر منشور | [احداث التكامل](#25-احداث-التكامل) | اشتراك وحدة |
| اقرأ المنشورات داخل Module.Site بـ C# | [`ISiteSource`](#26-c-داخل-العملية-isitesource) | داخل العملية |
| اقرأ المنشورات من وحدة اخرى بـ C# | [HTTP عبر البوابة](#27-c-من-وحدة-او-خدمة-اخرى) | مجهول للمنشور |
| اخدم التطبيقات والواجهات العامة بكثافة | [API Readers](#28-api-العام-لـ-readers) | مجهول، حسب نطاق الموقع |
| ارى ما صدر الى Readers | [`GET /api/readers/posts`](#29-حالة-التصدير-modulereaders) | `readers.read` |
| احمل المنشورات من JavaScript في المتصفح | [fetch من العميل](#30-javascript-في-المتصفح) | مجهول |

## اصطلاحات الامثلة

- `https://api.example.com` هي **بوابة** المنصة. `https://news.example.com` **نطاق موقع**. `https://readers.example.com` **خدمة Readers**.
- المستأجر يعرف من اسم النطاق او من ترويسة `X-Tenant`. الامثلة تستخدم `X-Tenant: acme`.
- على نطاق الموقع تزيل البوابة `X-Tenant` القادم من العميل وترسل كل شيء الى Module.Site، لذلك استدعاءات `/api/...` ادناه تذهب الى البوابة لا الى نطاق الموقع.
- `$TOKEN` رمز وصول لمستخدم او عميل خدمة في المنصة.
- اخطاء Content مستندات مشكلة (`application/problem+json`).

## قراءات عامة من Content

هذه تعيد **البيانات المنشورة فقط**: اللقطة الثابتة التي يراها القراء، وليست مسودة ابدا.

### 1. احدث المنشورات بلغة

`GET /api/content/public/lists/{language}`

| المعامل | المعنى |
| --- | --- |
| `language` (في المسار) | مجلد اللغة: `ar` او `en` او `en-gb` |
| `page` | من 1. الافتراضي 1 |
| `pageSize` | من 1 الى 100. الافتراضي 20 |
| `display` و `heading` و `device` | انظر [المثال 4](#4-عناصر-القائمة-بطاقات-html) |
| `post` | انظر [المثال 5](#5-منشور-واحد-كعنصر-قائمة) |

الترتيب ثابت: الاحدث اولا، حسب يوم اول ظهور لكل منشور. لا يوجد معامل ترتيب.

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

لغة غير صحيحة الصيغة، او `page` اقل من 1، او `pageSize` خارج 1 الى 100 خطأ تحقق.

### 2. منشورات قسم

`GET /api/content/public/lists/{language}/terms/{term}`

`term` **معرف او slug** مصطلح في Taxonomies. نفس `page` و `pageSize` و `display` و `heading` و `device`. يعيد `404` اذا لم يوجد المصطلح، و `503` اذا تعذر سؤال Taxonomies.

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/lists/en/terms/politics?pageSize=10"
```

الاجابة نفس السابقة، مع ملء `term`:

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

### 3. منشورات وسم

`GET /api/content/public/lists/{language}/concepts/{concept}`

`concept` **معرف او slug** مفهوم في Keywords. يعيد `404` اذا لم يوجد، و `503` اذا تعذر سؤال Keywords.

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

### المؤلفون وانواع المنشورات

`GET /api/content/public/lists/{language}/authors/{author}` يسرد منشورات مؤلف منشور، الاحدث اولا، مع ملء `author`. و
`{author}` عنوان المؤلف او احد اسمائه، و`404` ان لم يوجد. وياخذ `page` و`pageSize` و`display` و`heading` و`device` كبقية القوائم.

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

سجلات المؤلفين نفسها في `GET /api/content/public/authors/{language}` (الكل) و
`GET /api/content/public/authors/{language}/{slug}` (مصفوفة فيها واحد، و`404` لغير المنشور او المجهول). لكل سجل `slug` و
`language` و`name` و`bio` و`photoUrl` و`links`.

على مسار كل المنشورات يضيق `?kind={key}` القائمة الى نوع واحد. و`GET /api/content/public/kinds` يسرد الانواع التي لها صفحة قائمة.

```bash
curl -H "X-Tenant: acme" "https://api.example.com/api/content/public/kinds"
curl -H "X-Tenant: acme" "https://api.example.com/api/content/public/lists/en?kind=post.recipe"
```

```json
[ { "key": "post.recipe", "urlPrefix": "recipes", "names": { "en": "Recipes", "ar": "وصفات" } } ]
```

### 4. عناصر القائمة بطاقات HTML

اضف `display` الى اي من مسارات القوائم الثلاثة فيملأ `html` في كل عنصر بالمنشور مرسوما بعرض القائمة ذاك من DynamicFields.

| المعامل | المعنى |
| --- | --- |
| `display` | `card` او `teaser` او `list-item` او مفتاح عرض قائمة للمستأجر |
| `heading` | مستوى عنوان كل عنصر، من 2 الى 6. الافتراضي 2 |
| `device` | `default` او `mobile` او `tablet` او `desktop` او `amp` |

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

`amp` يكون `true` فقط عندما `device=amp` و AMP مفعل عند المستأجر.

### 5. منشور واحد كعنصر قائمة

`GET /api/content/public/lists/{language}?post={publicId}`

تحتوي القائمة حينها ذلك المنشور وحده اذا كان منشورا بهذه اللغة، وتكون فارغة اذا لم يكن. `post` مقبول في مسار كل المنشورات فقط.

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/lists/en?post=k3v9q2&display=teaser"
```

```json
{ "language": "en", "page": 1, "pageSize": 20, "total": 1, "display": "teaser",
  "items": [ { "publicId": "k3v9q2", "title": "City opens a new metro line", "html": "<article>...</article>" } ] }
```

### 6. كل المنشورات وعناوينها

`GET /api/content/public`

استعلام خريطة الموقع: المنشورات المنشورة التي لها عنوان، الاقدم اولا، بترتيب ثابت.

| المعامل | المعنى |
| --- | --- |
| `page` | من 1. الافتراضي 1 |
| `pageSize` | من 1 الى 500. الافتراضي 100 |
| `prefix` | المنشورات تحت بادئة الرابط هذه فقط، مثل `news` |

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

### 7. منشور بالمعرف العام

`GET /api/content/public/{publicId}`

`culture` (اختياري، مثلا `ar-EG`) يطبق الترجمات المنشورة لتلك الثقافة وابائها؛ ما لم يترجم يأتي من نص المنشور نفسه. `legacy-{id}` مقبول كمعرف عام للمنشورات القديمة.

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

يملأ `concepts` و `linking` عندما امكنت قراءة Keywords وسياسة روابط الكلمات في Module.Seo.

### 8. منشور بالعنوان (slug)

`GET /api/content/public/resolve`

لا يوجد مسار "اجلب بال slug وحده". يبحث عن ال slug مع ما قبله في الرابط.

| المعامل | المعنى |
| --- | --- |
| `prefix` (مطلوب) | كل ما قبل الجزء الاخير: `en/news` او `en/news/2026/12/14` |
| `slug` (مطلوب) | الجزء الاخير: slug او معرف عام |
| `culture` | لغة اخرى مطلوبة غير التي في المسار |

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/resolve?prefix=en/articles&slug=metro-line-opens"
```

الاجابة `200` بواحدة من ثلاث قيم لـ `status`.

موجود (`post` بنفس شكل المثال 7):

```json
{
  "status": "found",
  "publicId": "k3v9q2",
  "location": null,
  "post": { "id": 42, "publicId": "k3v9q2", "title": "City opens a new metro line" },
  "language": "en"
}
```

منقول (حول القارئ الى `location`):

```json
{ "status": "moved", "publicId": "k3v9q2", "location": "/en/articles/new-metro-line", "post": null, "language": "en" }
```

زال (كان منشورا هنا ولم يعد):

```json
{ "status": "gone", "publicId": "k3v9q2", "location": null, "post": null, "language": null }
```

`404` اذا لم يكن لأي منشور هذا العنوان قط، او كان المنشور غير منشور بهذه اللغة. المطابقة حرفية، بما فيها حالة الاحرف.

### 9. منشور مرسوم HTML

`GET /api/content/public/{publicId}/render`

| المعامل | المعنى |
| --- | --- |
| `display` | مفتاح عرض صفحة. الافتراضي `full`؛ الصيغ الجاهزة `full-visual` و `full-skim` و `full-long-read` و `full-listen` |
| `device` | `default` او `mobile` او `tablet` او `desktop` او `amp` |
| `culture` | وسم لغة مثل `ar` او `en-GB` |

```bash
curl -H "X-Tenant: acme" \
  "https://api.example.com/api/content/public/k3v9q2/render?display=full-skim&culture=en"
```

الاجابة ليست JSON. هي مستند HTML كامل مع `Content-Type: text/html; charset=utf-8` وترويسة `Content-Language`:

```html
<!doctype html>
<html lang="en" dir="ltr">
<head>...</head>
<body>...</body>
</html>
```

عرض ليس عند نوع المنشور يعطي `404`. و `503` اذا تعذر سؤال DynamicFields ولا توجد صفحة مخزنة.

## قراءات عامة من وحدات اخرى

### 10. الصفحة المصممة وصفحة AMP

`GET /api/contentdesigner/render/{publicId}` و `GET /api/contentdesigner/render/{publicId}/amp`

مجهول. `culture` في الاثنين؛ وفي مسار الويب ايضا `view` (`mobile` او `tablet` او `desktop`) و `ads=none` (بلا اماكن الاعلان في التصميم).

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

`X-Design-Outputs` هي `responsive`، او العروض التي تختلف صفحتها، مثل `mobile,desktop`. `404` اذا لم يكن للمنشور تصميم منشور.

### 11. منشورات ذات صلة (Module.Seo)

`GET /api/seo/related`

مجهول. المنشورات المثبتة اولا، ثم المنشورات المنشورة التي تشترك مع الصفحة في المفاهيم.

| المعامل | المعنى |
| --- | --- |
| `post` | المنشور الذي الصفحة له (يستبعد من الاجابة) |
| `concept` | معرف مفهوم؛ يتكرر |
| `pinned` و `hidden` | منشورات توضع اولا، او لا تظهر ابدا؛ يتكرران |
| `section` و `limit` و `culture` | القسم، العدد، اللغة |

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

## مسارات الموقع العامة

### 12. مسارات الموقع العامة

على نطاق الموقع يجيب Module.Site طلبات `GET` و `HEAD`، بلا هوية، بصفحات HTML (داخل المنصة هذا مسار واحد `/api/site/web/{**path}`). هذه المسارات لا تعيد JSON.

| الاستعلام | الطلب |
| --- | --- |
| رئيسية لغة | `GET /en/` (والمسار `/` يجيب 301 الى اللغة الافتراضية) |
| الرئيسية، الصفحة 2 | `GET /en/?page=2` (و `?page=1` يجيب 301 الى `/en/`) |
| قسم | `GET /en/politics` (معرف المصطلح يجيب 301 الى ال slug) |
| وسم | `GET /en/tags/cairo-metro` (البادئة `/tags` تأتي من Module.Seo) |
| مؤلف | `GET /en/authors/mona-adel` (اسم اخر للمؤلف يجيب 301) |
| نوع منشور | `GET /en/recipes` (بادئة النوع، ويلزم ان تكون له صفحة قائمة) |
| منشور | `GET /en/articles/metro-line-opens` |
| منشور بلغة اخرى | `GET /en/articles/metro-line-opens?lang=ar` يجيب 301 الى العنوان العربي |
| منشور بصيغة قراءة | `GET /en/articles/metro-line-opens?format=full-skim` (`noindex`؛ `204` اذا لم يكن للنوع هذا العرض؛ `404` اذا كان الموقع لا يسمح بالمفتاح؛ `format=full` يجيب 301) |
| صفحة AMP | `GET /amp/en/articles/metro-line-opens` (301 الى المنشور ما دام AMP مغلقا) |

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

اجابات اخرى: `301` للمنشورات المنقولة، `410` للمنشورات المسحوبة، `404` لعنوان مجهول او صفحة بعد الاخيرة، `503` مع `Retry-After: 30` عندما لا يجيب Content او Content Designer. لا يوجد في Module.Site مسار لصفحة نتائج بحث ولا ارشيف بالتاريخ.

### 13. الخلاصات وخرائط الموقع و robots.txt و llms.txt

على نطاق الموقع. اذا كان Module.Seo فعالا للمستأجر، يمررها Site كلها اليه. من دون Seo يوجد فقط `sitemap.xml` بسيط (باجزاء مرقمة `sitemap-{n}.xml`) و `robots.txt`، والباقي `404`.

| الملف | المسار |
| --- | --- |
| خريطة الموقع واجزاؤها | `/sitemap.xml` و `/sitemap-*.xml` |
| خلاصات لغة | `/en/feed.xml` و `/en/atom.xml` |
| خلاصات قسم | `/en/politics/feed.xml` و `/en/politics/atom.xml` |
| خلاصات وسم | `/en/tags/cairo-metro/feed.xml` و `/en/tags/cairo-metro/atom.xml` |
| ملفات الزواحف | `/robots.txt` و `/.well-known/tdmrep.json` و `/llms.txt` |

```bash
curl "https://news.example.com/sitemap.xml"
```

من دون Module.Seo الاجابة خريطة موقع قياسية بعناوين [المثال 6](#6-كل-المنشورات-وعناوينها):

```xml
<?xml version="1.0" encoding="utf-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" ...>
  <url>
    <loc>https://news.example.com/en/news/2026/12/14/k3v9q2</loc>
    ...
  </url>
</urlset>
```

## البحث (Module.Search)

Module.Search يفهرس المنشورات المنشورة لكل مستأجر. الاستعلامات الثلاثة `POST` بجسم JSON وتحتاج صلاحية `search.query`.

### 14. بحث نصي وهجين

`POST /api/search/query`

| الحقل | المعنى |
| --- | --- |
| `text` | مطلوب، من 2 الى 200 حرف |
| `culture` | لغة واحدة مثل `ar`؛ اتركه للكل، نتيجة واحدة لكل منشور |
| `kind` | نوع منشور، مثل `post.news` |
| `categoryId` | معرف تصنيف |
| `page` و `pageSize` | الافتراضي 1 و 20؛ يمكن التصفح في اول 10,000 نتيجة فقط |
| `mode` | `bm25` للنص وحده، او `hybrid` (الافتراضي عندما يكون في الفهرس متجهات) |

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

`title` و `snippet` اجزاء نص مع تعليم الكلمات المطابقة. النتائج مرتبة بالصلة؛ لا يوجد حقل ترتيب.

### 15. منشورات تشبه منشورا

`POST /api/search/related`

سم المنشور بـ `publicId` او `postId`. `take` من 1 الى 20، الافتراضي 5. `culture` و `mode` اختياريان.

```bash
curl -X POST "https://api.example.com/api/search/related" \
  -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" -H "Content-Type: application/json" \
  -d '{ "publicId": "k3v9q2", "culture": "en", "take": 3 }'
```

الاجابة مصفوفة من نفس كائنات النتائج في المثال 14. `404` اذا لم يكن المنشور في الفهرس.

### 16. فقرات قريبة من نص

`POST /api/search/similar-text`

| الحقل | المجال والافتراضي |
| --- | --- |
| `text` | من 20 الى 4000 حرف |
| `culture` | تخمن من النص اذا تركت |
| `maxPassages` و `maxPosts` | من 1 الى 10، الافتراضي 5 |
| `maxPassageChars` | من 100 الى 1000، الافتراضي 600 |
| `maxTotalChars` | من 200 الى 8000، الافتراضي 4000 |
| `excludePublicId` و `mode` | منشور يستبعد؛ `bm25` او `hybrid` |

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

## قراءات Content بعد تسجيل الدخول

هذه ترى نسخ العمل. كل منها يحتاج متصلا مسجل الدخول في مستأجر، و Content يفحص ما يجوز له ان يراه.

### 17. منشورات العمل حسب العرض

`GET /api/content/posts?view=`

`view` واحد من `Mine` (الافتراضي: المنشورات التي تملكها)، `Queue` (المرسلة او المقبولة، حيث تملك `content.accept` او `content.assign`)، `Review` (قيد المراجعة ومسندة اليك) او `Desk` (الموافق عليها او المجدولة او المنتظرة موافقة الديسك من جديد، حيث تملك `content.publish`). لا يوجد معامل ترقيم صفحات. `/api/content/articles` و `/api/content/works` اسماء بديلة غير موثقة للتوافق مع `/api/content/posts`.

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

### 18. منشور عمل واحد

`GET /api/content/posts/{id}` (`id` هو المعرف الرقمي للمنشور).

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

هذا جزء من `PostDetail`. قراءات اخرى لنفس المنشور بعد تسجيل الدخول: `/revisions` و `/diff?from=&to=` و `/tree?side=`.

### 19. معاينة منشور عمل

`GET /api/content/posts/{id}/render`

نفس `display` و `device` و `culture` كالمثال 9، ومعها `displays=draft` للرسم بمسودات العروض (لمن يجوز له تعديل المنشور، والا 403). لا تخزن ولا تفهرس. منشور لا يجوز لك رؤيته يعطي `404`.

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

### 20. الانواع والتصنيفات والاصدارات

| المسار | يعيد |
| --- | --- |
| `GET /api/content/kinds` | انواع المنشورات (حقول المنشور الجذرية المنشورة في DynamicFields): `key` و `title` و `urlPrefix` و `schemaType` و `version` و `urlPattern` وغيرها |
| `GET /api/content/categories?pressId=daily` | تصنيفات اصدار واحد او الكل: `id` و `pressId` و `name` و `nameEn` و `nameAr` و `termId` |
| `GET /api/content/presses` | الاصدارات: `id` و `name` |

```bash
curl -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" \
  "https://api.example.com/api/content/categories?pressId=daily"
```

```json
[
  { "id": "daily-12", "pressId": "daily", "name": "Politics", "nameEn": "Politics", "nameAr": "سياسة", "termId": 12 }
]
```

### 21. المحتويات المشتركة

`GET /api/content/contents` يسرد المحتويات (قطع العمل التي تتكون منها المنشورات) التي يجوز للمتصل رؤيتها، الاحدث تغييرا اولا.

المعاملات: `sectionId` و `stage` و `assigneeId` و `fieldKey` و `unitId` و `archived` (الافتراضي `false`) و `skip` (الافتراضي 0) و `take` (الافتراضي 50، الحد الاقصى 200). `GET /api/content/contents/{id}` يعيد محتوى واحدا بقيمه.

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

### 22. القوائم المرجعية (lookups)

تقدم المنصة قائمة Content المرجعية `posts` للمنتقيات والاكمال التلقائي. تحتاج مستخدما مسجل الدخول ولا تحتاج صلاحية. البحث والاستعلام يسردان المنشورات **الحية** فقط، الاحدث اولا؛ اما حل المفاتيح فيجيب ايضا عن منشورات نشرت مرة ولم تعد حية.

| الطلب | المعنى |
| --- | --- |
| `GET /api/content/lookups/posts?q=&skip=&take=` | بحث في العنوان والمعرف العام |
| `GET /api/content/lookups/posts/keys?keys=12,40` | نصوص معرفات منشورات محفوظة |
| `POST /api/content/lookups/posts/query` | بحث بفلاتر على `Kind` و `CategoryId` و `Language` و `PublishedAt` |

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

`content.categories` و `content.presses` قوائم مرجعية ايضا، على `/api/content/lookups/categories` و `/api/content/lookups/presses`.

## التغييرات والاحداث

### 23. خلاصة احداث المستأجر

`GET /api/content/events?after=&take=`

تحتاج `content.events` للمستأجر كله (صنعت لخدمات سير العمل). `after` معرف اخر حدث عالجته (الافتراضي 0)، و `take` من 1 الى 500 (الافتراضي 100). الاقدم اولا؛ وتحجز الثواني القليلة الاخيرة (`Content:EventDelay`).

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

استطلع مرة اخرى بجعل `after` يساوي `last`.

### 24. خلاصة احداث منشور واحد

`GET /api/content/posts/{id}/events?after=&take=`

نفس الشكل، لمنشور واحد والمحتويات التي يستخدمها، لمن يجوز له رؤية المنشور (والا `404`). يرسل Content ايضا تنبيها على الموضوع الحي `content:post:{id}` (نوع الرسالة `post.changed`، والحمولة `eventId` و `type` و `contentId`) عندما يصير في الخلاصة صف جديد.

```bash
curl -H "Authorization: Bearer $TOKEN" -H "X-Tenant: acme" \
  "https://api.example.com/api/content/posts/43/events?after=0"
```

### 25. احداث التكامل

ينشر Content الاحداث عبر outbox المنصة. ما يهم المنشورات المنشورة:

| النوع | متى | سجل البيانات |
| --- | --- | --- |
| `content.post-published.v1` | منشور لم تكن له نسخة حية صارت له واحدة | `PostPublication` |
| `content.post-updated.v1` | تغيرت النسخة الحية (اعادة نشر، ترجمات، تصنيف، ملف مسحوب) | `PostPublication` |
| `content.post-unpublished.v1` | سحبت النسخة الحية | `PostUnpublished` |

السجلات في حزمة NuGet `soft.square.net.Content.Contracts`. تذكر الوحدة الانواع في `Subscriptions` ببيانها وتسجل معالجا، كما يفعل Module.Site:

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

بيانات الحدث بصيغة JSON:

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

`ownerId` و `writerIds` و `by` معرفات مستخدمين ويجب الا تصل الى القراء. الحدث لا يحمل نص المنشور: اقرأه بالمثال 7.

## C# داخل العملية

### 26. C# داخل العملية: ISiteSource

داخل Module.Site تمر كل قراءات المنشورات المنشورة عبر `ISiteSource` (`UseCases/Sources/ISiteSource.cs`)، مسجلة scoped بصفتها `CachingSiteSource` فوق `ContentSiteSource`. هي لكود Module.Site؛ وليست عقدا تستطيع وحدات اخرى حقنه.

| الدالة | تعيد |
| --- | --- |
| `ResolveAsync(path, culture, ct)` | `SiteResolution`: `Status` (`Found` او `Moved` او `Gone` او `NotFound`) و `PublicId` و `Location` و `Culture` و `Post` |
| `GetPostAsync(publicId, culture, ct)` | `SitePost?` |
| `GetViewAsync(publicId, culture, view, ct)` | `SiteDesignPage?`: `Html` و `PerView` |
| `GetFormatAsync(publicId, culture, format, ct)` | `string?` (HTML) |
| `ListPublishedAsync(page, pageSize, ct)` | `SiteListPage`: `Total` و `Items` |
| `ListAsync(query, ct)` | `SiteList?`: `Language` و `Page` و `PageSize` و `Total` و `Subject` و `Items` و `Pages`. و`SiteListKind` هو `All` او `Term` او `Concept` او `Author` او `PostKind` |
| `ListKindsAsync(ct)` | انواع المنشورات ذات صفحات القوائم: `SitePostKind` (`Key` و`UrlPrefix` و`Names`) |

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

كل دالة ترمي `SiteSourceException` عندما لا يستطيع المصدر الاجابة. لا تعامل ذلك على انه "غير موجود".

### 27. C# من وحدة او خدمة اخرى

`Content.Contracts` فيها الاحداث وانواع عناصر العمل والموضوع الحي فقط. **لا توجد واجهة استعلام داخل العملية** لقراءة المنشورات من وحدة اخرى؛ وحدات مثل Site و Search و Readers تستدعي API الـ HTTP في Content عبر البوابة. الشيء نفسه في اسطر قليلة:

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

### 28. API العام لـ Readers

خدمة Readers نموذج قراءة منفصل وقابل للتخزين المؤقت للتطبيقات والواجهات العامة. Module.Readers يصدر المنشورات المنشورة اليها. يختار المستأجر بنطاق الموقع: نطاق الطلب، او ترويسة `X-Readers-Site`. (استدعاءات خادم لخادم تستطيع استخدام `X-Tenant` مع السر المشترك في `X-Readers-Key`.)

| المسار | المعاملات | يعيد |
| --- | --- | --- |
| `GET /v1/resolve` | `path` و `culture` | `{ publicId, culture }`؛ 301 لعنوان قديم، 410 لعنوان ازيل |
| `GET /v1/posts/{publicId}` | `culture` | المنشور بصيغة JSON (`ReaderDocument`) |
| `GET /v1/posts/{publicId}/html` | `culture` | العرض المرسوم HTML |
| `GET /v1/posts/{publicId}/amp` | `culture` | عرض AMP |
| `GET /v1/posts/{publicId}/blocks` | `culture` | النص كتلا منظمة للتطبيقات الاصلية |
| `GET /v1/posts/{publicId}/related` | `culture` و `take` (الافتراضي 6، الاقصى 20) | `{ items: [card] }` |
| `GET /v1/home` | `culture` و `cursor` و `take` (الافتراضي 20، الاقصى 50) | `{ items: [card], next }` |
| `GET /v1/sections/{id}/posts` | نفسها | نفسه |
| `GET /v1/topics/{conceptId}/posts` | نفسها؛ و `conceptId` رقم | نفسه |
| `GET /v1/authors/{id}/posts` | نفسها | نفسه |
| `GET /v1/categories/{id}/posts` | نفسها | نفسه |
| `GET /v1/sections` | `culture` | `{ items: [{ id, name, posts, latestAt, inNavigation }] }` |
| `GET /v1/site` | `culture` | الاسم، الثقافات، الهوية، التنقل |
| `POST /v1/search` | الجسم: `q` و `culture` و `scope` (`all` او `current` او `archive`) و `section` و `kind` و `year` و `topic` و `take` و `cursor` | `query` و `culture` و `total` و `fuzzy` و `items` و `next` و `topics` و `facets`؛ 503 اذا كان البحث مغلقا |
| `GET /v1/search/suggest` | `q` و `culture` | `{ topics, posts }` |
| `GET /v1/sitemap.xml` و `GET /v1/news-sitemap.xml` | | XML |
| `GET /v1/live/missed` | `after` و `culture` و `take` و `follow` (يتكرر) | الرسائل الفائتة منذ `after`؛ والقناة الحية نفسها SignalR على `/hubs/readers` |

القوائم من الاحدث وتستخدم **مؤشرا**: اعد `next` في `cursor`؛ و `next` يساوي `null` في الصفحة الاخيرة.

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

منشور واحد (`ReaderDocument`):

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

Module.Site لا يقرأ المنشورات من Readers اليوم. `ISiteSource` مصممة بحيث يمكن اضافة تنفيذ كهذا لاحقا.

### 29. حالة التصدير (Module.Readers)

Module.Readers هو الطرف المحلي الذي يرسل المنشورات الى خدمة Readers. API الخاص به يخبرك بما ارسل؛ وليس طريقة لقراءة نص المنشورات.

| المسار | الصلاحية |
| --- | --- |
| `GET /api/readers/status` | `readers.read` |
| `GET /api/readers/posts?filter=&page=&pageSize=` (`filter`: `All` او `Published` او `Removed` او `Pending` او `Failing`؛ حجم الصفحة الافتراضي 25) | `readers.read` |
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

## من المتصفح

### 30. JavaScript في المتصفح

لواجهة ويب عامة، استدع **API Readers**: يرسل ترويسات CORS لنطاقات مواقع المستأجر نفسه (عبر https)، ويسمح بـ `GET` و `HEAD`، ويكشف `ETag` و `Location`.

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

مسارات `/api/content/public/...` في Content تجلب بالطريقة نفسها من صفحة **لها اصل البوابة نفسه**، او من صفحة سمح لها نشرك بـ CORS؛ Content لا يضيف سياسة CORS من عنده. نطاق الموقع لا يكشفها: هناك يذهب `/api/content/...` الى Module.Site كعنوان صفحة. والصفحات التي يرسمها Module.Site بنفسه ترسل ايضا Content-Security-Policy يمنع `fetch` في صفحات المنشورات غير المصممة ما لم تغير السياسة (انظر [دليل التصميم](/ar/site-module/design-guide/)).

## ما لا يوجد

فحص في مصدر Content و Site و Search و Readers و Module.Readers و Seo و Content Designer:

- **لا يوجد GraphQL.**
- **لا يوجد OData**، ولا `$filter` ولا `$orderby` في اي مكان.
- **لا توجد خدمة gRPC** للمنشورات.
- **لا فلترة حرة ولا ترتيب في API العام لـ Content.** لا معامل ترتيب ولا مجال تاريخ، والتضييق بالقسم او الوسم او [المؤلف او نوع المنشور](#المؤلفون-وانواع-المنشورات) فقط. فلاتر التاريخ والنوع والتصنيف واللغة موجودة في [القائمة المرجعية](#22-القوائم-المرجعية-lookups) بعد تسجيل الدخول؛ النوع والتصنيف في [البحث](#14-بحث-نصي-وهجين)؛ وقوائم الكتاب ايضا في [Readers](#28-api-العام-لـ-readers).
- **لا يوجد مسار "اجلب بال slug فقط".** ال slug يحتاج بادئته: انظر [المثال 8](#8-منشور-بالعنوان-slug).
- **لا يوجد JSON على نطاق الموقع.** مسارات المنشورات والقوائم في Module.Site تعيد HTML.
- **لا توجد صفحة بحث في الموقع.** البحث API في Module.Search (بصلاحية) او في Readers (عام).
- **لا يوجد عقد استعلام Content داخل العملية** للوحدات الاخرى.
