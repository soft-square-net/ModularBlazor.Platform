---
title: الاصناف
description: كل صنف وسجل وواجهة وتعداد في شيفرة Module.Site، بحسب المشروع والمجلد، مع مسؤوليته واهم اعضائه ومن يستدعيه ومساره.
sidebar:
  order: 3
---

تسرد هذه الصفحة كل نوع معرف تحت `src/` عند الالتزام `4b9833e`، عدا ترحيلات EF Core ولقطات النموذج والشيفرة المولدة (الانصاف
الاخرى من اصناف regex ذات `partial`). المسارات نسبة الى جذر المستودع. كل فضاءات الاسماء تبدا ب
`soft.square.net.WebApi.Modules.Site`.

## Core

المشروع `src/WebApi.Modules.Site.Core`. لا يرجع الى الطبقات الاخرى.

### CacheAggregate

#### `CacheStamp`
`src/WebApi.Modules.Site.Core/CacheAggregate/CacheStamp.cs` · صنف مختوم، جذر تجميع، مملوك لمستاجر

صف واحد لكل مستاجر فيه قيمة عشوائية تدخل في معظم مفاتيح التخزين المؤقت. الاعضاء: `TenantId` و`Value` (`Guid`) و`ChangedAt`
و`Create(now)` و`Renew(now)`. ينشئه ويجدده `SiteState.RenewStampAsync`.

### FormatAggregate

#### `FormatPolicy`
`src/WebApi.Modules.Site.Core/FormatAggregate/FormatPolicy.cs` · صنف مختوم، جذر تجميع، مملوك لمستاجر

اعدادات اشكال القراءة للمستاجر كما ارسلتها Module.Readers اخر مرة. الاعضاء: `Consent` و`Exploration` و`Allowed` (مفصولة
بفواصل) و`OccurredAt` و`Create(...)` و`Apply(...)` (يرجع `false` لحدث ليس احدث، ويرمي `DomainException` لقيم اطول من اللازم)،
والثابتان `ConsentMaxLength` 20 و`AllowedMaxLength` 1400. يستخدمه `SiteState`.

### PublicationAggregate

#### `PublicationState`
`src/WebApi.Modules.Site.Core/PublicationAggregate/PublicationState.cs` · صنف مختوم، جذر تجميع، مملوك لمستاجر

هل قال اخر حدث عن المنشور انه منشور او مسحوب. الاعضاء: `PublicId` و`Version` و`Gone` و`At` و`Create(...)` و
`Apply(version, gone, at)` (يتجاهل اصدارا ليس اعلى) و`PublicIdMaxLength` 64. يكتبه `PublicationChangedHandler` عبر
`SiteState`، ويقرا فقط لصيغة عنوان AMP القديمة `/amp/{publicId}/{slug}`.

## UseCases

المشروع `src/WebApi.Modules.Site.UseCases`.

### الجذر

#### `SiteOptions`
`src/WebApi.Modules.Site.UseCases/SiteOptions.cs` · صنف مختوم

اعدادات الوحدة، تربط من القسم `Site`. فيه مفاتيح المستوى الاول وكائنات الخيارات المتداخلة `Formats` و`Ads` و`Widgets` و
`Templates` و`Tournaments` و`Audience`، و`ModulePages` قاموس من `ModulePagesOptions` بالمفتاح. يقرا عبر `IOptionsMonitor<SiteOptions>` في كل مكان تقريبا. انظر
[استخدام الوحدة](/ar/site-module/using/#الاعدادات) لكل مفتاح.
ومنها ايضا `Templates`.

### Ads

#### `IAdsSource`
`src/WebApi.Modules.Site.UseCases/Ads/IAdsSource.cs` · واجهة

Ads Server كما يراه الموقع: `GetPageAsync` و`GetAdsTxtAsync` و`ForwardAsync`. الجواب null يعني انه غير مفعل للمستاجر. ينفذها
`AdsSiteSource` ويستدعيها `SiteAds` و`AdsProxy`.

#### `AdsForward`
الملف نفسه · سجل مختوم

طلب يراد تمريره: `Method` و`Path` و`Headers` و`Body` و`Query` (مشفر مع `?`؛ لخطة الفيديو فقط). الثوابت `Floors` و`Currency`
و`Analytics` و`House` و`HouseEvents` و`Plan` و`VideoEvents`، والمجموعة المغلقة `Paths`، و`PlanParameters` (`section` و`lang` و`post` و
`duration` و`device` و`page`)، و`MaxBodyBytes` (8 كيلوبايت) و`MaxVideoEventsBytes` (32 كيلوبايت). و`Media(id)` يكتب مسار صورة اعلان ذاتي
(`media/{id}`، عدد موجب فقط) و`IsAllowed(path)` اختبار ما يجوز تمريره: مسار ثابت، او `media/` ثم رقم الى تسعة ارقام. يبنيه `AdsProxy`.

#### `AdsReply`
الملف نفسه · سجل مختوم

جواب Ads Server على طلب ممرر: الحالة ونوع المحتوى والجسم (بايتات خام فالصورة كـ JSON) و`CacheControl` و`Vary`. التحويل لا يكون جوابا ابدا. يكتبه `AdsProxy.ForwardedResult`.

#### `AdsPageQuery`
الملف نفسه · سجل مختوم

ما يسال عنه لصفحة منشور: `PublicId` و`Section` و`Language` و`Placed` (المواضع التي وضعها التصميم) و`Tags`. الدالة `Clean(tags)`
تقص المسافات وتزيل التكرار وتقص الوسم الى 40 حرفا وتبقي 10 على الاكثر. يبنيه `SitePages`.

#### `AdsFile`
الملف نفسه · سجل مختوم

جواب `ads.txt`: الحالة ونوع المحتوى والجسم و`CacheControl`.

#### `AdsState`
الملف نفسه · تعداد

`Absent` (غير مثبت او غير مفعل)، و`Active` (اجاب، او يستخدم اخر جوابه)، و`Unavailable` (فشل ولا يعرف عنه شيء).

#### `AdsSlot`
الملف نفسه · سجل مختوم

موضع في اعداد الصفحة: `Id` و`Type` و`After` و`Placed` و`Reserve`. الثوابت `TopBanner` و`InArticle` و`MobileAnchor`. يستخدمه
`AdsInjection` و`AdsMarkers`.

#### `AdsReserve`
الملف نفسه · سجل مختوم

الارتفاع بالبكسل المحجوز لموضع: `Mobile` و`Desktop`.

#### `AdsRejection`
الملف نفسه · سجل مختوم

موضع وضعه التصميم ورفضه Ads Server: `Place` و`Reason`. يسجله `SitePages` في السجل.

#### `AdsPage`
الملف نفسه · سجل جزئي مختوم

اعداد الصفحة بعد تحليله: `Enabled` و`Config` (JSON امن لل HTML) و`Slots` و`CmpPublisherId` و`PbsOrigin` و`Rejected` و`None` و
`Parse(json)` التي تسقط المواضع ذات المعرف غير الامن. ينشئه `AdsSiteSource`.

#### `AdsOptions`
الملف نفسه · صنف مختوم

`Site:Ads:*`: `Enabled` و`PluginUrl` و`ForwardHeaders`، و`DefaultPluginUrl`.

#### `AdsMemory`
`src/WebApi.Modules.Site.UseCases/Ads/SiteAds.cs` · صنف مختوم، singleton

لكل نسخة: اخر جواب لكل صفحة (حتى `MaxPages` = 10,000 ثم تفرغ)، واخر `ads.txt` لكل مستاجر، ومتى لا يسال Ads Server الفاشل
(`RetryAfter` = 10 ثوان). يستخدمه `SiteAds`.

#### `AdsAnswer`
الملف نفسه · سجل مختوم

`State` مع `Page`، حيث `Page` موجودة فقط حين يكون للصفحة اعلانات. الثابتان `Absent` و`Unavailable`. يرجعه `SiteAds.PageAsync`.

#### `SiteAds`
الملف نفسه · صنف مختوم، scoped

Ads Server خلف التخزين المؤقت، ويفشل مفتوحا. `PageAsync(query)` لا تفشل صفحة ابدا. `AdsTxtAsync()` ترجع اخر جواب عند الفشل
وترمي `SiteSourceException` حين لا يوجد. يستدعيه `SitePages`.

### Audience

#### `IAudienceSource`
`src/WebApi.Modules.Site.UseCases/Audience/IAudienceSource.cs` · واجهة

`GetWordingAsync(language)` لنصوص الموافقة و`ForwardAsync(request)` للطلبات العامة الاربعة. ينفذها `AudienceSiteSource` ويستدعيها
`SitePages` و`AudienceProxy`.

#### `AudienceWording`
الملف نفسه · سجل مختوم

نصوص الموافقة السارية: `Version` و`Language` و`Newsletter` و`AdId`.

#### `AudienceForward`
الملف نفسه · سجل مختوم

طلب يراد تمريره: `Method` و`Path` و`Token` و`Headers` و`Body`. الثوابت `Subscribe` و`Confirm` و`Unsubscribe` و`WithdrawAdId`،
والمجموعة المغلقة `Paths`، و`MaxBodyBytes` (2 كيلوبايت).

#### `AudienceReply`
الملف نفسه · سجل مختوم

جواب الخدمة: الحالة ونوع المحتوى والجسم.

#### `AudienceOptions`
الملف نفسه · صنف مختوم

`Site:Audience:*`: `Enabled` و`ClientIpHeader` و`PrivacyUrl` و`Uid2OptOutUrl`.

### Caching

#### `ICacheStamps`
`src/WebApi.Modules.Site.UseCases/Caching/SiteCache.cs` · واجهة

`ReadAsync()` ترجع ختم المستاجر الحالي، او `Guid.Empty` قبل اول حدث. ينفذها `SiteState`.

#### `SiteCache`
الملف نفسه · صنف مختوم، singleton

ذاكرة نسخة واحدة لاجوبة المصادر. `StampAsync(tenant, stamps)` تقرا الختم على الاكثر كل `StampCheckSeconds` وترجع null ان
تعذر. `GetAsync(key, size, read, ct, keep)` ترجع مدخلا حيا او تجري استدعاء واحدا مشتركا للطلبات المتزامنة على المفتاح نفسه.
الفشل لا يخزن. يستخدمها `CachingSiteSource` و`SiteSeoReader` و`SiteAds` و`SiteWidgets` و`SiteFormatsReader`.

فيها السجل الخاص `Entry` (القيمة المخزنة ووقت انتهائها).
والطلبات التي تجد ختم المستاجر مستحق القراءة تتشارك قراءة واحدة، ويستخدمها ايضا `SiteTemplates`.

#### `CachingSiteSource`
`src/WebApi.Modules.Site.UseCases/Caching/CachingSiteSource.cs` · صنف مختوم، scoped

مزخرف (decorator) ل `ISiteSource`. يبني المفاتيح من المستاجر والختم ونوع القراءة واللغة والعنوان، ويقدم عبر `SiteCache`. هذا
ما تحل اليه `ISiteSource` في الحاوية.
وتخزن ايضا انواع المنشورات (`ListKindsAsync`)، ولا حدث يسقطها.

### Events

#### `SiteSubscriptions`
`src/WebApi.Modules.Site.UseCases/Events/PublicationEvents.cs` · صنف ساكن

انماط احداث التكامل. `All` تدخل في بيان الوحدة، و`Publication` ما يعالجه `PublicationChangedHandler`، مع الثوابت `Designs` و`Displays` (`dynamicfields.display-published.v1`: Content ترسم القوائم والاشكال بالعروض فتجدد تغيير عرض ختم
المستاجر) و`ReadersSite` و`WidgetsChanged`. يستخدمه `SiteModule` و`ServiceConfigs`.
ومن ثوابتها ايضا `TemplatesChanged`.

#### `ISiteState`
الملف نفسه · واجهة، توسع `ICacheStamps`

حالة الوحدة المخزنة: `RenewStampAsync` و`RecordAsync` و`IsGoneAsync` و`FormatsAsync` و`SetFormatsAsync`. ينفذها `SiteState`.

#### `PublicationChangedHandler`
الملف نفسه · صنف مختوم، معالج حدث تكامل

يجدد ختم المستاجر مع كل حدث يصله. ولاحداث Content الثلاثة يسجل ايضا هل سحب المنشور. لا يستدعي `SaveChanges`: صندوق الوارد في
المنصة يحفظ مع الحدث. فيه السجل الخاص `PostRef` (`PublicId` و`Version` من بيانات الحدث).

### Formats

#### `FormatScript`
`src/WebApi.Modules.Site.UseCases/Formats/FormatScript.cs` · صنف جزئي ساكن

يقدم ويحقن المختار الذي يعمل عند القارئ. `Text` (السكربت المضمن بعد تصغيره)، و`Url` (مع بصمة المحتوى في `?v=`)، و
`Inject(html, config)` و`PageCsp(beacon)` و`Variant(html, canonical)` (يضيف `noindex` والرابط canonical الى النسخة) و
`DisplayOf(html)` (يقرا `data-df-display`). يستدعيه `SitePages` و`ContentSiteSource`.

#### `FormatScript.Config`
الملف نفسه · سجل متداخل مختوم

ما يقال لسكربت الصفحة: `Mode` و`Exploration` و`Allowed` و`Beacon` و`PublicId` و`Culture` و`Features`.

#### `PostFeatures`
`src/WebApi.Modules.Site.UseCases/Formats/PostFeatures.cs` · سجل جزئي مختوم

ما تقيم عليه الاشكال: `Kind` و`Words` و`Images` و`Galleries` و`Videos` و`Audios`. `Of(post)` تعدها من الوثيقة المنشورة، وتتعرف
على الوسائط من اسماء الكتل والقيم. `WordsOf(text)` تعد الكلمات. يستدعيه `SitePages`.

#### `SiteFormats`
`src/WebApi.Modules.Site.UseCases/Formats/SiteFormats.cs` · سجل جزئي مختوم

اعدادات اشكال مستاجر واحد: `Consent` و`Exploration` و`Allowed`. ثوابت الانماط `Off` و`Contextual` و`Personalized` و`Measure`
والمفتاح `Standard` وهو `full`. `Of(...)` توحد المدخل (النمط المجهول يصير `contextual`، والاستكشاف يحصر بين 0 و50، وحتى 20 مفتاحا
صحيحا)، و`IsKey` و`IsOn` و`Allows`.

#### `FormatOptions`
الملف نفسه · صنف مختوم

`Site:Formats:*`: `Consent` و`Exploration` و`Allowed` و`BeaconUrl`. و`Defaults()` و`Beacon()` (null ما لم يكن عنوان http(s) مطلقا).

#### `ISiteFormats`
الملف نفسه · واجهة

`GetAsync()` ترجع اعدادات اشكال المستاجر الحالي. يستدعيها `SitePages`.

#### `SiteFormatsReader`
الملف نفسه · صنف مختوم، scoped

ينفذ `ISiteFormats`: الاعدادات المخزنة ان وجدت، والا `FormatOptions.Defaults()`، مخزنة مؤقتا تحت الختم. ان تعذرت القراءة يجيب
بالنمط `off`.

#### `FormatSettingsHandler`
الملف نفسه · صنف مختوم، معالج حدث تكامل

يعالج `readers.site-settings-changed.v1`: يخزن `formats` الاحدث ويجدد الختم. الحدث دون `formats` لا يغير شيئا. فيه السجلان
الخاصان `Settings` و`Formats` (شكل بيانات الحدث).

#### `site-formats.js`
`src/WebApi.Modules.Site.UseCases/Formats/site-formats.js` · سكربت متصفح، مورد مضمن، يقدم على `/site-formats.js`

ليس نوع .NET. يقرا كتلة JSON `#site-formats` و:

- **يصنف الجهاز** بعرض نافذة العرض: اقل من 768 بكسل جوال، واقل من 1024 لوح، والا حاسوب مكتبي.
- **يقيم كل شكل مسموح** (`score` و`choose`): يبدا `full` عند 0.5 والبقية عند 0.2، مع مكافات لكثرة الصور او المعارض
  (`full-visual`)، وللمنشورات الطويلة على الجوال (`full-skim`)، وللطويلة جدا على غير الجوال (`full-long-read`)، وللصوت
  (`full-listen`). عدد كلمات المنشور العربي يضرب في 1.2.
- **يطلب الموافقة** في النمطين `personalized` و`measure` (`banner`)، بالعربية او الانجليزية، ويضيف زر "تفضيلات القراءة"
  (`footer`). حتى يجيب القارئ لا يستبدل شيء.
- **يحفظ ملفا** في `localStorage` تحت المفتاح `site-formats`، فقط بعد "موافق": المشاهدات والاتمامات لكل شكل ومتوسط عمق التمرير.
  مع الموافقة يعرض ايضا شكلا اخر مسموحا في نسبة `exploration` من المشاهدات.
- **يستبدل المنشور** (`swap` ثم `place`): يجلب `?format={key}` دون بيانات اعتماد. في صفحة مصممة يستبدل `<article>` الابن المباشر للجسم في
  مكانه ويبقى مسار التنقل والاعلانات والمنشورات ذات الصلة. وفي صفحة Site نفسها يستبدل الجسم وتعاد ملاحظة staging ومسار التنقل
  والمنشورات ذات الصلة. تضاف اوراق انماط النسخة ولا تزال اوراق الصفحة الا في صفحة Site نفسها. ان فشل الجلب او لم يكن OK
  تبقى صفحة المنشور.
- **يرسل منارة (beacon)** عند `pagehide` (`leave`) فقط في النمط `measure`، مع عنوان منارة ومع موافقة على الاعداد:
  `publicId` و`format` و`device` و`depthBucket` و`completed`.

في النمط `contextual` لا يقرا ولا يكتب شيئا في المتصفح ولا يرسل شيئا.

### ModulePages

#### `ModulePagesOptions`
`src/WebApi.Modules.Site.UseCases/ModulePages/ModulePagesSource.cs` · صنف مختوم

مدخل واحد من `Site:ModulePages:{key}`: `Enabled` و`Prefix` و`Api` و`AcceptForms` و`Titles` (اسم القسم حسب اللغة).

#### `IModulePagesSource`
الملف نفسه · واجهة

نقطة صفحات وحدة: `GetAsync(options, language, folder, path, query, page)` و`PostAsync(options, language, folder, path, fields)`. null حين لا تكون
الوحدة مفعلة او لا صفحة لها، وترمي `SiteSourceException` حين لا تستطيع الجواب. ينفذها `ModulePagesSiteSource`.

#### `ModuleLink`
الملف نفسه · سجل مختوم

عنوان داخل مجلد الوحدة: `Name` و`Path` (`""` و`/12` و`?page=2`). للمسار التنقلي.

#### `ModulePage`
الملف نفسه · سجل جزئي مختوم

صفحة من وحدة: `Title` و`Description` و`Section` و`Html` و`Canonical` و`Previous` و`Next` و`NoIndex` و`Breadcrumbs` و`JsonLd` و`Status` (200 او 400
او 429 او 503 لارسال مرفوض). `Parse(json, folder)` يفحصها ويرمي `JsonException` لصفحة يجب ان ترفضها Site. `IsRelativeAddress` و`IsSafeHtml`
هما الفحصان. الحدود: `MaxQuery` 512 و`MaxHtml` 150,000 و`MaxFields` 30 و`MaxFieldName` 64 و`MaxFieldValue` 2000.

#### `ModulePageHtml`
`src/WebApi.Modules.Site.UseCases/ModulePages/ModulePageHtml.cs` · صنف ساكن

يرسم صفحة الوحدة وثيقة HTML كاملة: `Render(culture, page, section, homeHref, folder, requestPath, baseUrl)`، مع السياسة `Csp` (صور الموقع وصور
https ونموذج الى الموقع). يستدعيه `SitePages`.

### Pages

#### `SiteRequest`
`src/WebApi.Modules.Site.UseCases/Pages/SitePages.cs` · سجل مختوم

الطلب كما تراه حالة الاستخدام، دون انواع ASP.NET: `Path` و`Lang` و`AcceptLanguage` و`BaseUrl` و`Format` و`Host` و`Scheme` و`Query`
و`Page` و`SiteName` و`Device` و`Token`. يبنيه `PublicPage`.

#### `SiteCaching`
الملف نفسه · تعداد

كيف يجوز حفظ الجواب في الخارج: `Page` و`Revalidate` و`Never` و`Immutable`. يحوله `PublicResult` الى `Cache-Control`.

#### `SiteResponse`
الملف نفسه · سجل مختوم

جواب واحد: `Status` و`ContentType` و`Body` و`Caching` و`Location` و`ContentSecurityPolicy` و`VariesByLanguage` و`NoIndex` و
`CacheControl` و`VariesByView`.

#### `SitePages`
الملف نفسه · صنف مختوم، scoped

قلب الوحدة: يقرر ما يجيب به كل عنوان. الاعضاء العامة: `GetAsync(request)` و`PostAsync(request, fields)` (نموذج يرسل الى صفحة وحدة) و`SectionTerm(categoryId)` و`AdsTxtPaths` و
`AppLinkPaths` و`MaxPage` (10,000). دواله الخاصة تغطي تحويلات المضيف وملفات الزحف وصفحات القوائم والمنشورات ونسخ الاشكال وAMP
ورسم المنشور ومسار التنقل وملفات ربط التطبيقات و`ads.txt` وصفحات النشرة وصفحات 404 و410 و503. و`AuthorPath(author, language)` (internal) يعطي عنوان صفحة مؤلف. يستدعيه `PublicPage` و`ModulePagePost`.
ويجيب ايضا صفحات المؤلفين وانواع المنشورات والبطولات والوحدات وبطاقة المباراة في منشور تقرير، ويرتب صفوف القالب (تطلب القوائم الثابتة معا، ولا يظهر منشور مرتين).

#### `AdsInjection`
`src/WebApi.Modules.Site.UseCases/Pages/AdsInjection.cs` · صنف جزئي ساكن

يضع الاعلانات في صفحة منشور. `Apply(html, ads, designed, pluginUrl, nonce)` يضيف وسوم الراس وعناصر المواضع، و
`Csp(beacon, nonce, pbsOrigin)` يبني السياسة، و`Slot(...)` يكتب عنصرا نائبا، و`NewNonce()` و`ReserveCss`. يستدعيه `SitePages` و`AdsMarkers`.

#### `AdsMarkers`
`src/WebApi.Modules.Site.UseCases/Pages/AdsMarkers.cs` · صنف جزئي ساكن

يقرا علامات `data-ad-slot` التي تتركها كتل Ad slot من ContentDesigner في الصفحة المصممة. `Has` و`Placed` (القيم المرسلة في
`placed=`) و`Distinct` و`Strip` (ازالة الكل) و`Resolve` (العلامات المقبولة تصير عناصر نائبة) و`MaxPlaced` 12. يستدعيه
`SitePages` و`AdsInjection`.

#### `AdsMarkers.Marker`
الملف نفسه · سجل متداخل مختوم

علامة واحدة: `Code` و`Place` و`After` و`Extra` (سمات التصميم `data-mb-*`).

#### `AudiencePage`
`src/WebApi.Modules.Site.UseCases/Pages/AudiencePages.cs` · تعداد

اي صفحة نشرة: `Signup` و`Confirm` و`Unsubscribe` و`AdId`.

#### `AudienceText`
الملف نفسه · سجل مختوم

كلمات صفحات النشرة بالانجليزية والعربية. `For(culture)`.

#### `AudiencePages`
الملف نفسه · صنف جزئي ساكن

يطابق ويرسم صفحات النشرة، مع سكربتها وCSS المضمنين. `Match(segments)` و`IsToken(token)` و`Render(...)` و`Csp(nonce)` و
`NewNonce()`. يستدعيه `SitePages`، و`IsToken` يستدعيه ايضا `AudienceProxy`.

#### `DefaultTemplate`
`src/WebApi.Modules.Site.UseCases/Pages/DefaultTemplate.cs` · صنف جزئي مختوم، singleton

ال HTML الذي تكتبه Site بنفسها: `Post(...)` لمنشور بلا تصميم (ويب او AMP)، و`List(model)` لصفحات الرئيسية والاقسام والوسوم، و
`Message(...)` لصفحات 404 و410 و503، و`TitleOf(post)`، والسياسات `PageCsp` و`AmpCsp` و`ListCsp`. يستدعيه `SitePages`.
ويرسم `List` ايضا صفحات المؤلفين وانواع المنشورات، وصفوف القالب حين تضبط `Layout`.

#### `Alternate`
الملف نفسه · سجل مختوم

نسخة لغوية لصفحة، ل `hreflang` ومبدل اللغة: `Language` و`Href`، و`Default` = `x-default`.

#### `FeedLink`
الملف نفسه · سجل مختوم

خلاصة لصفحة قائمة: `Type` و`Title` و`Href`، مع الثابتين `Rss` و`Atom`.

#### `ListPageModel`
الملف نفسه · صنف مختوم

كل ما يحتاجه `DefaultTemplate.List`: قيم الراس والعناصر والترقيم ومسار التنقل والنسخ اللغوية والخلاصات وJSON-LD والمربعات
ومنطقة الشريط الجانبي. يبنيه `SitePages`.
وفيه ايضا `Photo` و`Links` للمؤلف و`Layout` (القالب المرتب).

#### `LayoutCell`
الملف نفسه · سجل مختوم

منطقة من صف القالب مع منشوراتها: `Region` و`Items`.

#### `VideoScript`
`src/WebApi.Modules.Site.UseCases/Pages/VideoScript.cs` · صنف ساكن

مشغل الفيديو من MudTail في صفحة المنشور: `Needed(html)` يبحث عن `data-mud="video"`، و`Inject(html)` يضيف سكربت الوحدة المسمى
في `Url` الى الراس. يستدعيه `SitePages`، ليس في AMP.

#### `VideoAds`
`src/WebApi.Modules.Site.UseCases/Pages/VideoAds.cs` · صنف جزئي ساكن

اعلانات الفيديو في صفحة فيها اعلانات. `Apply(html, section, language, publicId, page)` يعطي كل مشغل `data-mud~="video"` الخاصية
`data-ad-plan-src` (`PlanUrl`، `/_ads/plan?...`، مع الطول من `VideoObject` في JSON-LD للصفحة اذا كان له `contentUrl` نفسه) و`data-report-url`
(`ReportUrl`، `/_ads/video-events`)، الا اذا كان للفيديو خطته. و`ConsentScript` السكربت الصغير الذي يمرر جواب IAB TCF للمشاهد الى المشغلات بـ
`setConsent`. يستدعيه `SitePages`، ليس في AMP.

#### `SliderScript`
`src/WebApi.Modules.Site.UseCases/Pages/SliderScript.cs` · صنف ساكن

شريط MudTail المتحرك في صفحة فيها ودجة `slider` من Widgets: `Needed(html)` يبحث عن `data-mud="page-slider"` و`Inject(html)` يضيف سكربت الوحدة
المسمى `Url` (`/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.slider.site.js`) الى الراس. و`ListCsp` سياسة صفحة قائمة مع سكربتها.
يستدعيه `SitePages`، ليس في AMP.

#### `DeviceViews`
`src/WebApi.Modules.Site.UseCases/Pages/DeviceViews.cs` · صنف ساكن

`Pick(mobileHint, userAgent)` ترجع Mobile او Tablet او Desktop. الثابتان `Vary` و`AcceptClientHints`. يستدعيه `PublicPage` و`PublicResult`.

#### `PostJsonLd`
`src/WebApi.Modules.Site.UseCases/Pages/JsonLdPage.cs` · سجل مختوم

ما تعرفه Site عن صفحة منشور لبياناتها المنظمة: `Trail` و`Section` و`Modified` و`Publisher` و`Language` و`Article`.

#### `PublisherInfo`
الملف نفسه · سجل مختوم

الناشر كما يكتب في JSON-LD: `Id` و`Url` و`Name` و`AlternateName` والشعار والحسابات. `Of(origin, profile, fallbackName)` يبنيه من ملف Seo.

#### `JsonLdPage`
الملف نفسه · صنف جزئي ساكن

`Apply(html, page)` يدمج كتل JSON-LD في الراس واضافات Site في سكربت `@graph` واحد، ويملا القيم الناقصة فقط. `Article(...)` يكتب
مقال صفحة بلا تصميم، بمؤلفيه كائنات `Person` مرتبطة بصفحاتهم: `Article(post, headline, url, language, absolute)`، و`Logo` و`SameAs`. يستدعيه `SitePages`.

#### `PageInjection`
`src/WebApi.Modules.Site.UseCases/Pages/PageInjection.cs` · صنف جزئي ساكن

اضافات على مستوى النص لاي صفحة تقدم: `InHead` و`AtBodyStart` و`AtBodyEnd` و`Breadcrumbs` و`Ribbon` و`NoIndexMeta` و`WithAmpLink` و
`WithoutAmpLink` و`WithArticleSection` و`LocalizeKeywordLinks` و`KeywordTags` و`HasRelatedList` و`WithLeadImageSpace` (يحجز مساحة
الصورة الرئيسية) و`EditorKeywordLinks` (خاص: رابط كلمة مفتاحية من محرر `/tags/{id}`، الثابت `EditorKeywordPath`، يصير `/{language}{tagPrefix}/{id}`
او كلماته فقط في موقع بلا صفحات وسوم) و`MatchCard(...)` (بطاقة المباراة التي يقدم منشور التقرير خبرها). يستدعيه `SitePages` و`AdsInjection`.

#### `SiteUrls`
الملف نفسه · صنف مختوم

العناوين المطلقة لطلب واحد، على مضيف اللغة او المضيف الاساسي او عنوان الطلب نفسه: `Origin(language)` و
`Absolute(language, encodedPath)`، والساكنتان `Home(language)` و`OnHost(request, host)` اللتان تحفظان منفذ عنوان الموقع نفسه
(`SiteRequest.BaseUrl`) حين يكون المضيف نفسه والمنفذ غير قياسي، لان مضيفات Module.Seo بلا منفذ. ينشئه `SitePages`.

#### `RichTextSanitizer`
`src/WebApi.Modules.Site.UseCases/Pages/RichTextSanitizer.cs` · صنف مختوم، singleton

منقح HTML بقائمة سماح (على `Ganss.Xss.HtmlSanitizer`) للنص المنسق في القالب الافتراضي: بنية النص والجداول والروابط فقط. دالة
واحدة `Sanitize(html)`. يستدعيه `DefaultTemplate`.

#### `SiteAddress`
`src/WebApi.Modules.Site.UseCases/Pages/SiteAddress.cs` · صنف جزئي ساكن

قواعد العناوين العامة: `IsCulture` و`IsPublicId` و`Segments` و`Encode` و`IsSitePath` و`LastSegment` و`Query` و`MaxPathLength` 1024 و
`Amp` = `amp`. يستخدم في كل الوحدة.

#### `Crumb`
`src/WebApi.Modules.Site.UseCases/Pages/SiteJsonLd.cs` · سجل مختوم

خطوة في مسار التنقل: `Name` و`Url` (null للصفحة الحالية).

#### `CollectionPageInfo`
الملف نفسه · سجل مختوم

مدخل JSON-LD لصفحة قسم او وسم: العنوان والاسم والوصف واللغة والموضوع والموقع.

#### `SiteJsonLd`
الملف نفسه · صنف ساكن

بناة كائنات schema.org: `BreadcrumbList` و`ItemList` و`CollectionPage` و`WebSite` و`Publisher` و`Thing` و`Graph`، و`Script(node)`
الذي يسلسل بامان لل HTML. يستدعيه `SitePages` و`JsonLdPage`.

#### `SiteText`
`src/WebApi.Modules.Site.UseCases/Pages/SiteText.cs` · سجل مختوم

الكلمات التي تكتبها Site نفسها (صفحات الخطا ومسار التنقل والترقيم وشريط staging، و`By` قبل مؤلفي المنشور و`Comma` بين الاسماء)، بالعربية للعربية وبالانجليزية لكل لغة اخرى.
`For(culture)` و`DirectionOf(culture)` و`NameOf(language)` و`CultureOf(servedLanguage, sample, defaultCulture)` و`PageOf(n)`.

#### `Sitemaps`
`src/WebApi.Modules.Site.UseCases/Pages/Sitemaps.cs` · صنف ساكن

يكتب sitemap البسيط المستخدم دون Module.Seo: `Urls(baseUrl, posts)` و`Index(baseUrl, files)` و`FileCount(posts)` و
`PostsPerFile` 500 و`MaxFiles` 50,000. يستدعيه `SitePages`.

### Seo

#### `ISiteSeo`
`src/WebApi.Modules.Site.UseCases/Seo/ISiteSeo.cs` · واجهة

اجوبة Module.Seo العامة: `GetSettingsAsync` و`GetRedirectsAsync` و`GetHeadAsync` و`GetProfileAsync` و`GetFileAsync`. ينفذها
`SeoSiteSource` ويستدعيها `SiteSeoReader`.

#### `SeoSettings`
الملف نفسه · سجل مختوم

`settings.json` كما وصل: `Version` و`Indexable` و`Amp` و`PrimaryHost` و`Hosts` و`Languages` و`TagPrefix` و`ThinTagThreshold` و`LlmsTxt`.

#### `SeoRedirect`
الملف نفسه · سجل مختوم

تحويل يدوي: `From` و`To` و`Status`.

#### `SeoHeadQuery`
الملف نفسه · سجل مختوم

ما يسال عنه `head.json`: `Page` (`home` او `section` او `tag`، ثوابت) و`Language` و`PageNumber` و`Name` و`Description` و`Concept`.

#### `SeoHead`
الملف نفسه · سجل مختوم

قيم راس صفحة قائمة: `Title` و`Description` و`NoIndex` و`NoIndexReason`.

#### `SeoFile`
الملف نفسه · سجل مختوم

ملف زحف كما اجاب به Seo: الحالة ونوع المحتوى والجسم و`CacheControl`.

#### `SeoImage`
الملف نفسه · سجل مختوم

صورة في ملف تعريف المطبوعة: `Url` و`Width` و`Height`.

#### `SeoProfile`
الملف نفسه · سجل مختوم

المطبوعة بلغة واحدة: `Name` و`AlternateName` و`Logo` و`SameAs`.

#### `RedirectTable`
`src/WebApi.Modules.Site.UseCases/Seo/RedirectTable.cs` · صنف مختوم

تحويلات Seo اليدوية مفهرسة بالمسار، وبالمسار مع الاستعلام للقواعد التي لها استعلام. يبقي الحالات 301 و302 و410 فقط والاهداف
الامنة فقط. `Match(path, query)` و`Location(to)` و`Count` و`Size` و`Empty`. يبنيه `SiteSeoReader` ويستخدمه `SitePages`.

#### `SeoMemory`
`src/WebApi.Modules.Site.UseCases/Seo/SiteSeoReader.cs` · صنف مختوم، singleton

لكل مستاجر: اخر جواب اعدادات من Seo على هذه النسخة، ومتى لا يسال Seo الفاشل (`RetryAfter` = 10 ثوان).

#### `SiteSeoReader`
الملف نفسه · صنف مختوم، scoped

Module.Seo خلف التخزين المؤقت، مع بدائل: `SettingsAsync` و`RedirectsAsync` و`HeadAsync` و`ProfileAsync` و`FileAsync`. يقرا ايضا
`IEnvironmentIndexing` من المضيف (المضيف الذي لا يوفره يعد غير قابل للفهرسة). يستدعيه `SitePages`.

#### `SeoState`
`src/WebApi.Modules.Site.UseCases/Seo/SiteSettings.cs` · تعداد

`Absent` (غير مفعل للمستاجر)، و`Active`، و`Unavailable` (فشل ولم يجب قط على هذه النسخة).

#### `SiteSettings`
الملف نفسه · سجل مختوم

الاعدادات الفعلية لموقع المستاجر، من Seo حيث اجاب ومن `SiteOptions` غير ذلك: اللغات واللغة الافتراضية والمضيفون وAMP وبادئة
الوسوم وقابلية الفهرسة و`llms.txt`. `Of` و`Plain` و`LanguagesOf` و`LanguageOf` و`HostOf` و`IsSiteHost` و`TagSegments`.

### Sources

#### `ISiteSource`
`src/WebApi.Modules.Site.UseCases/Sources/ISiteSource.cs` · واجهة

كل ما يقراه الموقع عن المنشورات: `ResolveAsync` و`GetPostAsync` و`GetViewAsync` و`GetFormatAsync` و`ListPublishedAsync` و`ListAsync`.
ينفذها `ContentSiteSource` ويزخرفها `CachingSiteSource` ويستدعيها `SitePages`.
وفيها ايضا `ListKindsAsync`، ويستدعيها `SiteTemplates`.

#### `IAppLinkFiles`
`src/WebApi.Modules.Site.UseCases/Sources/IAppLinkFiles.cs` · واجهة

`GetAsync(host, file)` ل `assetlinks.json` و`apple-app-site-association`. null حين لا تضبط خدمة Readers. ينفذها `ReadersAppLinkFiles`.

#### `AppLinkFile`
الملف نفسه · سجل مختوم

ملف ربط تطبيق كما اجيب: الحالة ونوع المحتوى والجسم و`CacheControl`.

#### `SiteAddressStatus`
`src/WebApi.Modules.Site.UseCases/Sources/SiteModels.cs` · تعداد

ما الموجود عند عنوان: `Found` و`Moved` و`Gone` و`NotFound`.

#### `SiteResolution`
الملف نفسه · سجل مختوم

الجواب لعنوان: `Status` و`PublicId` و`Location` و`Culture`، واختياريا `Post` نفسه.

#### `SitePost`
الملف نفسه · سجل مختوم

منشور منشور بلغة واحدة: `PublicId` و`Title` و`PublishedAt` و`Document` (JSON) و`Language` و`UrlPrefix` و`CanonicalPath` و`Languages` و
`Body` و`Summary` و`OriginalLanguage` و`Addresses` و`CategoryId` و`Authors` (قائمة `SiteAuthor`، فارغة حين لا يقول المصدر شيئا).

#### `SiteAuthor`
الملف نفسه · سجل مختوم

مؤلف منشور: `Name` و`Slug` (null بلا صفحة). يصنع المعرف `/{language}/authors/{Slug}`. يقراه `ContentSiteSource` من `authors` في Content، ويستخدمه
`DefaultTemplate` و`JsonLdPage.Article` و`SitePages.AuthorPath`.

#### `SiteView`
الملف نفسه · تعداد

اي عرض للتصميم: `Page` و`Amp` و`Mobile` و`Tablet` و`Desktop`.

#### `SiteDesignPage`
الملف نفسه · سجل مختوم

صفحة مصممة: `Html` و`PerView` (للتصميم صفحة لكل عرض).

#### `SiteLink`
الملف نفسه · سجل مختوم

عنوان واحد لمنشور: `Culture` و`Path`.

#### `SiteListItem`
الملف نفسه · سجل مختوم

منشور منشور ل sitemap: `PublicId` و`Addresses` و`UpdatedAt`.

#### `SiteListPage`
الملف نفسه · سجل مختوم

صفحة واحدة من كل المنشورات ل sitemap: `Total` و`Items`.

#### `SiteListKind`
الملف نفسه · تعداد

اي منشورات في قائمة عامة: `All` و`Term` (قسم) و`Concept` (وسم).
ومنها ايضا `Author` و`PostKind`.

#### `SitePostKind`
الملف نفسه · سجل مختوم

نوع منشور له صفحة قائمة عامة: `Key` و`UrlPrefix` و`Names` و`NameIn(language)` (اللغة، والا الانجليزية، والا المفتاح).

#### `SiteListQuery`
الملف نفسه · سجل مختوم

طلب صفحة من قائمة: `Language` و`Kind` و`Subject` و`Page` و`PageSize` و`Display` و`Heading`.

#### `SiteSubject`
الملف نفسه · سجل مختوم

المصطلح او المفهوم الذي تدور عنه القائمة: `Id` و`Name` و`Slug` و`Description` و`Type` و`SameAs`.
وقد تكون عن مؤلف، وفيها ايضا `Image` و`Links`.

#### `SiteProfileLink`
الملف نفسه · سجل مختوم

رابط تعرضه صفحة المؤلف: `Label` و`Url`.

#### `SiteListEntry`
الملف نفسه · سجل مختوم

منشور في قائمة: `PublicId` و`Title` و`Summary` و`Path` و`PublishedAt` و`Html` (مرسوم بعرض القائمة).

#### `SiteList`
الملف نفسه · سجل مختوم

صفحة من قائمة: `Language` و`Page` و`PageSize` و`Total` و`Subject` و`Items`، و`Pages` المحسوبة.

#### `SiteSourceException`
الملف نفسه · صنف مختوم، استثناء

تعذر على مصدر ان يجيب. لا يعني ابدا "غير موجود". يحوله `SitePages` الى 503، ويلتقطه القراء الذين يفشلون مفتوحين.

### Templates

#### `ISiteTemplatesSource`
`src/WebApi.Modules.Site.UseCases/Templates/ISiteTemplatesSource.cs` · واجهة

`GetPageAsync(kind, language)`: قالب الصفحة من وحدة SiteTemplates، و`PageLayout.None` ان لم يكن لها قالب، وnull ان لم تكن
الوحدة مفعلة. ينفذها `SiteTemplatesSiteSource`.

#### `TemplateKinds`
الملف نفسه · صنف ساكن

انواع الصفحات ذات القوالب: `home` و`section` و`tag` و`author` و`kind` (صفحة نوع منشور) و`post` (منشور بلا تصميم منطقته `main` هي المقال).

#### `RegionTypes`
الملف نفسه · صنف ساكن

`main` و`posts` و`widgets` و`text`.

#### `LayoutRegion`
الملف نفسه · سجل مختوم

منطقة واحدة: `Type` و`Width` (من اثني عشر) و`Display` و`Limit` و`Source` و`Value` و`Area` و`Title` و`Text`.

#### `PageLayout`
الملف نفسه · سجل مختوم

القالب صفوفا من المناطق. `Parse(json)` يسقط المناطق المجهولة ويحصر الاعداد (`MaxRegions` 12 و`MaxPosts` 20 والعرض 1 الى 12)
ويرجع `None` ما لم تكن هناك منطقة `main` واحدة بالضبط. وفيه `IsEmpty` و`Main`.

#### `TemplatesOptions`
الملف نفسه · صنف مختوم

`Site:Templates:*`: خاصية واحدة `Enabled`.

#### `TemplatesMemory`
`src/WebApi.Modules.Site.UseCases/Templates/SiteTemplates.cs` · صنف مختوم، singleton

لكل نسخة: اخر جواب لكل مستاجر ونوع صفحة ولغة (حتى 10,000)، ومتى يعاد سؤال فاشل (10 ثوان).

#### `SiteTemplates`
الملف نفسه · صنف مختوم، scoped

القوالب خلف التخزين المختوم، وتفشل مفتوحة. `PageAsync(kind, language)` ترجع القالب او null، و`ListAsync(source, query)` ترجع قائمة
ثابتة او null فتحذف منطقتها. يستدعيه `SitePages`.

### Widgets

#### `IWidgetsSource`
`src/WebApi.Modules.Site.UseCases/Widgets/IWidgetsSource.cs` · واجهة

`GetPageAsync(query)`: مربعات صفحة، و`WidgetsPage.None` حين لا يوجد، وnull حين تكون وحدة Widgets غير مفعلة. ينفذها `WidgetsSiteSource`.

#### `WidgetAreas`
الملف نفسه · صنف ساكن

القائمة المغلقة لاسماء المناطق: `home.after-list` و`home.sidebar` و`section.sidebar` و`tag.sidebar` و`post.sidebar` و`post.after-body`.
`All` و`SidebarOf(kind)`.

#### `WidgetsQuery`
الملف نفسه · سجل مختوم

ما يسال عنه لصفحة: `Kind` (`home` او `section` او `tag` او `post`) و`Language` و`PublicId` و`Section`.

#### `WidgetsPage`
الملف نفسه · سجل جزئي مختوم

مربعات صفحة واحدة: HTML لكل منطقة. `Parse(json)` و`Html(area)` و`IsEmpty` و`None`، و`IsSafe(html)` وهو الفحص الذي يسقط القطع ذات
السكربتات او الاطر او النماذج او معالجات الاحداث وما شابه، او التي تزيد على `MaxFragment` (20,000 حرف).

#### `WidgetsOptions`
الملف نفسه · صنف مختوم

`Site:Widgets:*`: خاصية واحدة `Enabled`.

#### `WidgetsMemory`
`src/WebApi.Modules.Site.UseCases/Widgets/SiteWidgets.cs` · صنف مختوم، singleton

لكل نسخة: اخر جواب لكل صفحة (حتى 10,000) ومتى لا تسال وحدة Widgets الفاشلة (10 ثوان).

#### `SiteWidgets`
الملف نفسه · صنف مختوم، scoped

وحدة Widgets خلف التخزين المختوم، وتفشل مفتوحة. `PageAsync(query)` ترجع مربعات الصفحة او null. يستدعيه `SitePages`.

#### `WidgetMarkers`
`src/WebApi.Modules.Site.UseCases/Widgets/WidgetMarkers.cs` · صنف جزئي ساكن

كتل `mud-widget-area` الفارغة في منشور مصمم. `Has(html)` و`Has(html, area)` و`Apply(html, widgets, amp)` الذي يملاها او يزيلها.
يستدعيه `SitePages`.

### Tournaments

#### `ITournamentsSource`
`src/WebApi.Modules.Site.UseCases/Tournaments/TournamentsSource.cs` · واجهة

واجهة وحدة Tournament المجهولة: `ListAsync` و`GetAsync` و`GetTeamAsync` و`GetMatchAsync` و`GetReportMatchAsync`. null حين لا تكون الوحدة مفعلة او
البطولة غير منشورة، وترمي `SiteSourceException` حين لا تستطيع الجواب. ينفذها `TournamentsSiteSource`.

#### `TournamentReportMatch`
الملف نفسه · سجل مختوم

المباراة التي يتناولها منشور تقرير: `TournamentId` و`TournamentName` و`Home` و`Away` و`HomeScore` و`AwayScore`. `Parse(json)`.

#### `TournamentListItem` و`TournamentList`
الملف نفسه · سجلان مختومان

بطولة في القائمة (`Id` و`Name` و`Sport` و`StartsOn` و`EndsOn` و`TeamCount`)، وصفحة منها (`Items` و`Page` و`PageSize` و`Total`).

#### `TournamentMatchView`
الملف نفسه · سجل مختوم

مباراة مجدولة بيانات للبيانات المنظمة: `Id` و`Home` و`Away` و`KickoffAt` والنتيجتان و`Number`.

#### `TournamentView`
الملف نفسه · سجل مختوم

بطولة منشورة: `Id` و`Name` والتاريخان و`Sections` (HTML الجاهز من الوحدة بالاسم، ولا يبقى الا ما يمر `WidgetsPage.IsSafe`) و`Sport` و`Matches`
(حتى `MaxMatches` 200). و`Order` هي `standings` و`bracket` و`fixtures` و`teams`. `Parse(json)`.

#### `TournamentTeamView`
الملف نفسه · سجل مختوم

صفحة فريق: المعرفان و`Name` و`Html` و`Squad` (اسماء فقط، حتى 60). `Parse(json)`.

#### `TournamentMatchPage`
الملف نفسه · سجل مختوم

صفحة مباراة بذاتها: البطولة و`Number` والفريقان والنتيجتان و`KickoffAt` و`Html` (سطر المباراة والاهداف والبطاقات). `Parse(json)` ترجع null حين
يغيب جزء مطلوب.

#### `TournamentListJson`
الملف نفسه · صنف ساكن

`Parse(json)` لجواب القائمة.

#### `TournamentsOptions`
الملف نفسه · صنف مختوم

`Site:Tournaments:*`: `Enabled` و`Prefix` و`ReportPrefix` و`ArabicDigits`.

#### `TournamentPages`
`src/WebApi.Modules.Site.UseCases/Tournaments/TournamentPages.cs` · صنف ساكن

الصفحات الاربع وثائق HTML كاملة: `List` و`Tournament` و`Team` و`Match`، مع `JsonLd` (`SportsEvent` للبطولة ومبارياتها ومسار التنقل) و`LinkTeams` و
`LinkMatches` (اسماء الفرق والنتائج تصير روابط) و`IsArabic`. و`Csp` سياسة الصفحة الافتراضية. يستدعيه `SitePages`.

## Infrastructure

المشروع `src/WebApi.Modules.Site.Infrastructure`.

### الجذر

#### `InfrastructureServiceExtensions`
`src/WebApi.Modules.Site.Infrastructure/InfrastructureServiceExtensions.cs` · صنف ساكن

`AddInfrastructureServices()` تسجل DbContext المستاجر، واحداث التكامل بالمصدر `site`، والحالة، وعميل HTTP، وكل مصدر (ومنها `TournamentsSiteSource` و`ModulePagesSiteSource`)، وذاكراتها
وقراءها. يستدعيه `ServiceConfigs`.

### Data

#### `SiteDbContext`
`src/WebApi.Modules.Site.Infrastructure/Data/SiteDbContext.cs` · صنف مختوم، `TenantDbContext`

المخطط `site` في قاعدة بيانات كل مستاجر. المجموعات: `CacheStamps` و`PublicationStates` و`FormatPolicies`، مع صندوقي الوارد
والصادر لاحداث التكامل من المنصة. الترحيلات موجودة ل PostgreSQL وSQL Server وMySQL وOracle.

#### `SiteDesignTimeFactory`
`src/WebApi.Modules.Site.Infrastructure/Data/SiteDesignTimeFactory.cs` · صنف داخلي مختوم

ينشئ `SiteDbContext` ل `dotnet ef` عند اضافة الترحيلات. لا يستخدم وقت التشغيل.

#### `SiteState`
`src/WebApi.Modules.Site.Infrastructure/Data/SiteState.cs` · صنف مختوم، scoped

ينفذ `ISiteState` و`ICacheStamps` فوق `SiteDbContext`. يجهز التغييرات ولا يحفظها بنفسه. يستدعيه معالجات الاحداث ومستخدمو `SiteCache` و`SitePages`.

### Data/Config

#### `CacheStampConfiguration`
`src/WebApi.Modules.Site.Infrastructure/Data/Config/SiteConfigurations.cs` · صنف مختوم

تعيين EF ل `CacheStamp`: الجدول `cache_stamps`، وفهرس فريد على `TenantId`.

#### `PublicationStateConfiguration`
الملف نفسه · صنف مختوم

تعيين EF ل `PublicationState`: الجدول `publication_states`، فريد على المستاجر والمعرف العام، و`Version` رمز تزامن.

#### `FormatPolicyConfiguration`
الملف نفسه · صنف مختوم

تعيين EF ل `FormatPolicy`: الجدول `format_policies`، واطوال الاعمدة، وفهرس فريد على `TenantId`.

### Http

#### `SiteHttpClient`
`src/WebApi.Modules.Site.Infrastructure/Http/ContentSiteSource.cs` · صنف مختوم، singleton

`HttpClient` الوحيد في الوحدة: بلا كوكيز وبلا تحويلات، ومهلته من `Site:RequestTimeoutSeconds`، واجوبته محدودة ب `MaxResponseBytes`
(8 ميغابايت). `SendAsync(...)` يضيف `X-Tenant`، ويحل العناوين نسبة الى `Site:ApiBaseUrl`، ويرمي `SiteSourceException` حين لا يضبط
العنوان او يفشل الاستدعاء. يستخدمه كل صنف في هذا المجلد.

#### `ContentSiteSource`
الملف نفسه · صنف مختوم، scoped

ينفذ `ISiteSource` فوق `/api/content/public/...` و`/api/contentdesigner/render/...`. يحول JSON المصدر الى نماذج `SiteModels.cs`
ويقرر ما هو "غير موجود" وما هو فشل.

فيه السجلات الخاصة التي تفك تسلسل JSON من Content، وكل منها بالحقول التي تقراها Site فقط: `PostWire` (منشور) و`ResolvedWire`
(جواب `resolve`) و`AddressWire` (اللغة والمسار) و`SubjectWire` (مصطلح او مفهوم) و`ListItemWire` و`ListWire` (صفحة من قائمة عامة) و
`ItemWire` و`PageWire` (صفحة من كل المنشورات).
ومن سجلاته ايضا `LinkWire` (رابط مؤلف) و`KindWire` (نوع منشور) و`AuthorWire` (مؤلف المنشور: الاسم والمعرف).

#### `AdsSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/AdsSiteSource.cs` · صنف مختوم، scoped

ينفذ `IAdsSource` فوق `/api/ads/public/...`. يرفض تمرير مسار لا يقبله `AdsForward.IsAllowed`. ولا يتبع تحويلا الا لطلب `GET`، والى اصل البوابة
نفسها فقط، وحتى `MaxRedirects` (3) مرات؛ وكل تحويل اخر يجيب 502.

#### `AudienceSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/AudienceSiteSource.cs` · صنف مختوم، scoped

ينفذ `IAudienceSource` فوق `/api/audience/public/...`، دون تخزين مؤقت. فيه السجل الخاص `WordingWire`، شكل JSON لجواب نصوص الموافقة.

#### `ReadersAppLinkFiles`
`src/WebApi.Modules.Site.Infrastructure/Http/ReadersAppLinkFiles.cs` · صنف مختوم، scoped

ينفذ `IAppLinkFiles` فوق `{Site:ReadersApiUrl}/.well-known/{file}`، ويرسل مضيف الموقع في الترويسة المسماة بالثابت `SiteHeader` (`X-Readers-Site`).

#### `SeoSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/SeoSiteSource.cs` · صنف مختوم، scoped

ينفذ `ISiteSeo` فوق `/api/seo/site/...`. فيه السجلات الخاصة `SettingsWire` و`RedirectsWire` و`ProfileWire` و`HeadWire` للملفات
`settings.json` و`redirects.json` و`profile.json` و`head.json`.

#### `SiteTemplatesSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/SiteTemplatesSiteSource.cs` · صنف مختوم، scoped

ينفذ `ISiteTemplatesSource` فوق `/api/sitetemplates/public/page`.

#### `WidgetsSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/WidgetsSiteSource.cs` · صنف مختوم، scoped

ينفذ `IWidgetsSource` فوق `/api/widgets/public/page`.

#### `TournamentsSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/TournamentsSiteSource.cs` · صنف مختوم، scoped

ينفذ `ITournamentsSource` فوق `/api/tournament/public/tournaments...` و`/api/tournament/public/reports/{id}/match`، مع `lang` و`digits=arabic`
للارقام العربية. 404 او 401 يعني "لا شيء هنا"، واي حالة غير 200 ترمي `SiteSourceException`.

#### `ModulePagesSiteSource`
`src/WebApi.Modules.Site.Infrastructure/Http/ModulePagesSiteSource.cs` · صنف مختوم، scoped

ينفذ `IModulePagesSource` فوق نقطة الوحدة نفسها (`GET` مع `lang` و`base` و`path` و`page` و`query`؛ و`POST` بجسم JSON `{ "fields": { ... } }`).
404 او 401 يعني "لا شيء هنا". يحلل الجواب بـ `ModulePage.Parse` ويمرر المجلد فقط حين تقبل النماذج.

## Web

المشروع `src/WebApi.Modules.Site.Web`، تجميع الدخول.

### الجذر

#### `SiteModule`
`src/WebApi.Modules.Site.Web/SiteModule.cs` · صنف مختوم، `IRuntimeModule`

جذر التركيب الذي تحمله المنصة. `Manifest` فيه المعرف `site` والاصدار `0.1.0` والاعدادات الافتراضية والاشتراكات في الاحداث، دون
صلاحيات. `ConfigureServices` يستدعي `ServiceConfigs.AddServiceConfigs`.

#### `SiteRoutes`
`src/WebApi.Modules.Site.Web/SiteRoutes.cs` · صنف مختوم، `ICarterModule`

وحدة Carter الوحيدة. تسجل `PublicPage` و`ModulePagePost` و`AudienceProxy` و`AdsProxy` تحت `/api/site`.

#### `PublicPage`
`src/WebApi.Modules.Site.Web/PublicPage.cs` · صنف ساكن

يسجل `GET` و`HEAD /web/{**path}` المجهولين، ويبني `SiteRequest` من طلب HTTP، ويرجع `PublicResult`.

#### `PageLanguage`
الملف نفسه · صنف جزئي ساكن

`Of(html)` يقرا `lang` من عنصر `<html>` للصفحة، لترويسة `Content-Language`. يستخدمه `PublicResult`.

#### `PublicResult`
الملف نفسه · صنف مختوم، `IResult`

يكتب `SiteResponse` بوصفه HTTP: الحالة و`Cache-Control` و`Vary` و`X-Robots-Tag` و`Referrer-Policy` وCSP و`Retry-After` مع 503، وETag مع معالجة 304.

#### `SiteBaseUrl`
`src/WebApi.Modules.Site.Web/SiteBaseUrl.cs` · صنف ساكن

يحسب عناوين الطلب: `Of(setting, tenant, request)` للعنوان الاساسي المطلق للموقع، و`RequestHost(request)` و`RequestScheme(request)` من
`X-Forwarded-Host` و`X-Forwarded-Proto`. يستدعيه `PublicPage`.

#### `AdsProxy`
`src/WebApi.Modules.Site.Web/AdsProxy.cs` · صنف ساكن

يسجل `GET /web/_ads/floors` و`GET /web/_ads/currency.json` و`POST /web/_ads/analytics` و`POST /web/_ads/house` و`POST /web/_ads/house-events` و
`GET /web/_ads/plan` و`POST /web/_ads/video-events` و`GET /web/_ads/media/{id:int}` ويمررها عبر `IAdsSource`، مع الترويسات في
`Site:Ads:ForwardHeaders`. فيه الصنف الخاص `ForwardedResult` (`IResult`) الذي يكتب `AdsReply`.

#### `ModulePagePost`
`src/WebApi.Modules.Site.Web/ModulePagePost.cs` · صنف ساكن

يسجل `POST /web/{**path}`: نموذج يرسل الى صفحة وحدة. `IsSameSite(origin, secFetchSite, requestHost)` يرفض ارسالا من موقع اخر (403)، والجسم يجب ان يكون
`application/x-www-form-urlencoded` (415) حتى `MaxBodyBytes` 16 كيلوبايت (413)، و`Fields(...)` ترجع null (400) لحقول كثيرة او طويلة. يبني `SiteRequest`
ويستدعي `SitePages.PostAsync`؛ ولا يمرر من طلب القارئ غير الحقول.

#### `AudienceProxy`
`src/WebApi.Modules.Site.Web/AudienceProxy.cs` · صنف ساكن

يسجل طلبات `/web/_audience/...` الاربعة ويمررها عبر `IAudienceSource`، مع اضافة ترويسة عنوان القارئ. فيه صنفه الخاص
`ForwardedResult` (`IResult`) الذي يكتب `AudienceReply` مع `Cache-Control: no-store`.

### Configurations

#### `ServiceConfigs`
`src/WebApi.Modules.Site.Web/Configurations/ServiceConfigs.cs` · صنف ساكن

`AddServiceConfigs(services, settings)` يربط `SiteOptions`، ويستدعي `AddInfrastructureServices`، ويسجل خدمات حالات الاستخدام ومعالجات
احداث التكامل. يستدعيه `SiteModule`.
