---
title: المختبر المحلي
description: تشغيل خادم الإعلانات على جهاز واحد، من ساحة تجربته أو داخل مختبر الموقع الكامل مع خادم Prebid الخاص بنا ومزايد وهمي، وفحوص Playwright التي تقوده.
sidebar:
  order: 11
---

هناك طريقتان لتشغيل خادم الإعلانات محليا. كلتاهما Aspire AppHost تبني المنصة من نسخة `ModularBlazor.Platform` بجوار
الوحدة.

| المختبر | استخدمه لـ | فيه |
| --- | --- | --- |
| **ساحة تجربة الوحدة** (`playground/` في مستودع خادم الإعلانات) | العمل على الوحدة: صفحات الإدارة والواجهة والإعدادات | PostgreSQL والهوية وWebApi واحد وعميل Blazor |
| **مختبر الموقع** (`samples/SeoFlow/playground` في `ModularBlazor.Samples`) | رؤية الإعلانات في صفحات عامة حقيقية، والمزايدة المسبقة من أولها إلى آخرها | كل ما سبق، مع Content وSite وبوابة الموقع وخادم Prebid ومزايد وهمي |

كلاهما يستخدم منافذ مختبر المنصة (الهوية 5090، والواجهة 5080، والعميل 5070)، فـ**أوقف مختبر المنصة وأي ساحة تجربة
أخرى أولا**.

## ساحة تجربة الوحدة

```
<workspace>/Platform               git clone https://github.com/soft-square-net/ModularBlazor.Platform Platform
<workspace>/Modules.Ads.Server     مستودع خادم الإعلانات
```

(لمكان آخر: `--property:PlatformRoot=<path>/`.) من مستودع خادم الإعلانات:

```powershell
dotnet run --project playground --launch-profile dev
```

| الملف | ما يفعله |
| --- | --- |
| `dev` (الافتراضي) | يحمل WebApi الوحدة مباشرة من ناتج بنائها (`Modules:Local` و`ClientModules:Local`، في التطوير فقط)، مثبتة ومفعلة عند البدء. يعيد مراقبان البناء عند الحفظ؛ ويبدل WebApi بناء الخادم دون إعادة تشغيل، وتعيد الصفحة المفتوحة تحميل وحدة العميل في مكانها (في نحو 5 إلى 8 ثوان) |
| `install` | تبدأ المنصة **دون** الوحدة كما في الإنتاج. ارفع `playground/out/ads.zip` في http://localhost:5070/host-modules وفعله، ثم ملفي dll في `playground/out/client/` في http://localhost:5070/client-modules، عميل الواجهة أولا |

للبناء في بيئة التطوير بدل المراقبين: `dotnet run --project playground --launch-profile dev -- --Playground:Watch=false`.

في التطوير تزرع المنصة المستأجرين `acme` و`globex`. وتمنح ساحة التجربة في `acme`:

| الحساب | يحصل على |
| --- | --- |
| `acme-admin@modular.local` | `ads.*` |
| `editor@modular.local` | `ads.posts` |

كلمات مرورها في `WebApi.Identity.Server/appsettings.Development.json` في المنصة. سجل الدخول في
http://localhost:5070 بحساب `acme-admin@modular.local` وافتح **الإعلانات**. والواجهة قابلة للتصفح في
http://localhost:5080/scalar. تبقى البيانات في وحدة تخزين Docker `ads-playground-data` وفي `playground/.data`؛ احذفهما
للبدء من جديد.

## مختبر الموقع مع خادم Prebid ومزايد وهمي

:::caution[ربط محلي لم يرفع بعد]
خيارا خادم الإعلانات وخادم Prebid في مختبر الموقع، والمزايد الوهمي، وفحوص Playwright للإعلانات أدناه موجودة في نسخة
Samples محلية (الفرع `e2e/g1-ads`) **ولم ترفع**. اطلبها، أو أعد إنشاءها من هذه الصفحة، حتى تصل إلى
`ModularBlazor.Samples`.
:::

ابن مستودع خادم الإعلانات أولا (Debug). ثم شغل ساحة SeoFlow مع:

| الخيار | يفعل |
| --- | --- |
| `Playground:Ads=<نسخة خادم الإعلانات>` | يحمل الوحدة من `src/…Web/bin/Debug/net10.0` وأجزاء عميلها؛ ويشغل `Site:Ads:Enabled`؛ ويمنح `ads.*` لـ`acme-admin@modular.local` |
| `Playground:Pbs=true` | يشغل أيضا خادم Prebid والمزايد الوهمي وبوابة الطلبات المخزنة (يحتاج `Playground:Ads`) |

```powershell
dotnet run --project samples/SeoFlow/playground --launch-profile dev -- --Playground:Ads=D:/src/Modules.Ads.Server --Playground:Pbs=true
```

ويجيب الموقع نفسه على http://localhost:5085.

### خادم Prebid والمزايد الوهمي

| الجزء | المنفذ | ما هو |
| --- | --- | --- |
| `prebid-server` | 5100 | PBS-Go في حاوية (الصورة `prebid-server:lab`) |
| المزايد الوهمي | 5102 | بديل لـSSP. يوجه إليه محول `sovrn` في PBS |
| `pbs-stored` | 5103 | مسار YARP يمرر `/stored` إلى `/api/ads/internal/pbs/stored` مضيفا `X-Tenant: acme` و`X-Pbs-Token` |

- **لا توجد صورة PBS عامة.** ابن واحدة من مصدر إصدار Prebid Server (v3.30.0) بملف `pbs.lab.Dockerfile` الخفيف:
  `docker build -f pbs.lab.Dockerfile -t prebid-server:lab .`، في `Playground:PbsSource` (افتراضيا
  `<workspace>/../_vendor`).
- رمز PBS في المختبر `lab-pbs-token`، مضبوطا سرا للمضيف `Modules:Settings:ads:Ads:Pbs:Token`.
- إعدادات PBS المستخدمة: `PBS_STORED_REQUESTS_HTTP_ENDPOINT` (البوابة)، و`PBS_ADAPTERS_SOVRN_ENDPOINT` (المزايد
  الوهمي)، و`PBS_GDPR_DEFAULT_VALUE=0`. ولا يشغل Prebid Cache: العروض المصورة لا تحتاجه.
- في إعدادات الإعلانات أضف مزايد خادم برمز `sovrn`، وعنوان PBS `http://localhost:5100`، وشغل المزايدة المسبقة.

**المزايد الوهمي** يجيب طلب OpenRTB 2.5 من PBS بعرض banner واحد لكل imp، بأول مقاس فيه. ومادته الإعلانية تقول إنه
وهمي. تحكم فيه أثناء عمله:

| النداء | يفعل |
| --- | --- |
| `GET /_control?cpm=1.2&delayMs=0&mode=bid` | يضبط سعر العرض والتأخير، و`bid` أو `nobid` أو `error`. ويجيب بالإعداد الحالي |
| `GET /_requests` | آخر أجسام الطلبات التي أرسلها PBS |

استخدمه لترى فوزا، أو انتهاء مهلة (`delayMs` أكبر من مهلة PBS)، أو بلا عرض، أو عرضا دون الحد الأدنى.

### فحوص Playwright

في مجلد `e2e/` في مستودع Samples (`npx playwright test` والمختبر يعمل):

| الملف | يفحص |
| --- | --- |
| `ads-lab.spec.ts` | G1: خادم الإعلانات ومواضع Site وإضافة الإعلانات معا |
| `ads-template.spec.ts` | مواضع القالب الافتراضي |
| `ads-mobile.spec.ts` | الشريط العلوي على الجوال |
| `ads-pbs-lab.spec.ts` | G2: الحدود الدنيا لكل شريحة، والطلبات المخزنة التي يجلبها PBS، ومزاد من جهة الخادم أمام المزايد الوهمي |
| `ads-pbs-admin.spec.ts` | G2: صفحات إدارة المزايدة المسبقة |
| `ads-pbs-browser.spec.ts` | G2: المزايدة المسبقة في المتصفح |
| `ads-pbs-failsafe.spec.ts` | G2: مهلة الأمان حين تتأخر العروض |
| `ads-h1-signals.spec.ts` | G2.5 H1: الإشارات وأسباب الخسارة |

## اختبارات الوحدة نفسها

```powershell
dotnet test
```

| المشروع | يختبر |
| --- | --- |
| `UnitTests` | التحقق من الإعدادات، وباني إعدادات الصفحة، وads.txt، ومخطط التسعير، وإصدارات الإعدادات، ومزامنة GAM أمام GAM وهمي |
| `IntegrationTests` | DbContext والربط على SQLite؛ وعميل GAM REST أمام Google وهمي (الرمز وأشكال الطلبات والتصفح والأخطاء) |
| `Admin.Tests` | صفحات الإدارة بـbUnit أمام واجهة وهمية، بالإنجليزية والعربية؛ ولكل نص ترجمة عربية |

ولإضافة إعلانات MudTail اختباراتها (`src/ads/**/*.test.js`) وصفحة عرض، **Components ▸ Plugins ▸ Ads**، على شبكة GPT
التجريبية العامة من Google.
