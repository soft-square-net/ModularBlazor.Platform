---
title: Site وMudTail
description: كيف يضع Module.Site الإعلانات في صفحات المنشورات، وعلامات المواضع، وسياسة أمان المحتوى، والمسارات التي يمررها Site، وكيف تستخدم إضافة إعلانات MudTail في صفحات أخرى وفي Blazor.
sidebar:
  order: 8
---

لا يكتب خادم الإعلانات HTML أبدا. هو يجيب كل صفحة بـ**إعدادات صفحتها**، ويضع جزءان آخران الإعلانات:

- **Module.Site** يبني صفحات المنشورات العامة ويضيف الإعدادات وعناصر المواضع والإضافة؛
- **إضافة `ads` في MudTail** تقرأ الإعدادات في المتصفح، وتنتظر الموافقة، وتملأ المواضع بـGPT (وبـPrebid عند تشغيل
  المزايدة المسبقة).

## في صفحات منشورات Module.Site

لكل صفحة منشور (صفحة الويب، **لا صفحة AMP أبدا**) يسأل Site:

```
GET /api/ads/public/page?post={publicId}&section={termId}&lang={language}&tags={tag}&tags={tag}
```

دون هوية، والمستأجر في `X-Tenant`. `section` مصطلح تصنيف المنشور (يحذف إن لم يكن). و`tags` وسوم المنشور (**أضيفت في
G2.5**، انظر [الإشارات](/ar/ads-server/signals-and-deals/#ما-يصل-إلى-المزايدين)).

وحين يحمل الجواب إعلانات يضيف Site إلى الصفحة، بعد كل شيء:

1. في الرأس:
   - الإعدادات كتلة JSON خاملة، `<script type="application/json" id="mud-ads-config">`، مهربة فلا تنهيها أي قيمة؛
   - أداة الموافقة من Google (`https://fundingchoicesmessages.google.com/i/pub-…?ers=1`، غير متزامنة)، حين يكون `cmp`
     في الإعدادات `google` مع معرف ناشر؛
   - إضافة إعلانات MudTail، **نسخة الموقع**، سكربت وحدة (`Site:Ads:PluginUrl`).
2. مواضع فارغة، `<div class="mud-ad" data-mud="ad-slot" data-ad-id="{id}"></div>`:
   - `top-banner` بعد `<h1>` المقال (وفي الصفحات المصممة بعد مسار التنقل في بداية الجسم)؛
   - كل موضع `in-article` بعد فقرته رقم `after` من أول `<article>` في الصفحة (دون احتساب سطر التاريخ والملخص الخاصين
     بالموقع)، ولا يأتي بعد الفقرة الأخيرة أبدا؛
   - `mobile-anchor` قبل `</body>`.

   ولا تضاف أنواع المواضع الأخرى في صفحات Site، إلا حيث وضعها التصميم (أدناه).

**الإعلانات تفشل بأمان.** الصفحة بلا إعلانات (مشكلة 404 من خادم الإعلانات، أو `enabled: false`) لا تتغير. ومن دون
خادم الإعلانات (404 أو 401 عادي على مساره)، أو عند فشله، تقدم الصفحة كما هي تماما بلا إعلانات، ولا 503 أبدا. بعد
الفشل يستخدم آخر جواب للصفحة على هذه النسخة، ويسأل خادم الإعلانات من جديد بعد 10 ثوان. وتخزن الأجوبة مؤقتا كأجوبة
Content (`Site:CacheSeconds`).

### مواضع وضعها التصميم

الصفحة المصممة بكتل [مساحات الإعلانات](/ar/modules/content-designer/ad-slots/) تحمل علامات `cd-ad` فارغة. يرسل Site كلا
منها إلى خادم الإعلانات بصيغة `placed={code}@{place}`، ومعها `~{after}` لفقرة داخل المقال (12 على الأكثر، ويعد الأول من كل
موضع):

```
GET /api/ads/public/page?post=abc123&section=sports&lang=ar&placed=top-banner@ad-slot-3&placed=in-article@ad-slot-5~4
```

- الموضع المقبول (`"placed": true`) يحل محل علامته موضع `mud-ad` يحتفظ بسمات `data-mb-*` للتصميم ويحجز ارتفاعه. وموضع داخل
  المقال ذو الفقرة ينقل إلى فقرته، ولا تعد أسطر الملخص والكاتب والتاريخ في الصفحة المصممة.
- **التصميم يغلب في كل نوع**: لا تضاف مواضع القاعدة من نوع وضعه التصميم. و`rail` و`between` من التصميم وحده.
- يسرد خادم الإعلانات ما تركه في `rejected: [{ place, reason }]`: `unknown-slot` (لا نوع كهذا أو لا يوضع)، و`limit`
  (فوق حد المواضع الموضوعة)، و`duplicate`، و`kind-limit` (شريط علوي أو سفلي أو عمود ثان)، و`in-article-max`. ويسجلها Site
  ويحذف علاماتها.
- من دون أي إعلانات (مغلقة، أو خادم الإعلانات غائب أو فاشل) تحذف كل العلامات. ولا تمس صفحات AMP، والصفحة بلا علامات لا
  تتغير.

### إعدادات Site

| الإعداد | الافتراضي | المعنى |
| --- | --- | --- |
| `Site:Ads:Enabled` | `true` | `false`: لا تعرض صفحات منشورات أي مستأجر إعلانات أيا كان جواب خادم إعلاناته (ويبقى `/ads.txt` مقدما) |
| `Site:Ads:PluginUrl` | `/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.ads.site.js` | نسخة الموقع. مسار على الموقع فقط (تسمح السياسة بـ`'self'`) |
| `Site:Ads:ForwardHeaders` | `CF-IPCountry` و`CloudFront-Viewer-Country` و`X-Vercel-IP-Country` و`X-Country-Code` و`X-Geo-Country` | ترويسات الطلب التي تمرر مع نداءات المزايدة المسبقة (دولة المشاهد). ولا يمرر شيء آخر من الطلب |

### المسارات التي يمررها Site

تنادي سكربتات الصفحة **أصل الموقع نفسه**، فتبقى سياسة الصفحة وكوكيزها على مضيف واحد ويأتي المستأجر من اسم المضيف.
يمرر Site هذه إلى خادم إعلانات المستأجر مع `X-Tenant`، ويجيب بحالته وجسمه و`Cache-Control` و`Vary`:

| على الموقع | يذهب إلى |
| --- | --- |
| `GET /ads.txt` و`GET /app-ads.txt` | `GET /api/ads/public/ads.txt` (على كل مضيفي المستأجر، دون إعادة توجيه) |
| `GET /_ads/floors` | `GET /api/ads/public/floors` |
| `GET /_ads/currency.json` | `GET /api/ads/public/currency.json` |
| `POST /_ads/analytics` | `POST /api/ads/public/analytics` (8 كيلوبايت على الأكثر، وإلا 413) |
| `POST /_ads/house` | `POST /api/ads/public/house` (8 كيلوبايت على الأكثر، وإلا 413) ([حملات الموقع](/ar/ads-server/house-campaigns/)) |
| `GET /_ads/media/{id}` | `GET /api/ads/public/media/{id}` (صورة مادة موقع) |
| `POST /_ads/house-events` | `POST /api/ads/public/house-events` |
| `GET /_ads/plan` | `GET /api/ads/public/plan` (خطة إعلانات فيديو؛ ويمر 204) ([إعلانات الفيديو](/ar/ads-server/video-ads/)) |
| `POST /_ads/video-events` | `POST /api/ads/public/video-events` (32 كيلوبايت على الأكثر، وإلا 413) |

لا يمرر غير هذه المسارات. ولا ترسل كوكيز القارئ ولا ترويساته الأخرى، إلا ترويسات الدولة أعلاه. ومن دون خادم إعلانات،
أو مع `Site:Ads:Enabled` مغلقا: 404. وخادم إعلانات فاشل: 503.

### سياسة أمان المحتوى

ما دامت الإعلانات معروضة توسع سياسة القالب الافتراضي:

| التوجيه | يضيف |
| --- | --- |
| السكربتات والاتصالات | `'self'` (الإضافة)، و`securepubads.g.doubleclick.net` (GPT)، و`fundingchoicesmessages.google.com` (الموافقة)، و`*.doubleclick.net`، و`*.googlesyndication.com`، و`adservice.google.com` |
| الإطارات | `tpc.googlesyndication.com`، و`*.googlesyndication.com`، و`*.doubleclick.net`، وأداة الموافقة |
| الصور والوسائط | https |
| `connect-src` | أصل خادم Prebid الخاص بنا (`prebid.pbsUrl`) إن لم يكن https؛ ومنارة صيغ القراء إن وجدت |

ومن دون إعلانات لا تتغير السياسة. و**الصفحات المصممة** (ContentDesigner) لا تحمل سياسة من الموقع؛ فإن أضفت لها سياسة
فضمنها المصادر نفسها.

## إضافة إعلانات MudTail

نسختان بسلوك واحد:

| النسخة | الملف | لـ |
| --- | --- | --- |
| الموقع | `mudtail.ads.site.js` | الصفحات المبنية على الخادم بلا MudTail (Module.Site). نحو 6 كيلوبايت مضغوطة. تقرأ `#mud-ads-config` وتملأ كل `[data-mud~="ad-slot"]` |
| الإضافة | `mudtail.ads.js` (`import ads from 'mudtail/ads'`) | صفحات MudTail وتطبيقات Blazor |

ومع المزايدة المسبقة تحمل كلتاهما أيضا `mudtail.prebid.js`، بناء Prebid.js المخصص، من المجلد نفسه. يقدم UI.MudTail
الملفات الثلاثة من `js/plugins/`.

### في أي صفحة

```html
<div class="mud-ad" data-mud="ad-slot" data-ad-id="top-banner"></div>
<script type="application/json" id="mud-ads-config">{ …إعدادات الصفحة… }</script>
<script type="module" src="/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.ads.site.js"></script>
```

يسمي `data-ad-id` قيمة `id` لموضع في الإعدادات. وتقدم نسخة الموقع `window.mudAds`: `attach(el)` و`detach(el)`
و`configure(config)` و`config` و`slots()`، للمواضع المضافة لاحقا. تدخل أنماطها عبر ورقة أنماط مبنية، فلا تحتاج
`style-src` صارمة إلى `'unsafe-inline'` لها (ويبقى GPT وأداة الموافقة بحاجة إلى مصادرهما).

### في Blazor أو تطبيق MudTail

```csharp
await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.ads.js");
```

مرر الإعدادات في خيار `config` للإضافة، أو اتركها في `#mud-ads-config`، أو استدع `getPlugin('ads').configure(config)`.
تغيير مسار Blazor مشاهدة جديدة: إزالة عنصر الموضع تهدم موضع GPT، و`configure()` بإعدادات الصفحة الجديدة يضبط القيم
المفتاحية الجديدة.

### ما يفعله الموضع

- يحجز ارتفاعه قبل وصول الإعلان (لا تقفز الصفحة)؛
- يعنون «إعلان» / "Advertisement" (من `label` في الإعدادات)؛
- يحمل بكسل قرب منطقة العرض؛
- ينتظر موافقة القارئ عبر TCF؛ ولا تحجب الصفحة أبدا؛
- ينطوي حين لا يأتي إعلان؛
- `mobile-anchor`: ثابت أسفل الشاشة على الجوال فقط، لا يتجاوز 30% من الشاشة، مع زر إغلاق.
- حين تحمل إعدادات الصفحة كتلة `house` يسأل خادم الإعلانات مرة لكل مشاهدة أي المواضع تملؤها حملة موقع. وترسم مواضع `sponsor`
  و`house` بالإضافة دون GPT أو Prebid أو انتظار الموافقة ([حملات الموقع](/ar/ads-server/house-campaigns/))؛
- يتحدث وهو في مجال الرؤية حين تقول الإعدادات ذلك ([تحديث الإعلان](/ar/ads-server/ad-refresh/)).

تطلق المواضع أحداث DOM وتحمل `data-state`:

| الحدث | التفاصيل |
| --- | --- |
| `ad:auction` | مع Prebid: `status` (`bids` أو `failsafe` أو `error` أو `skipped`) و`ms` |
| `ad:requested` | طلب الموضع من GAM |
| `ad:rendered` | `size` |
| `ad:empty` | `reason`: `no-fill` أو `unavailable` |
| `ad:closed` | أغلق القارئ الشريط السفلي |

وقيمة `data-state` إحدى `loading` و`requested` و`rendered` و`empty` و`failed` و`off` و`closed`.

يعرض عرض MudTail (**Components ▸ Plugins ▸ Ads**) المواضع على شبكة GPT التجريبية العامة من Google (`/6355419/…`)،
من اليسار إلى اليمين ومن اليمين إلى اليسار.

## إعدادات الصفحة

الشكل الكامل في [الواجهة العامة](/ar/ads-server/api-reference/#إعدادات-الصفحة).
