---
title: قوالب الموقع SiteTemplates
description: "وحدة التشغيل SiteTemplates: تخطيط الصفحة الرئيسية وصفحات الاقسام والوسوم في الموقع العام في صفوف من المناطق، مع اصدارات وسجل ومعاينة."
---

**SiteTemplates** (المستودع
[`ModularBlazor.Module.SiteTemplates`](https://github.com/soft-square-net/ModularBlazor.Module.SiteTemplates)، معرف الوحدة
`sitetemplates`، المخطط `sitetemplates`) تقرر كيف يخطط [الموقع العام](/ar/modules/site/) الصفحة الرئيسية وصفحات الاقسام
والوسوم. لا تحمل HTML ولا CSS ولا سكربتا: يقول القالب اي القوائم تعرض واين، ويرسمه Site. تبنى على المنصة
`1.0.0-preview.26`. كتبت هذه الصفحات من الشيفرة، ولم تشغل الوحدة اثناء كتابتها.

صفحات المؤلفين وصفحات انواع المنشورات والمنشورات بلا تصميم لا قوالب لها. والمنشورات المصممة تبقى ل
[Content Designer](/ar/modules/content-designer/).

## القالب

قالب واحد لكل نوع صفحة (`home` و`section` و`tag`)، حتى 12 صفا و12 منطقة. في الصف من منطقة الى ثلاث، ومجموع عروضها
(باجزاء من اثني عشر) لا يزيد على 12. وفي كل قالب منطقة `main` واحدة بالضبط.

| المنطقة | تاخذ | تعرض |
| --- | --- | --- |
| `main` | `display` و`limit` (1 الى 100) | قائمة الصفحة نفسها مع الترقيم |
| `posts` | `source` و`display` و`limit` (1 الى 20) و`title` | قائمة ثابتة: `latest` او مصطلح قسم `term` او نوع منشور `kind` او `concept` |
| `widgets` | `area` | منطقة من [وحدة Widgets](/ar/modules/widgets/) تخص نوع الصفحة |
| `text` | `title` و`text` لكل لغة | ترويسة ونص عادي، بلا `<` او `>` |

مناطق المربعات هي `home.after-list` و`home.sidebar` للرئيسية، و`section.sidebar` للقسم، و`tag.sidebar` للوسم، وكل منها
توضع مرة واحدة. ومنطقة النص التي بلا كلام باللغة المطلوبة تحذف.

كيف يرسم Site الصفوف (تكرار المنشورات والصفحة الثانية والمصادر المفقودة) في
[كيف تعمل](/ar/site-module/how-it-works/#قوالب-الصفحات). بلا الوحدة، او بلا قالب لنوع الصفحة، تبقى الصفحة على تخطيطها
المدمج.

## صفحات الادارة

يفتح بند القائمة **Site templates** العنوان `/sitetemplates`: الصفوف والكتل نماذج لكل نوع صفحة، مع اقتراحات للاقسام
والموضوعات وانواع المنشورات، ومعاينة بالعربية او الانجليزية، و`/sitetemplates/history` مع الاستعادة. والصفحة بلا قالب تبدا
من "قائمة وشريط جانبي" او "القائمة وحدها". تاتي الاقتراحات من Taxonomies وKeywords وContent بصلاحيات المستخدم، وان غابت
وحدة او رفضت امكن كتابة القيمة.

يذكر الحفظ الاصدار الذي فتح عليه (409 ان حفظ غيرك بعده) وينشر `sitetemplates.changed.v1` (`{ tenant, version }`)، فيجدد
Site ذاكرة المستاجر.

## الواجهة البرمجية

تحت `/api/sitetemplates`. انظر [الصلاحيات](/ar/modules/site-templates/permissions/).

| الطريقة والمسار | العمل |
| --- | --- |
| `GET /templates` و`PUT /templates` | القوالب الحالية (الاصدار 0: لا شيء محفوظ)، او حفظ الاصدار التالي |
| `GET /templates/history` و`GET /templates/history/{version}` | السجل واصدار واحد |
| `POST /templates/restore/{version}` | حفظ اصدار سابق من جديد |
| `GET /public/page?kind=&lang=` | مجهول: قالب نوع صفحة بلغة واحدة، و404 بوثيقة problem `No template: ...` ان لم يكن له قالب، مع `no-store` |

## الاعدادات والتثبيت

اعداد الوحدة الوحيد `SiteTemplates:MaxPageSize` (الافتراضي `100`). ارفع وحدة الخادم (ناتج بناء
`WebApi.Modules.SiteTemplates.Web`) في **Host Modules** وفعلها، ثم في **Client Modules** عميل الواجهة
`soft.square.net.WebApi.Modules.SiteTemplates.Client.dll` وصفحات الادارة `soft.square.net.Module.SiteTemplates.dll`.
وفي الموقع يوقف `Site:Templates:Enabled=false` القوالب.
