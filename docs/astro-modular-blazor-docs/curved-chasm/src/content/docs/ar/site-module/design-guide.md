---
title: تغيير تصميم الموقع
description: "دليل المطور لشكل الموقع العام: من اين يأتي HTML و CSS، وما يمكن تغييره بلا كود، واي الملفات تعدل."
sidebar:
  order: 5
---

ليس لـ Module.Site قالب واحد. كل نوع من الصفحات يأخذ HTML من مكان مختلف، لذلك اول خطوة في اي تغيير للتصميم هي ان تعرف **من يرسم الصفحة التي تنظر اليها**. هذه الصفحة تشرح ذلك ثم تمر على التغييرات المعتادة.

انظر ايضا: [نظرة عامة](/ar/site-module/)، [كيف يعمل](/ar/site-module/how-it-works/)، [الفئات](/ar/site-module/classes/)، [استخدام الوحدة](/ar/site-module/using/)، [الاستعلام عن المنشورات](/ar/site-module/querying-posts/).

المسارات التي تبدأ بـ `src/` او `tests/` موجودة في مستودع `ModularBlazor.Module.Site` ما لم تذكر وحدة اخرى.

## من اين يأتي HTML و CSS

| ما تراه | HTML من | CSS من |
| --- | --- | --- |
| الرئيسية وصفحات الاقسام والوسوم والمؤلفين وانواع المنشورات: الترويسة والعنوان والشبكة والترقيم | `DefaultTemplate.List` في `src/WebApi.Modules.Site.UseCases/Pages/DefaultTemplate.cs` | الثابتان `Css` و `ListCss` في الملف نفسه، مضمنين في الصفحة |
| كل بطاقة داخل هذه القوائم | Content، الذي يرسم **عرض القائمة** لنوع المنشور (`Site:ListDisplay`، وافتراضيا `card`) عبر DynamicFields | CSS الصفحة (`ListCss` ينسق `.site-list`)؛ العرض يكتب الترميز فقط |
| صفوف صفحة يخططها قالب [SiteTemplates](/ar/modules/site-templates/) | `DefaultTemplate.List` (فرع الترتيب)، للرئيسية والاقسام والوسوم | `Css` و`ListCss` و`LayoutCss`، ومعها `WidgetCss` حين تظهر منطقة مربعات |
| منشور **له** تصميم منشور في Content Designer | `GET /api/contentdesigner/render/{publicId}` (Module.ContentDesigner) | `ContentDesigner:Stylesheets`، وافتراضيا ملفا MudTail الاساسي والتحريري |
| منشور **له** تصميم منشور فيه `format` | رسم Content لذلك العرض `full-*`، ويقدم عبر مسار الرسم في Content Designer | كما رسم |
| منشور **بلا** تصميم منشور | `DefaultTemplate.Post` | `Css`، ومعه `WidgetCss` اذا كان في الصفحة ودجات |
| صفحة AMP لمنشور له تصميم | `GET /api/contentdesigner/render/{publicId}/amp` | `<style amp-custom>` مولد، ملون بهوية المستأجر (`GET /api/branding`) |
| صفحة AMP لمنشور بلا تصميم | `DefaultTemplate.Post` مع `amp: true` | `Css` داخل `<style amp-custom>` |
| نسخ `?format={key}` | `GET /api/content/public/{publicId}/render?display={key}` من Content | كما رسمت |
| صفحات 404 و 410 و 503 | `DefaultTemplate.Message` | `Css` |
| صفحات النشرة البريدية | `AudiencePages.Render` في `Pages/AudiencePages.cs` | تنسيقها الخاص في ذلك الملف |
| مسار التنقل وشريط بيئة التجربة | `PageInjection` في `Pages/PageInjection.cs`، يضاف الى اي صفحة | تنسيق مضمن يكتبه `PageInjection` |
| الودجات | اجزاء HTML جاهزة من Module.Widgets، يضعها `DefaultTemplate` او `WidgetMarkers` | `WidgetCss` في صفحات الموقع نفسه؛ و CSS التصميم في الصفحات المصممة |
| الاعلانات | اماكن فارغة يضيفها `AdsInjection` (و `AdsMarkers` للصفحات المصممة) | تملأ في المتصفح بإضافة الاعلانات في MudTail |

اولوية رسم صفحة المنشور للويب موجودة في `SitePages.RenderAsync`:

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

فشل الراسم لا يعيد الصفحة ابدا الى القالب الافتراضي. اذا رأيت القالب البسيط على منشور يفترض ان يكون مصمما، فمسار الرسم اجاب 404 او 401: تأكد ان التصميم منشور لذلك المستأجر.

## بلا كود ام بكود

| التغيير | كود؟ | اين |
| --- | --- | --- |
| تخطيط صفحة منشور واحد، لكل جهاز ولـ AMP | لا | استوديو Content Designer: `/contentdesigner/studio/{postId}` (صلاحية `contentdesigner.arrange` ثم `contentdesigner.publish`) |
| التخطيط الاول للتصاميم الجديدة لنوع منشور | لا | قالب مستند افتراضي في Content Designer (`contentdesigner.templates`) |
| شكل كتلة او حقل في كل الصفحات المصممة | لا | عرض الحقل في DynamicFields (`dynamicfields.displays`) |
| ما تحتويه بطاقة القائمة | لا | العرض `card` لنوع المنشور في DynamicFields |
| اي عرض قائمة يستخدمه الموقع | لا | `Site:ListDisplay` في صفحة Host Modules |
| عدد المنشورات في صفحة القائمة | لا | `Site:ListPageSize` |
| صيغ القراءة المتاحة | لا | اعدادات الموقع في Module.Readers، او `Site:Formats:*` |
| اي الودجات تظهر في اي المناطق | لا | [Widgets](/ar/modules/widgets/) |
| الصفوف والقوائم الثابتة وكتل النص في الرئيسية والاقسام والوسوم | لا | [SiteTemplates](/ar/modules/site-templates/) (`sitetemplates.manage`) |
| صفحة لنوع منشور (`/{language}/{urlPrefix}`) | لا | Module.Content، صفحة قائمة نوع المحتوى |
| اوراق الانماط للصفحات المصممة | لا | `ContentDesigner:Stylesheets` |
| الوان وخط صفحات AMP المصممة | لا | هوية المستأجر (branding) |
| اسم الموقع وعناوين واوصاف صفحات القوائم | لا | اعدادات Module.Seo (ومن دونها يستخدم اسم المستأجر) |
| الوان او خط صفحات القوائم والمنشورات غير المصممة | **نعم** | `DefaultTemplate.Css` و `ListCss` |
| ترويسة صفحات القوائم | **نعم** | `DefaultTemplate.List` |
| بنية صفحة منشور غير مصمم | **نعم** | `DefaultTemplate.Post` |
| الكلمات التي يكتبها الموقع بنفسه (الرئيسية، السابق، الصفحة غير موجودة) | **نعم** | `Pages/SiteText.cs` |
| نوع جديد من الروابط | **نعم** | `Pages/SitePages.cs` |
| شكل او مكان مسار التنقل | **نعم** | `Pages/PageInjection.cs` |
| اين توضع اماكن الاعلانات التلقائية | **نعم** | `Pages/AdsInjection.cs` (الصفحات المصممة تستطيع وضع كتل اعلان بلا كود) |

## مثال 1: تغيير الالوان

الرئيسية وصفحات الاقسام والوسوم والمنشورات غير المصممة تشترك في نص واحد هو `DefaultTemplate.Css`. لاعطاء الروابط والصفحة لون الهوية عدله:

```csharp
private const string Css =
    "body{margin:0;font:1.125rem/1.7 system-ui,-apple-system,'Segoe UI',Tahoma,Arial,sans-serif;color:#1b1b1b;background:#fffdf8}" +
    "a{color:#0b5d4b}" +
    // ... the other rules stay ...
    "@media (prefers-color-scheme:dark){body{color:#eee;background:#121212}.meta{color:#aaa}.summary{color:#ccc}a{color:#7fd8c3}}";
```

انتبه الى التالي:

- غير قواعد `prefers-color-scheme:dark` مع قواعد الوضع الفاتح. لـ `ListCss` و `WidgetCss` قواعد داكنة خاصة بهما.
- هذا يترجم داخل الوحدة. كل مستأجر يشغل هذا البناء يحصل على الالوان نفسها؛ لا يوجد اعداد لون لكل مستأجر لهذه الصفحات.
- الصفحات المصممة لا تستخدم هذا النص.
- حدث الملفات المرجعية (انظر [طريقة الاختبار](#طريقة-الاختبار)): ال CSS جزء منها.

## مثال 2: تغيير الخط

لخط من خطوط النظام، عدل اختصار `font:` في `Css` كما سبق.

**خط الويب** يحتاج خطوة اضافية، لان الصفحات ترسل Content-Security-Policy صارما:

| السياسة | تستخدمها | الخطوط المسموحة اليوم |
| --- | --- | --- |
| `DefaultTemplate.ListCsp` | الرئيسية والاقسام والوسوم | `font-src 'self' data:` |
| `DefaultTemplate.PageCsp` | المنشورات غير المصممة وصفحات الخطأ | لا شيء (`default-src 'none'` بلا `font-src`) |
| `FormatScript.PageCsp(...)` | المنشورات غير المصممة مع تشغيل اختيار الصيغة | راجع `Formats/FormatScript.cs` |
| `AdsInjection.Csp(...)` | المنشورات غير المصممة اثناء ظهور الاعلانات | راجع `Pages/AdsInjection.cs` |
| `DefaultTemplate.AmpCsp` | صفحات AMP غير المصممة | لا شيء |

اذن خط مستضاف عندك يحتاج:

1. ان يقدم من مسار تمرره البوابة على نطاقات الموقع (مثلا تحت `/_content/**` الذي تمرره البوابة بالفعل)؛
2. قاعدة `@font-face` في `Css`؛
3. اضافة `font-src 'self'` الى **كل** سياسة ويب تنطبق مما سبق، والا سيعمل في القوائم ويفشل بصمت في المنشورات (او يعمل حتى يتم تشغيل الاعلانات).

## مثال 3: تغيير الترويسة

صفحات القوائم وحدها لها ترويسة. تكتب في `DefaultTemplate.List` بداية من `<header class="site-head">`: اسم الموقع ثم مبدل اللغة. لاضافة شعار نصي تحت الاسم:

```csharp
html.Append("<header class=\"site-head\"><a class=\"site-name\" href=\"").Append(Encode(page.HomeHref)).Append("\">")
    .Append(Encode(page.SiteName)).Append("</a>")
    .Append("<span class=\"site-tagline\">").Append(Encode(text.Tagline)).Append("</span>");
```

1. اضف `public string Tagline { get; init; } = "";` الى `SiteText` واملأها في النسختين `English` و `Arabic` **معا**. (السطر `var text = SiteText.For(page.Culture);` موجود بالفعل فوق هذا مباشرة.)
2. اضف قاعدة `.site-tagline{...}` الى `ListCss`.
3. رمز كل قيمة بـ `Encode`. لا شيء في هذا القالب ترميز موثوق الا ما رسمه Content من قبل.
4. شغل الاختبارات وحدث الملفات المرجعية الثمانية.

صفحات المنشورات بلا ترويسة: تبدأ بمسار التنقل (يضيفه `PageInjection`)، وفي غير المصممة بمبدل اللغة. ترويسة هناك تعني تعديل `DefaultTemplate.Post` للمنشورات غير المصممة، وتعديل التصاميم او القوالب للمصممة.

## مثال 4: تغيير تخطيط صفحة المنشور

حدد اولا اي صفحة منشور تقصد.

**منشور واحد مصمم.** بلا كود: افتح الاستوديو، رتب عرض Mobile (ويمكن لـ Tablet و Desktop و AMP ان تتبعه او يكون لكل منها تصميمه)، افحص ثم انشر.

**كل المنشورات القادمة من نوع معين.** بلا كود: رتب منشورا، احفظه قالب مستند واجعله الافتراضي للنوع. التصاميم الموجودة بالفعل لا تتغير.

**المنشورات غير المصممة.** بكود، في `DefaultTemplate.Post`. الدالة تكتب بالترتيب: الرأس، مبدل اللغة، `<h1>`، سطر التاريخ، الملخص، قيم النص، الكتل، ثم ودجات `post.after-body` والشريط الجانبي. مثلا لاظهار الملخص فوق التاريخ انقل السطر

```csharp
if (summary is not null) html.Append("<p class=\"summary\">").Append(Encode(summary)).Append("</p>");
```

الى ما قبل جملة `var date = ...`. قيدان:

- الدالة نفسها ترسم صفحة AMP (`amp == true`)، فافحص الاثنتين.
- `AdsInjection` يضع `top-banner` بعد `<h1>` المقال ويعد فقرات اول `<article>` لاماكن الاعلان داخل المقال، دون سطر التاريخ والملخص. شغل `AdsInjectionTests` بعد نقل العناصر.

القالب الافتراضي **لا يعرض صورا ولا وسائط** عن قصد: المستند المنشور يصل بلا تعريفات حقوله، فلا تطبع الا القيم التي هي نص بالتأكيد. انشر تصميما للمنشورات التي تحتاج صورا.

## مثال 5: تغيير بطاقات القائمة

ثلاثة مستويات، من الاسهل الى الاكثر عملا.

1. **اختر عرضا اخر.** اضبط `Site:ListDisplay` على `teaser` او `list-item` (عروض القوائم الجاهزة)، او على مفتاح عرض قائمة انشأه المستأجر.
2. **غير ما يظهره العرض.** في DynamicFields افتح العرض `card` لنوع المنشور، عدل شجرته (مثلا احذف الملخص او انقل الصورة)، احفظ المسودة وانشرها. كرر ذلك لكل نوع منشور يظهر في قوائمك: العرض يخص حقلا واحدا.
3. **غير الشبكة حول البطاقات.** هذا بكود: القاعدة `.site-list` في `DefaultTemplate.ListCss` شبكة اعمدتها `minmax(16rem,1fr)`. لبطاقات اعرض:

```csharp
".site-list{list-style:none;margin:1.5rem 0;padding:0;display:grid;gap:2rem;grid-template-columns:repeat(auto-fill,minmax(22rem,1fr))}" +
```

عندما يعيد Content عنصرا بلا HTML، يرسم `DefaultTemplate.List` عنصر `<article>` بسيطا فيه رابط `<h2>` والملخص. عدل هذا الفرع ايضا اذا غيرت ترميز البطاقات نفسه.

## مثال 6: اضافة نوع صفحة جديد

قبل كتابة الكود تأكد انها تحتاج ان تكون نوعا جديدا. صفحة "من نحن" قد تكون ببساطة منشورا من نوع بادئة رابطه `pages` مثلا: يقدم على `/en/pages/about` بلا اي تغيير.

اذا كانت فعلا نوعا جديدا من الروابط، فالتوجيه في `SitePages.AnswerAsync`. الترتيب مهم: **اي مسار من جزئين `/{language}/{something}` هو صفحة قسم بالفعل** (او صفحة نوع منشور ان لم يكن هناك منشورات)، فأي مسار جديد من جزئين يجب ان يطابق قبل كتلة صفحات القوائم.

هيكل لصفحة `/{language}/colophon`:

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

ثم:

- اضف الكلمتين الى `SiteText` بالانجليزية والعربية؛
- تذكر ان قسما رابطه `colophon` لن يكون الوصول اليه ممكنا بعدها؛
- قرر الرابط القانوني و `hreflang` وهل تدخل خريطة الموقع (خرائط الموقع تأتي من Content او Module.Seo ولن تذكرها)؛
- اضف اختبارات بجانب `ListPageTests`، ومنها الشرطة الاخيرة وتحويل اللغة المكتوبة بحروف كبيرة.

هذه المقاطع مكتوبة على اساس المصدر ولم تترجم.

## من اليمين الى اليسار

- قيمة `<html dir>` تأتي من `SiteText.DirectionOf(culture)`: `rtl` لـ `ar` و `he` و `fa` و `ur` و `ps` و `sd` و `ug` و `yi` و `dv` و `ckb`.
- CSS القالب يستخدم الخصائص المنطقية (`margin-inline` و `padding-inline-start` و `border-inline-start` و `text-align:start`)، لذلك تنعكس العربية بلا ورقة انماط ثانية. ابق القواعد الجديدة منطقية: لا `left` ولا `right` ولا `margin-left`.
- التواريخ الرقمية معزولة بـ `dir="ltr"` على عنصر `<time>`.
- كلمات الموقع نفسه موجودة بالانجليزية والعربية فقط: `SiteText.For` يعيد العربية لـ `ar*` والانجليزية لكل لغة اخرى. اضافة الفرنسية تعني نسخة ثالثة من `SiteText` وتوسيع `For`.
- لصفحات القوائم ملفات مرجعية في الاتجاهين. اقرأ فرق `.ar.html` بالعناية نفسها التي تقرأ بها `.en.html`.

## فخاخ التخزين المؤقت

عندما "لا يظهر" التغيير، يكون السبب عادة احد هذه.

| العرض | السبب | ما تفعله |
| --- | --- | --- |
| تغيير الكود لا يظهر | ملف DLL الوحدة لم يستبدل | ابن `WebApi.Modules.Site.Web` وارفعه وفعله من صفحة Host Modules |
| مراجعة العرض الجديدة لا تظهر في القوائم | Site يخزن اجابات Content لمدة `Site:CacheSeconds` (60) ولا يشترك في `dynamicfields.display-published.v1`؛ ولـ DynamicFields ايضا تخزين للعروض | انتظر، او اجعل `Site:CacheSeconds` صفرا اثناء العمل |
| تغيير قالب كتلة او اعداد في Content Designer لا يظهر | Content Designer يخزن الصفحات المرسومة `ContentDesigner:RenderCacheMinutes` (10) ولا يعلن حدثا لهذه التغييرات | انتظر، او اجعلها صفرا اثناء العمل |
| لون هوية جديد لا يظهر في صفحة AMP | Content Designer يحتفظ بالهوية 5 دقائق | انتظر |
| التصميم المنشور يظهر فورا والاعداد لا | احداث النشر والتصميم والودجات تعطي المستأجر ختم تخزين جديدا؛ تغييرات الاعدادات لا تفعل | انتظر `CacheSeconds` |
| نسخة اخرى من الخادم ما زالت تعرض القديم | كل نسخة تعيد قراءة الختم كل `Site:StampCheckSeconds` (2) | انتظر ثواني |
| المتصفح او CDN يعرض القديم | `Site:BrowserCacheSeconds` اكبر من صفر يسمح لهما بإعادة الاستخدام دون سؤال | ابقها صفرا اثناء العمل |
| `304` في تبويب الشبكة | ال ETag هو تجزئة الجسم؛ الجسم نفسه يعني ETag نفسه | لا شيء: الجسم المتغير يحصل على ETag جديد |
| تغيير سطح المكتب لا يظهر في محاكي الهاتف او العكس | التصميم الذي له صفحات لكل عرض يختار بـ `Sec-CH-UA-Mobile` و user agent (`DeviceViews.Pick`)، وكل عرض يخزن وحده | اختبر بال client hint و user agent الصحيحين |
| CDN يقدم صفحة الهاتف لسطح المكتب | هذه الصفحات ترسل `Vary: Sec-CH-UA-Mobile, User-Agent`؛ وعلى ال CDN ان يحترمه | اضبط ال CDN ليحترم `Vary` |

## طريقة الاختبار

استعادة الحزم تحتاج رمزا فيه `read:packages` في متغير البيئة `GITHUB_PACKAGES_TOKEN`.

```bash
dotnet test ModularBlazor.Module.Site.slnx
```

اختبارات الوحدة فقط، وفيها كل اختبارات الرسم:

```bash
dotnet test tests/WebApi.Modules.Site.UnitTests
```

فئات اختبار مفيدة، تحت `tests/WebApi.Modules.Site.UnitTests/Pages/`:

| غيرت | شغل |
| --- | --- |
| صفحات القوائم، الترويسة، `ListCss` | `ListPageTests` |
| صفحة منشور غير مصمم | `DefaultTemplateTests` و `PostPageTests` و `PostJsonLdTests` |
| AMP | `AmpTests` |
| صفحات لكل عرض | `DeviceViewTests` |
| الصيغ | `FormatPageTests` |
| مواضع الاعلانات | `AdsInjectionTests` و `AdsMarkersTests` و `AdsTagsTests` |
| الودجات | `WidgetsTests` |
| تخطيط القوالب | `TemplateTests` |
| سكربت مشغل الفيديو | `VideoScriptTests` |
| مسار التنقل و `noindex` | `BreadcrumbAndIndexingTests` |

```bash
dotnet test tests/WebApi.Modules.Site.UnitTests --filter "FullyQualifiedName~ListPageTests"
```

### الملفات المرجعية (golden files)

الرئيسية وصفحة القسم وصفحة الوسم بالانجليزية والعربية، وصفحة رئيسية يخططها قالب، تقارن بثمانية ملفات في
`tests/WebApi.Modules.Site.UnitTests/Golden/` (`home.en.html` و `home.ar.html` و `section.*.html` و `tag.*.html` و
`home-template.*.html`). بعد تغيير مقصود، اعد توليدها و**اقرأ الفرق**:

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

ما دام `UPDATE_GOLDEN` يساوي `1` فالمقارنة متخطاة، فأزله وشغل الاختبارات مرة اخرى قبل الالتزام.

الاختبارات تستخدم مصادر مزيفة. لا تخبرك بشيء عن شكل صفحة مصممة ولا عن عرض عدلته في DynamicFields: افحص ذلك في المتصفح، باللغتين، بعرض هاتف وعرض سطح مكتب.
