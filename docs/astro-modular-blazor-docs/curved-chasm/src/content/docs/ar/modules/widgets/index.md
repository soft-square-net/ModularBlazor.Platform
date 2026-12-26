---
title: المربعات Widgets
description: "وحدة التشغيل Widgets: الشريط الجانبي ومربعات الصفحة الرئيسية والمنشورات ذات الصلة في الموقع العام، تعدل لكل مستاجر مع سجل واستعادة، وتوقف لمنشور بعينه."
---

**Widgets** (المستودع
[`ModularBlazor.Module.Widgets`](https://github.com/soft-square-net/ModularBlazor.Module.Widgets)، معرف الوحدة `widgets`،
المخطط `widgets`) تملا مناطق مسماة في [الموقع العام](/ar/modules/site/) بشريط جانبي وقوائم في الصفحة الرئيسية ومنشورات ذات
صلة. يسالها Site مرة لكل صفحة ويضع قطع HTML جاهزة، وتبقى الاعدادات ملك الوحدة. تبنى على المنصة `1.0.0-preview.34`.
كتبت هذه الصفحات من الشيفرة، ولم تشغل الوحدة اثناء كتابتها.

## المناطق

قائمة مغلقة. ما قبل النقطة هو نوع الصفحة: `home` او `section` او `tag` او `post`.

`home.after-list` و`home.sidebar` و`section.sidebar` و`tag.sidebar` و`post.sidebar` و`post.after-body`

## انواع المربعات

لكل مربع `id` (فريد في الاعدادات) و`type` و`enabled` و`title` لكل لغة (بلا عنوان: لا ترويسة) و`options`.

| النوع | الخيارات | يعرض |
| --- | --- | --- |
| `latest` | `limit` من 1 الى 20 (الافتراضي 5)، و`termId` (اختياري) | احدث المنشورات، كلها او منشورات مصطلح قسم. وفي صفحة منشور لا يعرض المنشور نفسه |
| `section` | `termId` (مطلوب) و`limit` | احدث منشورات مصطلح قسم |
| `related` | `limit` | منشورات ذات صلة من `/api/seo/related` في Module.Seo. ان لم يعط Seo شيئا: احدث منشورات قسم المنشور، وان لم يكن فيه شيء فاحدث المنشورات كلها. في مناطق `post.*` فقط |
| `slider` | `limit` و`termId` (اختياري) و`hold` من 0 الى 60 ثانية (الافتراضي 6؛ 0: يحركه القارئ) و`direction` (`auto` او `ltr` او `rtl`) | احدث المنشورات عرضا متحركا: عنوان وملخص وصورة الغلاف ورابط لكل منها. في اي منطقة. وبلا سكربت يبقى قائمة عادية |
| `standings` | `tournamentId` (مطلوب) و`teamId` و`limit` | اعلى صفوف كل جدول في بطولة منشورة، بـ HTML الجاهز من وحدة Tournament. `teamId` يبقي الجدول الذي فيه ذلك الفريق فقط |
| `next-matches` | `tournamentId` (مطلوب) و`teamId` و`limit` | المباريات التالية التي لم تلعب، للبطولة او لفريق. المصدر نفسه |
| `featured-properties` | `purpose` (`sale` او `rent`) و`city` و`propertyType` و`base` و`limit` (يظهر حتى 12) | بطاقات العقارات المميزة المعروضة في سوق وحدة Real Estate. `base` حيث يعرض الموقع العقارات (الافتراضي `/{language}/properties`) |
| `latest-properties` | نفسها | احدث العقارات في السوق. المصدر نفسه |
| `text` | `text` لكل لغة، حتى 1000 حرف، بلا `<` او `>` | فقرة لكل سطر |

المربع الذي يفشل مصدره او لا شيء لديه يحذف، وتبقى البقية. وانواع البطولات والعقارات تحذف ايضا حين لا تكون وحدتها مثبتة.

### الشريط المتحرك

تكتب ودجة `slider` قائمة معلمة `data-mud="page-slider"`. ويضيف [الموقع العام](/ar/site-module/how-it-works/#المربعات-widgets) سكربت الشريط
المتحرك من MudTail الى صفحة فيها واحدة، فيحول القائمة الى عرض متحرك (`hold` و`direction` يصيران `data-hold` و`data-direction`)؛ وبلا السكربت
او بلا JavaScript تبقى القائمة العادية. لم يجرب في متصفح.

## الاعدادات ذات اصدارات

لكل مستاجر وثيقة اعدادات واحدة. من لم يحفظ قط فهو في **الاصدار 0**، وهو الابتدائي: احدث المنشورات («آخر الأخبار») في
`home.sidebar` و`post.sidebar`، وقائمة ذات صلة («اقرأ أيضا») في `post.after-body`. كل حفظ هو الاصدار التالي، وتبقى السابقة
في السجل مع من ومتى وملاحظة. يذكر الحفظ الاصدار الذي بني عليه ويرفض (409) ان حفظ غيرك بعده. والاستعادة تحفظ اصدارا سابقا من
جديد بوصفه الاحدث. والحد 20 مربعا في المنطقة و100 في الكل.

ينشر الحفظ `widgets.changed.v1` (`{ tenant, version }`، ومعه `postPublicId` عند تغيير منشور)، فيجدد Site ذاكرة المستاجر
ويظهر التغيير فورا.

## لكل منشور

في استوديو Content Designer يرى صاحب `widgets.place` لوحة **Widgets** للمنشور المفتوح، فيوقف `post.sidebar` او
`post.after-body` او مربعات بعينها لذلك المنشور. وبالصلاحية نفسها يضع كتلة `widget-area` في التصميم فيملاها Site. انظر
[Content Designer](/ar/modules/content-designer/).

## صفحات الادارة

يفتح بند القائمة **Widgets** العنوان `/widgets` (لكل منطقة: اضافة وترتيب وايقاف وعناوين بالعربية والانجليزية وخيارات) و
`/widgets/history` (الاصدارات وفتحها واستعادتها). تفتح الصفحات لكل من سجل دخوله، والواجهة البرمجية تقرر ما يسمح به.

## الواجهة البرمجية

تحت `/api/widgets`. انظر [الصلاحيات](/ar/modules/widgets/permissions/).

| الطريقة والمسار | العمل |
| --- | --- |
| `GET /settings` و`PUT /settings` | القراءة، او حفظ الاصدار التالي (`{ version, areas, comment? }`) |
| `GET /settings/history` و`GET /settings/history/{version}` | السجل واصدار واحد |
| `POST /settings/restore/{version}` | حفظ اصدار سابق من جديد |
| `GET` و`PUT` و`DELETE /posts/{post}/overrides` | ما اوقف في منشور واحد |
| `GET /public/page?kind=&post=&section=&lang=` | مجهول: مربعات الصفحة |

الجواب العام `{ version, areas: { "<area>": [ { id, type, html } ] } }`. و`html` مرمز بلا سكربت ولا سمة `style` ولا معالجات
احداث. والصفحة التي بلا مربعات هي 404 بوثيقة problem يبدا وصفها `No widgets: `.

## الاعدادات والتثبيت

| الاعداد | الافتراضي | المعنى |
| --- | --- | --- |
| `Widgets:ApiBaseUrl` | فارغ | عنوان البوابة، لقراءة قوائم Content ومنشورات Seo ذات الصلة. فارغ: لا تظهر الا مربعات النص |
| `Widgets:RequestTimeoutSeconds` | `5` | مهلة استدعاء واحد ل Content او Seo |
| `Widgets:MaxPageSize` | `100` | اكبر صفحة من السجل |

اضغط ناتج بناء `WebApi.Modules.Widgets.Web`، وارفعه في **Host Modules** وفعله، ثم اضبط `Widgets:ApiBaseUrl`. وفي
**Client Modules** ارفع `soft.square.net.WebApi.Modules.Widgets.Client.dll` اولا ثم `soft.square.net.Module.Widgets.dll`.
وفي الموقع يوقف `Site:Widgets:Enabled=false` المربعات عن كل المستاجرين.
