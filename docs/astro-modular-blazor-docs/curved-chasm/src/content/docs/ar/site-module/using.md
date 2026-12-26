---
title: استخدام الوحدة
description: "كيف تثبت Module.Site وتضبطها: كل اعداد مع قيمته الافتراضية، والخدمات المطلوبة، والعناوين العامة، وخطوات المدير، وحل المشكلات."
sidebar:
  order: 4
---

## ما تحتاجه اولا

| المتطلب | السبب |
| --- | --- |
| المنصة، `1.0.0-preview.20` او احدث | تستخدم Site `IEnvironmentIndexing`. على مضيف لا يوفره يعد كل موقع **غير قابل للفهرسة** |
| Content، مفعلة للمستاجر | المنشورات والعناوين والقوائم. بدونها تجيب الصفحات 503 |
| بوابة تستطيع توجيه اسماء المضيفين الى الوحدة | تقدم Site كل شيء تحت `/api/site/web/` |
| قاعدة بيانات للمستاجر (PostgreSQL او SQL Server او MySQL او Oracle) | لجداول الوحدة الثلاثة. ملاحظات المستودع تقول ان PostgreSQL وحدها جربت حية |

اختياري، كل منها وحده: ContentDesigner (صفحات منشورات مصممة) وModule.Storage (الصور العامة في التصاميم) وModule.Seo وAds Server
ووحدة [Widgets](/ar/modules/widgets/) ووحدة [SiteTemplates](/ar/modules/site-templates/) وخدمة Audience وModule.Readers وخدمة Readers ووحدة Tournament (صفحات البطولات)
واي وحدة تقدم [صفحات عامة](#صفحات-الوحدات) (مثل Real Estate). وتحتاج صفحات
المؤلفين وانواع المنشورات الى Module.Content تقدم قوائم المؤلفين و`/api/content/public/kinds`.

## الصلاحيات

**لا توجد.** بيان الوحدة لا يعلن صلاحيات، وكل مساراتها مجهولة. لا يحتاج القراء حسابا ولا منحا. رفع الوحدة وتغيير اعداداتها من
اعمال مدير المنصة في صفحات المنصة نفسها.

هناك منح واحد خارج Site يهم الصفحات المصممة: عميل الخدمة في ContentDesigner يحتاج `dynamicfields.read` في كل مستاجر، والا لا
يستطيع ContentDesigner كتابة JSON-LD لصفحاته (من README الوحدة، ولم يتحقق منه في ContentDesigner).

## التثبيت والتفعيل

1. ابن الحل. استرجاع حزم المنصة يحتاج رمزا بصلاحية `read:packages` في متغير البيئة `GITHUB_PACKAGES_TOKEN`.

   ```bash
   dotnet build ModularBlazor.Module.Site.slnx -c Release
   ```

2. اضغط ناتج بناء `WebApi.Modules.Site.Web` (`bin/Release/net10.0`) في ملف zip.
3. ارفع الملف في صفحة **Host Modules** وفعل الوحدة. تعمل ترحيلات المستاجر لكل مستاجر وتنشئ المخطط `site`.
4. اضبط `Site:ApiBaseUrl` على عنوان البوابة. حتى ذلك الحين تجيب كل صفحة 503.
5. في صفحة **Tenants** اضف كل اسم مضيف للموقع الى **Hosts** لمستاجره.
6. اضف مسارات البوابة ادناه.
7. افتح `https://<site host>/`. المفترض ان يجيب 301 الى `/<language>/`.

للتطوير المحلي يمكن تحميل مجلد بناء الوحدة بالمفتاح `Modules:Local:site`.

### مسارات البوابة

| على مضيف الموقع | يرسل الى |
| --- | --- |
| `/_content/**` | WebApi دون تغيير (اوراق انماط الصفحات المصممة واضافة الاعلانات) |
| `/api/storage/public/**` و`/api/storage/links/**` | WebApi دون تغيير (الصور العامة) |
| كل ما عدا ذلك، `/{path}` | WebApi على `/api/site/web/{path}` مع ابقاء الاستعلام |

مثال YARP من README، في Aspire:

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
احذف `X-Tenant` القادم من العميل في مسارات الموقع، حتى يختار اسم المضيف وحده المستاجر. وابق ترتيب المسارات **اقل** من ترتيب
كل المسارات الاخرى، والا يفوز المسار العام في المنصة: تجيب الصفحات 401 ويصبح WebApi كله متاحا على اسم مضيف الموقع.
:::

## الاعدادات

كل المفاتيح في القسم `Site` من اعدادات الوحدة، وتضبط في صفحة Host Modules. المفاتيح التي امامها "نعم" في عمود البيان معلنة ايضا
اعدادات افتراضية في `SiteModule`، اما البقية فقيمتها الافتراضية في اصناف الخيارات فقط.

### عامة

| المفتاح | الافتراضي | في البيان | المعنى |
| --- | --- | --- | --- |
| `Site:ApiBaseUrl` | فارغ | نعم | **مطلوب.** عنوان `http(s)` مطلق للبوابة، يستخدم لاستدعاء Content وContentDesigner وSeo وAds Server وWidgets وSiteTemplates وAudience ووحدة Tournament واي وحدة لها [صفحات](#صفحات-الوحدات). وهو ايضا الاصل الوحيد الذي يجوز ان يتبع اليه تحويل من Ads Server (صورة اعلان ذاتي). لا يجوز ان يكون اسم مضيف موقع |
| `Site:PublicBaseUrl` | فارغ | نعم | العنوان المطلق للموقع ل sitemap البسيط و`robots.txt`، وللروابط المطلقة حين لا يسمي Seo مضيفا. يستبدل `{tenant}` بمعرف المستاجر. فارغ: مضيف الطلب ان كان من مضيفي المستاجر، والا اول مضيف للمستاجر. **يبقى منفذه** في الروابط على المضيف الرئيسي في Seo حين يكون المضيف نفسه، فاضبطه مع المنفذ في موقع يعمل على منفذ غير قياسي |
| `Site:DefaultCulture` | `en` | نعم | اللغة الافتراضية دون Seo (تقدم الى اول `Site:Languages` ان كانت منها)، ولغة صفحات الخطا حين لا يقول غيرها، وتلميح للغة منشور لا يسمي لغته |
| `Site:Languages` | `en,ar` | نعم | مجلدات اللغات، مفصولة بفواصل، لمستاجر بلا Module.Seo او لا يسمي ملف Seo له اي لغة |
| `Site:ListDisplay` | `card` | نعم | العرض الذي يرسم به Content عناصر القوائم، مثل `card` و`teaser` و`list-item` |
| `Site:ListPageSize` | `20` | نعم | المنشورات في صفحة الرئيسية او القسم او الوسم. تحصر بين 1 و100 |
| `Site:ReadersApiUrl` | فارغ | لا | عنوان خدمة Readers. ان ضبط، يجاب `/.well-known/assetlinks.json` و`/.well-known/apple-app-site-association` منها. فارغ: 404 |
| `Site:RequestTimeoutSeconds` | `10` | نعم | مهلة استدعاء واحد لمصدر. تحصر بين 1 و100. **تقرا عند تحميل الوحدة** |

### التخزين المؤقت

| المفتاح | الافتراضي | في البيان | المعنى |
| --- | --- | --- | --- |
| `Site:CacheSeconds` | `60` | نعم | اطول مدة يعاد فيها استخدام جواب مصدر من الذاكرة. `0` يوقف التخزين المؤقت |
| `Site:StampCheckSeconds` | `2` | نعم | كم مرة تعيد النسخة قراءة ختم المستاجر. `0`: مع كل طلب |
| `Site:CacheSizeMegabytes` | `64` | نعم | حد ذاكرة التخزين المؤقت في نسخة واحدة، لكل المستاجرين معا. **يقرا عند تحميل الوحدة** |
| `Site:BrowserCacheSeconds` | `0` | نعم | `max-age` للصفحات عند المتصفحات وشبكات CDN. عند `0` يتحققون في كل مرة. فوق ذلك قد يواصلون تقديم منشور مسحوب هذه المدة |

### اشكال القراءة

تطبق هذه على مستاجر لم ترسل Module.Readers اعدادات له، عدا عنوان المنارة فهو ياتي من هنا دائما.

| المفتاح | الافتراضي | في البيان | المعنى |
| --- | --- | --- | --- |
| `Site:Formats:Consent` | `contextual` | نعم | `off` او `contextual` او `personalized` او `measure`. القيمة المجهولة تعد `contextual` |
| `Site:Formats:Exploration` | `10` | نعم | نسبة مشاهدات القارئ الموافق التي يظهر فيها شكل اخر مسموح. تحصر بين 0 و50 |
| `Site:Formats:Allowed` | `full,full-visual,full-skim,full-long-read,full-listen` | نعم | مفاتيح الاشكال المسموحة، مفصولة بفواصل. شكل المفتاح `full` او `full-some-name`. 20 على الاكثر |
| `Site:Formats:BeaconUrl` | فارغ | نعم | عنوان `http(s)` مطلق يرسل اليه النمط `measure` اعداده المجهولة. فارغ: لا يرسل شيء ابدا |

الانماط: `off` لا يضيف سكربتا. `contextual` يختار من عرض الشاشة واللغة والمنشور، ولا يخزن ولا يرسل شيئا. `personalized` يسال
القارئ اولا ويحفظ ملفا في متصفحه بعد "موافق". `measure` مثله مع منارة مجهولة واحدة لكل مشاهدة، بالموافقة فقط.

### المربعات

| المفتاح | الافتراضي | في البيان | المعنى |
| --- | --- | --- | --- |
| `Site:Widgets:Enabled` | `true` | نعم | `false`: لا مربعات في صفحات اي مستاجر |

### قوالب الصفحات

| المفتاح | الافتراضي | في البيان | المعنى |
| --- | --- | --- | --- |
| `Site:Templates:Enabled` | `true` | نعم | `false`: تبقى كل صفحة على التخطيط المدمج، مهما قالت وحدة SiteTemplates |

### البطولات

| المفتاح | الافتراضي | في البيان | المعنى |
| --- | --- | --- | --- |
| `Site:Tournaments:Enabled` | `false` | لا | تقديم [صفحات البطولات](/ar/site-module/how-it-works/#البطولات). تحتاج وحدة Tournament |
| `Site:Tournaments:Prefix` | `tournaments` | لا | المجلد بعد اللغة |
| `Site:Tournaments:ReportPrefix` | `match-reports` | لا | بادئة عنوان نوع منشور تقرير المباراة. المنشور تحتها يعرض بطاقة بمباراته. فارغ: لا بطاقة |
| `Site:Tournaments:ArabicDigits` | `false` | لا | ارقام هندية عربية في الصفحات العربية |

### صفحات الوحدات

مدخل لكل وحدة تحت `Site:ModulePages:{key}`، وهي فارغة افتراضيا:

```json
"Site": { "ModulePages": { "realestate": { "Enabled": true, "Prefix": "properties", "Api": "api/realestate/public/pages",
  "Titles": { "ar": "العقارات", "en": "Properties" } } } }
```

| المفتاح | الافتراضي | المعنى |
| --- | --- | --- |
| `Enabled` | `false` | `false`: لا صفحات، والعناوين عادية |
| `Prefix` | فارغ | المجلد بعد اللغة: كلمة واحدة بحروف صغيرة. مطلوب |
| `Api` | فارغ | نقطة صفحات الوحدة، نسبة الى البوابة. مطلوب |
| `AcceptForms` | `false` | يسمح بـ `<form method="post">` داخل مجلد الوحدة نفسها، ويمرر الحقول المرسلة |
| `Titles` | فارغ | اسم القسم في التنقل حسب اللغة حين لا ترسل الوحدة اسما |

كيف تجيب الوحدة وما ترفضه Site في [كيف تعمل](/ar/site-module/how-it-works/#صفحات-الوحدات). نموذج الاستفسار في Real Estate
يستخدم `AcceptForms`.

### الاعلانات

| المفتاح | الافتراضي | في البيان | المعنى |
| --- | --- | --- | --- |
| `Site:Ads:Enabled` | `true` | لا | `false`: لا اعلانات في صفحات المنشورات وطلبات `/_ads/` تجيب 404. و`/ads.txt` و`/app-ads.txt` ما زالا يقدمان |
| `Site:Ads:PluginUrl` | `/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.ads.site.js` | لا | مسار اضافة الاعلانات من MudTail على مضيف الموقع نفسه. القيمة التي ليست مسار موقع تتجاهل ويستخدم الافتراضي |
| `Site:Ads:ForwardHeaders` | `CF-IPCountry` و`CloudFront-Viewer-Country` و`X-Vercel-IP-Country` و`X-Country-Code` و`X-Geo-Country` | لا | ترويسات الطلب التي تمرر الى Ads Server مع طلبات المزايدة في الراس. مصفوفة (`Site:Ads:ForwardHeaders:0` و`:1` ...). هل تحل قيمك محل الافتراضية ام تضاف اليها امر يقرره رابط الاعدادات في .NET ولم يتحقق منه |

### Audience (النشرة البريدية)

| المفتاح | الافتراضي | في البيان | المعنى |
| --- | --- | --- | --- |
| `Site:Audience:Enabled` | `false` | لا | يفعل صفحات النشرة وطلبات `/_audience/` الاربعة. يقول README ابقه مغلقا حتى يعتمد نص الموافقة |
| `Site:Audience:ClientIpHeader` | `X-Client-IP` | لا | الترويسة التي يرسل فيها عنوان القارئ الى خدمة Audience، لحدها لكل عميل. استخدم الاسم نفسه في `Audience:ClientIpHeader` عند الخدمة واحذفها من الطلبات الخارجية. فارغ: لا ترسل |
| `Site:Audience:PrivacyUrl` | فارغ | لا | رابط سياسة الخصوصية في نموذج الاشتراك: مسار موقع مثل `/privacy` او عنوان https. فارغ: لا رابط |
| `Site:Audience:Uid2OptOutUrl` | فارغ | لا | صفحة الانسحاب عند مشغل UID2، يربط اليها من صفحات الانسحاب. عنوان https. فارغ: لا رابط |

## العناوين العامة

كما يراها القارئ على اسم مضيف الموقع. كلها `GET` و`HEAD` ما لم يذكر غير ذلك.

| العنوان | الجواب |
| --- | --- |
| `/` | 301 الى `/{language}/` |
| `/{language}/` | الصفحة الرئيسية. `?page=2` وما بعده |
| `/{language}/{term-slug}` | صفحة قسم. `?page=2` وما بعده |
| `/{language}/tags/{slug}` | صفحة وسم. الجزء `/tags` هو `tagPrefix` من Seo |
| `/{language}/authors/{address}` | [صفحة مؤلف](/ar/site-module/how-it-works/#صفحات-المؤلفين-وانواع-المنشورات). `?page=2` وما بعده. 404 لمؤلف مجهول او غير منشور |
| `/{language}/{urlPrefix}` | صفحة نوع منشور، لنوع محتوى له صفحة قائمة. `?page=2` وما بعده. 404 بلا منشورات |
| `/{language}/{prefix}/{slug}` | منشور منشور. 301 ان انتقل، 410 ان سحب |
| `/{language}/{prefix}/{slug}?format={key}` | المنشور بشكل قراءة، `noindex`. 204 ان لم يكن للمنشور هذا العرض، 404 ان كان المفتاح غير مسموح |
| `/amp/{language}/{prefix}/{slug}` | صفحة AMP ما دام `amp` في Seo مفعلا، والا 301 الى المنشور |
| `/amp/{publicId}/{slug}` | صيغة AMP القديمة: 301 الى المنشور او صفحة AMP له |
| `/robots.txt` و`/sitemap.xml` و`/sitemap-{n}.xml` | ملفات Seo، او ملفات Site البسيطة دون Seo |
| `/.well-known/tdmrep.json` و`/llms.txt` | ملفات Seo، و404 دون Seo. يحتاج `/llms.txt` ايضا تفعيل `llmsTxt` في Seo |
| `/{language}/feed.xml` و`/{language}/atom.xml` ومثلهما تحت صفحة قسم او وسم | خلاصات Seo، و404 دون Seo |
| `/.well-known/assetlinks.json` و`/.well-known/apple-app-site-association` | من `Site:ReadersApiUrl`، والا 404 |
| `/ads.txt` و`/app-ads.txt` | من Ads Server، والا 404 |
| `/_ads/floors` و`/_ads/currency.json` و`/_ads/plan?section=&lang=&post=&duration=&device=&page=` | تمرر الى Ads Server (جواب الخطة `private, no-store`) |
| `POST /_ads/analytics` و`POST /_ads/house` و`POST /_ads/house-events` | تمرر الى Ads Server، والجسم 8 كيلوبايت على الاكثر |
| `POST /_ads/video-events` | يمرر الى Ads Server، والجسم 32 كيلوبايت على الاكثر |
| `/_ads/media/{id}` | صورة اعلان ذاتي من Ads Server. المعرف عدد صحيح من 1 فاكثر، ويتبع تحويل Ads Server الى البوابة على الخادم |
| `/{language}/tournaments` و`/{language}/tournaments/{id}` و`.../teams/{teamId}` و`.../matches/{number}` | [صفحات البطولات](/ar/site-module/how-it-works/#البطولات) مع `Site:Tournaments:Enabled` |
| `/{language}/{prefix}[/...]` و`POST` نموذج اليه | [صفحات وحدة](/ar/site-module/how-it-works/#صفحات-الوحدات) لكل مدخل `Site:ModulePages` |
| `/newsletter` و`/newsletter/confirm?token=` و`/newsletter/unsubscribe?token=` و`/newsletter/ad-id?token=` | صفحات النشرة، وايضا تحت مجلد لغة. 404 ما دام Audience مغلقا |
| `POST /_audience/subscribe` | يمرر الى خدمة Audience، والجسم 2 كيلوبايت على الاكثر |
| `GET /_audience/confirm?token=` و`POST /_audience/unsubscribe?token=` و`POST /_audience/withdraw-ad-id?token=` | تمرر الى خدمة Audience |
| `/site-formats.js` | سكربت اشكال القراءة |

## خطوات المدير

ليس ل Site صفحات ادارة خاصة بها. التغييرات اليومية تتم في مكان اخر:

| تريد ان | افعله في |
| --- | --- |
| تنشر منشورا او تنقله او تسحبه | Content. تتبعه Site عبر الاحداث خلال ثوان |
| تغير شكل منشور | ContentDesigner: انشر تصميما. انظر [دليل التصميم](/ar/site-module/design-guide/) |
| تغير اللغات او المضيفين او AMP او الفهرسة او التحويلات او الخلاصات او `llms.txt` | Module.Seo |
| تعطي مستاجرا نطاقا | صفحة Tenants، حقل **Hosts** |
| تفعل الاعلانات او تعدل `ads.txt` | [Ads Server](/ar/ads-server/) |
| تضيف مربعات في الشريط الجانبي او بعد المنشور | وحدة [Widgets](/ar/modules/widgets/) |
| تخطط الصفحة الرئيسية وصفحات الاقسام والوسوم | [SiteTemplates](/ar/modules/site-templates/) |
| تعطي نوع منشور صفحة خاصة | Module.Content، انواع المحتوى: فعل صفحة قائمة النوع |
| تعرض صفحات المؤلفين | Module.Content، المؤلفون: انشر المؤلف. واضبط `Content:Render:AuthorUrlTemplate` لتشير اسطر الكتاب اليها |
| تختار نمط اشكال القراءة لمستاجر | Module.Readers (Site settings ثم "Reader formats"، بحسب README) |
| تضبط التخزين المؤقت او حجم القوائم او المهل | صفحة Host Modules، الاعدادات اعلاه |

## حل المشكلات

**كل صفحة 503.** لم تحصل Site على جواب من مصدر مطلوب. سطر السجل هو `The site could not answer /{Path}` مع السبب. تحقق بالترتيب:
`Site:ApiBaseUrl` مضبوط على عنوان `http(s)` مطلق (الرسالة تقول ذلك ان لم يكن)، والبوابة متاحة من WebApi، وContent مفعلة للمستاجر
(404 عادية من مسار Content فشل، لا "لا منشورات")، و`Site:RequestTimeoutSeconds` كافية.

**المنشورات المصممة وحدها 503.** اجاب ContentDesigner بغير 200 او 404 او 401، او ارجع صفحة ليست HTML او فارغة، او تعذر الوصول
اليه. تتعمد Site هنا الا ترجع الى القالب الافتراضي.

**منشور يظهر دون تصميمه.** اجاب ContentDesigner ب 404 او 401: لا تصميم منشور للمنشور بتلك اللغة، او ContentDesigner غير مفعلة للمستاجر.

**الصفحات تجيب 401.** لم يصل الطلب الى مسارات الوحدة. تحقق من ترتيب مسارات البوابة (انظر التنبيه اعلاه).

**sitemap يجيب 404.** دون Seo، يحتاج sitemap البسيط عنوانا اساسيا (اضبط `Site:PublicBaseUrl` او اضف مضيفا للمستاجر) وموقعا قابلا للفهرسة.

**كل صفحة تقول "staging" او فيها `noindex`.** `IEnvironmentIndexing` في المضيف يقول ان البيئة غير قابلة للفهرسة (او المنصة اقدم من ان
تقول)، او `indexable` في Seo مغلق.

**تغيير لا يظهر.** حدث النشر يجدد الختم، وتلاحظه النسخ خلال `Site:StampCheckSeconds`. التغييرات التي لا حدث لها (اعدادات Seo، اعدادات
الاعلانات، حدث ضاع) تنتظر حتى `Site:CacheSeconds`. ولدى ContentDesigner ذاكرة رسم مؤقتة خاصة به. وان كان `Site:BrowserCacheSeconds`
فوق 0 تضيف المتصفحات وشبكات CDN تلك المدة.

**قسم او وسم يجيب 404.** لا منشورات منشورة له بتلك اللغة، او اسمه في العنوان `newsletter`: مسارات النشرة تطابق قبل صفحات القوائم حتى
وAudience مغلق.

**صفحة مؤلف او نوع منشور تجيب 404.** المؤلف غير منشور في مؤلفي Content، او ليس للنوع صفحة قائمة او منشورات بتلك اللغة،
او Content بلا مسار `kinds` بعد. وصفحة القسم او الوسم التي لها منشورات في العنوان نفسه تغلب صفحة النوع.

**القالب لا يظهر.** تحقق من `Site:Templates:Enabled`، ومن ان SiteTemplates مفعلة للمستاجر ولها قالب لذلك النوع (`home` او
`section` او `tag`). التحذير `SiteTemplates could not answer for a ... page` يعني ان الاستدعاء فشل. والقالب بلا منطقة main
واحدة بالضبط يعد كانه غير موجود.

**مجلد لغة يجيب 404.** اللغة ليست من لغات الموقع: لغات ملف Seo، او `Site:Languages` دون Seo.

**عناوين AMP تحول الى الصفحة العادية.** `amp` في Seo مغلق، او Seo غير مفعلة للمستاجر.

**تحويل من Seo يتجاهل.** تطبق Site فقط القواعد بحالة 301 او 302 او 410، التي يبدا `from` فيها ب `/` وهدفها مسار موقع او عنوان `http(s)`.
قاعدة 308 تسقط.

**لا اعلانات.** تحقق من `Site:Ads:Enabled`، ومن ان Ads Server مفعل للمستاجر ويرجع مواضع للصفحة، ومن ان الصفحة ليست AMP. التحذير
`The Ads Server could not answer for post ...` يعني ان الاستدعاء فشل. وسطر المعلومات `The Ads Server did not accept the ad slot ...` يسمي
موضعا من التصميم رفض.

**لا مربعات.** تحقق من `Site:Widgets:Enabled` ومن ان وحدة Widgets مفعلة. القطعة التي فيها سكربت او style او اطار او نموذج او تعليق او معالج
حدث، او تزيد على 20,000 حرف، تسقط. والمنشور المصمم يعرض شريطا جانبيا فقط حيث في التصميم كتلة `mud-widget-area`.

**لا اشكال قراءة.** نمط المستاجر `off`، او تعذرت قراءة الاعدادات (تستخدم Site عندها `off`)، او الصفحة AMP، او لا عرض كهذا لنوع المنشور
(تجيب النسخة 204).

**صفحة النشرة 404 او 503.** ‏404: `Site:Audience:Enabled` هو false او خدمة Audience غير مفعلة. ‏503: فشلت الخدمة.

انظر ايضا [كيف تعمل](/ar/site-module/how-it-works/) لترتيب البت في الطلبات.
