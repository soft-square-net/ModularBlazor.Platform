---
title: الواجهة العامة
description: كل مسارات خادم الإعلانات تحت /api/ads، وإعدادات الصفحة وكتلة prebid فيها، وتقرير التحليلات، والأجوبة التي تتلقاها صفحة بلا إعلانات.
sidebar:
  order: 9
---

كل المسارات تحت `/api/ads`. يأتي المستأجر من اسم المضيف أو من الترويسة `X-Tenant`. مستند OpenAPI للوحدة هو
`src/openapi/ads.json` في مستودعها؛ ويولد منه العميل (`ModularBlazor.Modules.Ads.Server.Client`)، ويعرضه المضيف
العامل في Scalar.

## المسارات

### العامة (دون هوية)

| المسار | يفعل |
| --- | --- |
| `GET /public/page?post=&section=&lang=&tags=&placed=` | إعدادات صفحة عامة واحدة. `Cache-Control: public, max-age=60` |
| `GET /public/ads.txt` | `text/plain`: سطر Google من معرف ناشر AdSense، ثم الأسطر الإضافية، دون تكرار |
| `GET /public/floors` | بيانات Prebid Floors (المخطط 2) لشريحة المشاهد، من ترويسة الدولة. `max-age=300` و`Vary` على تلك الترويسة (G2) |
| `GET /public/currency.json` | ملف `conversionRateFile` لـPrebid: أساسه الدولار، وخريطة `conversions` (G2) |
| `POST /public/analytics` | نتائج مزاد مشاهدة مختارة في العينة؛ `204` (G2) |
| `POST /public/house` | أي مواضع الصفحة تملؤها حملة موقع: `sponsor` أو `house` أو `bid` (وقد يحمل `bid` للموقع). `private, no-store`. من 1 إلى 20 موضعا، و8 كيلوبايت (G3) |
| `GET /public/media/{creativeId}` | صورة مادة مقبولة لحملة جارية (G3) |
| `POST /public/house-events` | أعداد `shown` و`click` و`won` و`lost` لمواد الموقع؛ 204؛ 20 حدثا و4 كيلوبايت على الأكثر (G3) |
| `GET /public/plan?section=&lang=&post=&duration=&device=&page=` | خطة إعلانات فيديو؛ 204 دون إعلانات (G4) |
| `POST /public/video-events` | تقرير مشغل الفيديو؛ لا تعد إلا مرات ظهور إعلاناتنا ونقراتها (G4) |

النداءات المعلمة G3 وG4 موصوفة في [حملات الموقع](/ar/ads-server/house-campaigns/) و[إعلانات الفيديو](/ar/ads-server/video-ads/).

### بعد تسجيل الدخول

| المسار | الصلاحية | يفعل |
| --- | --- | --- |
| `GET /settings` | `ads.settings` | الإعدادات الحالية وإصدارها |
| `PUT /settings` | `ads.settings` | حفظ إصدار جديد: `{ basedOn, settings, comment }`. و409 إن حفظ أحد بعد `basedOn` |
| `GET /settings/starter` | `ads.settings` | الإعدادات المبدئية، للبدء منها أو العودة إليها |
| `GET /settings/versions?page=&pageSize=` | `ads.settings` | من غير الإعدادات ومتى |
| `GET /settings/versions/{version}` | `ads.settings` | إصدار محفوظ واحد |
| `GET /placement/slot-types` | `ads.place` أو `ads.settings` | أنواع المواضع التي يمكن للتصميم وضعها، وحدود الوضع |
| `GET /ads-off?search=&page=&pageSize=` | `ads.posts` | المنشورات المعروضة بلا إعلانات |
| `PUT /ads-off/{publicId}` | `ads.posts` | عرض منشور بلا إعلانات، مع سبب اختياري |
| `DELETE /ads-off/{publicId}` | `ads.posts` | إعادة الإعلانات للمنشور؛ `204` |
| `GET /gam/status` | `ads.settings` | المزامنة: هل ضبط المفتاح، والشبكة، وآخر تشغيل |
| `POST /gam/sync?dryRun=true\|false` | `ads.settings` | مزامنة الحدود الدنيا مع قواعد التسعير الموحد في GAM. `dryRun` افتراضيه `true` ويكتفي بالتقرير. و503 دون مفتاح حساب الخدمة |
| `GET /prebid/line-items` | `ads.settings` | بنود GAM التي تحتاجها شرائح الأسعار (والصفقات)، خطة. لا ينشأ شيء (G2) |
| `GET /prebid/measurement?days=14` | `ads.reports` | العروض والفوز وانتهاء المهلة لكل شريحة ومزايد، وحد أدنى مقترح لكل شريحة (G2) |
| `GET /advertisers` و`POST /advertisers` و`PUT /advertisers/{id}` | `ads.campaigns` (القراءة أيضا `ads.approve`) | معلنو الموقع (G3) |
| `GET /campaigns` و`GET /campaigns/options` و`GET /campaigns/{id}` و`POST /campaigns` و`PUT /campaigns/{id}` | `ads.campaigns` (القراءة أيضا `ads.approve`) | حملات الموقع (G3) |
| `POST /campaigns/{id}/creatives` و`PUT /creatives/{id}` | `ads.campaigns` | مواد الإعلان. التغيير يعيد المادة المقبولة إلى مسودة |
| `POST /creatives/{id}/approve` و`POST /creatives/{id}/reject` | `ads.approve` | مراجعة مادة إعلان |
| `GET /campaigns/{id}/report?from=&to=&format=csv` | `ads.campaigns` أو `ads.approve` | لكل يوم ومادة: الظهور والنقرات والفوز والخسارة والقيمة المسلمة (G3c) |
| `GET /changes?kind=&entityId=` | `ads.campaigns` أو `ads.approve` | سجل المعلنين والحملات ومواد الإعلان |

### الداخلية

| المسار | يفعل |
| --- | --- |
| `GET /internal/pbs/stored?request-ids=[…]&imp-ids=[…]` | جالب الطلبات المخزنة لخادم Prebid (مصفوفات JSON): طلب لكل حساب وimp لكل نوع موضع. يحتاج سر المضيف `Modules:Settings:ads:Ads:Pbs:Token` في `X-Pbs-Token` أو `?token=`؛ ومن دون السر: 404 |

## إعدادات الصفحة

`GET /api/ads/public/page` لصفحة بإعلانات:

```json
{
  "enabled": true,
  "gpt": { "networkCode": "1234567", "lazy": { "fetchMarginPercent": 200, "renderMarginPercent": 100 } },
  "cmp": { "kind": "google", "publisherId": "ca-pub-1234567890123456" },
  "label": { "ar": "إعلان", "en": "Advertisement" },
  "targeting": { "section": "sports", "lang": "ar", "post": "abc123" },
  "slots": [
    { "id": "top-banner", "type": "top-banner", "adUnit": "/1234567/sports/top",
      "sizes": [ { "minWidth": 0, "sizes": [[320, 50], [320, 100]] },
                 { "minWidth": 768, "sizes": [[728, 90], [970, 90], [970, 250]] } ],
      "reserve": { "mobile": 100, "desktop": 250 } },
    { "id": "in-article-1", "type": "in-article", "adUnit": "/1234567/sports/in-article", "sizes": [ … ], "reserve": { … }, "after": 4 },
    { "id": "mobile-anchor", "type": "mobile-anchor", "adUnit": "/1234567/sports/anchor", "sizes": [ … ], "reserve": { … }, "closable": true }
  ]
}
```

- ترقم مواضع داخل المقال `in-article-1` و`-2`…؛ و`after` الفقرة التي يليها كل منها.
- مفتاح القسم في `adUnit` و`targeting` هو `section` المرسل، أو `general` إن لم يرسل. و`lang` افتراضيه `ar`.

### المواضع التي وضعها التصميم (`placed=`)

يمكن لتصميم المنشور أن يحوي كتل مواضع إعلانية. يكرر Module.Site كل كتلة بصيغة `placed={code}@{place}`، مع `~{after}`
اختياريا:

```
GET /api/ads/public/page?post=abc123&section=sports&lang=ar&placed=top-banner@ad-slot-3&placed=in-article@ad-slot-5~4
```

- `code` رمز نوع الموضع و`place` معرف الكتلة الذي يصبح `id` للموضع (كلاهما من `[A-Za-z0-9_-]` وحتى 40)؛ و`after` من 1 إلى
  50 ولا يهم إلا لمواضع داخل المقال. 12 قيمة على الأكثر؛ والزيادة أو القيمة الخاطئة جوابها 400.
- تسرد المواضع المقبولة مع `"placed": true`. **يغلب التصميم لكل نوع:** لا تضاف مواضع قاعدة القسم من نوع وضعه التصميم. ولا
  يأتي `rail` و`between` من قاعدة أبدا.
- الموضع الذي لا تعرضه الصفحة يرد في `rejected: [{ place, reason }]` (لا يوجد الحقل إلا إذا أرسل `placed`):
  `unknown-slot` أو `limit` أو `duplicate` أو `kind-limit` أو `in-article-max`.
- وتبقى أجوبة «بلا إعلانات» أدناه سارية.

يجيب `GET /api/ads/placement/slot-types` بـ`{ slotTypes: [{ code, kind, adUnit, sizes, reserve, placeable, ampSizes? }],
policy: { maxPerPage, kinds } }`.

### كتلة `prebid` (G2)

مع تشغيل المزايدة المسبقة تحمل الإعدادات أيضا:

```json
"prebid": {
  "enabled": true, "timeoutMs": 800, "pbsTimeoutMs": 550, "failsafeMs": 3000,
  "pbsUrl": "https://pbs.example.com", "accountId": "ads", "currency": "USD",
  "priceGranularity": { "buckets": [ { "max": 3, "increment": 0.01 }, { "max": 8, "increment": 0.05 }, { "max": 20, "increment": 0.5 } ] },
  "floors": { "url": "/_ads/floors", "currencyUrl": "/_ads/currency.json" },
  "bidders": [ { "code": "rubicon", "mode": "server", "params": { "top-banner": { … } } } ],
  "analytics": { "url": "/_ads/analytics", "sample": 10 },
  "ortb2": { … },
  "deals": { "enforceFloor": false, "items": [ { "bidder": "rubicon", "dealId": "D-1", "slotTypes": ["top-banner"] } ] },
  "userIds": [ { "name": "sharedid", "params": {} } ]
}
```

لا يسرد إلا المزايدون المفعلون. تبدأ العناوين بـ`/` وهي على أصل الموقع نفسه؛ ويمررها Module.Site (انظر
[Site وMudTail](/ar/ads-server/site-integration/#المسارات-التي-يمررها-site)). **أضيف في G2.5:** `ortb2` (فقط مع
تشغيل الإشارات السياقية) و`deals` و`userIds`.

## صفحة بلا إعلانات

يجيب مسار الصفحة **بمشكلة 404** يبدأ تفصيلها بـ`No ads: `. الأسباب:

| السبب | العلة |
| --- | --- |
| off | **اعرض الإعلانات على المواقع العامة** مغلق |
| not configured | لا رمز شبكة GAM |
| post off | المنشور في **منشورات بلا إعلانات** |
| section off | قاعدة القسم **بلا إعلانات**، أو لا قاعدة تنطبق |
| no slots | لا تسمي قاعدة القسم نوع موضع موجودا |

أما 404 **عادي** أو 401 (بلا جسم مشكلة) فيعني أن الوحدة غير مثبتة أو غير مفعلة للمستأجر. ويعامل Site كل هذه الحالات
على أنها «بلا إعلانات» ويقدم الصفحة دون تغيير.

## تقرير التحليلات (G2)

`POST /api/ads/public/analytics` بنوع `application/json`، و40 حدثا و8 كيلوبايت على الأكثر:

```json
{ "sample": 10, "events": [
  { "bidder": "rubicon", "slotType": "top-banner", "size": "728x90", "outcome": "won", "cpm": 1.25 },
  { "bidder": "ix", "slotType": "top-banner", "size": "728x90", "outcome": "lost", "cpm": 0.9, "reason": "lost-google" }
] }
```

| الحقل | القيم |
| --- | --- |
| `outcome` | `bid` و`won` و`timeout` و`nobid` و`belowfloor` و`lost` (G2.5) |
| `cpm` | بالدولار، أو `null` |
| `reason` (G2.5) | `floor` و`timeout` و`lost-google` و`lost-other`؛ ويتخطى غيرها |
| `dealId` (G2.5) | معرف صفقة العرض نفسه إن كان له |

يضيف الخادم شريحة المشاهد بنفسه، ويصنف السعر في شريحة، ويضرب الأعداد في `sample`. ويتخطى المزايدين وأنواع المواضع
والمقاسات المجهولة.
