---
title: عقارات Real Estate
description: "العقارات ودورة حياتها وتاريخ السعر والمواقع والوسائط والزيارات المفتوحة والوحدات وصلاحيات الوكلاء والعقارات المميزة وسير المراجعة."
sidebar:
  label: العقارات
  order: 3
---

`Listing` هو عقار للبيع او الايجار. صفحة **Listings** (`/realestate`) فيها قائمة مرشحة ونموذج للتفاصيل وازرار حالة مبنية من الحالات التالية
المسموحة للعقار نفسه وتاريخ السعر وقسم **Photos and files** ولوحات المراجعة. القاعدة المخالفة تطلق خطا نطاقيا فتجيب الواجهة 409
(او استجابة مشكلة في حالات اخرى). كل شيء بالعربية والانجليزية.

## الحقول

تتبع الحقول المهيكلة RESO Data Dictionary 2.1 حيث يوجد حقل (`ListPrice` و`OriginalListPrice` و`ClosePrice` و`BedroomsTotal` و`BathroomsTotalInteger`
و`LivingArea` و`YearBuilt` و`Furnished` و`Country` و`StateOrProvince` و`City` و`UnparsedAddress` و`Latitude` و`Longitude` و`PublicRemarks` و`ListingKey`
و`ListAgentKey` و`OnMarketDate` و`ExpirationDate` و`ModificationTimestamp`). و`Title` و`Purpose` (بيع او ايجار) و`Currency` و`Version` من عند الوحدة.
يمكن لـ `PostPublicId` ربط منشور Content ولا شيء ينشئه حاليا.

## دورة حياة الحالة

`Draft` و`InReview` من عند الوحدة. والبقية قيم `StandardStatus` في RESO: `Coming Soon` و`Active` و`Active Under Contract` و`Pending` و`Hold`
و`Closed` و`Expired` و`Withdrawn` و`Canceled`.

- الخروج للعلن (Active او Coming Soon) يحتاج سعرا وبلدا ومدينة وصلاحية `realestate.publish`.
- الاغلاق يحتاج سعر الاغلاق. المغلق والملغى نهائيان. لا يحذف الا المسودة.
- السعر المتغير يضاف الى تاريخ السعر.
- العقارات **Active** و**Coming Soon** فقط عامة.

**مهمة الدورة الحياتية.** تعمل `ListingLifecycleJob` لكل مستاجر نشط بعد دقيقتين تقريبا من البدء ثم كل `RealEstate:LifecycleIntervalMinutes`
(الافتراضي 15، والصفر يوقفها). والتشغيل نفسه `POST /listings/lifecycle/run` (حتى 500 عقار في الطلب، `realestate.publish`).

- **التعليق (Hold).** نقل عقار Active الى Hold قد يحمل `holdUntil` (حتى 90 يوما قدما) فيعود Active تلقائيا في ذلك التاريخ. بلا تاريخ يبقى معلقا حتى
  يفرج عنه احد.
- **الانتهاء.** العقار Active الذي مر `expirationDate` عليه يصبح Expired ويفقد اي ترويج. لا يعود للسوق حتى يتغير التاريخ. في النموذج حقل
  "Expires on (UTC)".
- تنشر تغييرات المهمة الحدث نفسه `realestate.listing-status-changed.v1` كالتغيير اليدوي.

**المميز والمدعوم.** `PUT /listings/{id}/featured` `{ version, until, sponsored }` (حتى سنة قدما، ولعقار في السوق فقط) و
`DELETE /listings/{id}/featured?version=`. يظهر العقار المروج اولا في البحث العام بشارة "Featured". والمدفوع (`sponsored: true`) يوسم دائما
"Sponsored". ينتهي الترويج بتاريخه او حين يغادر العقار السوق او ينتهي.

## المواقع

شجرة لكل مستاجر من محافظة ومدينة وحي، لكل منها اسم عربي واسم انجليزي ورمز فريد، في صفحة `/realestate/locations`. يشير `locationId` في العقار الى
اخص مكان يعرفه، ويرشح به القائمة ايضا (تطابق تام دون الاماكن تحته). `POST /locations/seed-egypt` يضيف محافظات مصر السبع والعشرين الناقصة.
المدن والاحياء تدخل يدويا ولا شيء منها مشحون. لا يحذف مكان تحته اماكن او فيه عقارات.

## الوسائط والخريطة

`PUT /listings/{id}/media` يستبدل وسائط العقار بالنسخة المقروءة وعناصر مرتبة `{ kind: Photo|FloorPlan|Brochure|Tour360, url, assetId?, caption? }`.
لا يحفظ الا العنوان العام (يبقى الملف في Storage، واختر الملفات **العامة** بمنتقي الاصول). العنوان اما `https://...` او مسار موقع يبدأ بـ `/`، ويرفض
`http:` و`javascript:` و`data:` و`//host` والاقتباس والمسافات. حتى 40 صورة و5 من كل نوع اخر، والصورة الاولى الغلاف. العقار المغلق او الملغى لا يتغير،
والمستورد وسائطه من المستورد. في النموذج يصبح ملف `.pdf` كتيبا، وخطا العرض والطول قابلان للتحرير مع رابط "Open in OpenStreetMap". لا خريطة تفاعلية
ولا تبويب XR بعد.

## الزيارات المفتوحة

`GET` و`POST` و`DELETE /listings/{id}/open-houses`: تواريخ وملاحظة حتى 300 حرف. ينتهي الحدث بعد بدايته ويدوم 12 ساعة على الاكثر وليس في الماضي
وحتى سنة قدما، وللعقار 30 على الاكثر (احذف القديم، ولا تعديل ولا مهمة تنظيف). التوقيت UTC في الواجهة وتستعمل الصفحة توقيت المتصفح. يعرض مغذي
`OpenHouse` في RESO الاحداث التي لم تنته لعقارات السوق بلا اي بيانات شخصية.

## الوحدات وصلاحيات الوكلاء

`PUT /listings/{id}/unit` مع `{ version, unitId, unitPath }` يضع العقار في وحدة من Organization (القيمتان null تخرجه، ويلزم `realestate.publish` على
العقار والوحدة). يحمل العقار حينها نطاقات للوحدة واسلافها فتشمل منحة على فرع عقارات فرقه. تتبع الوحدة `org.unit-moved.v1` وتعيد حساب المسارات
المخزنة (دون رفع نسخة العقار فلا يجبر نموذج مفتوح على اعادة التحميل). منتقي الوحدة في النموذج يقرأ `GET /api/organization/local/units`، وبدون
Organization (او دون حق قراءتها) يخفى المنتقي. راجع [الصلاحيات](/ar/modules/real-estate/permissions/).

## الوكلاء الموافقون على الظهور

يفتح الوكيل (`realestate.write`) **My public profile** (`/realestate/agent`) فيرى نص الموافقة بلغة الصفحة ويختار الوكالة (وحدة ينتمي اليها، من
Organization) ويوافق. حينها فقط يظهر الاسم والوكالة في مغذيي `Member` و`Office` وفي `ListAgentKey` و`ListOfficeKey` للعقار. "Stop being listed"
يحذف السجل فورا. يخزن الاثنان عند الموافقة، واذا تغير اسم الحساب وافق الوكيل من جديد. لم يجرب في متصفح.

## المراجعة قبل النشر

يمكن مراجعة العقار قبل دخوله السوق بسير عمل في النطاق `realestate`: Elsa تقرر العملية ويحتفظ العقار بحالته.

- للمسودة **Submit for review** (`POST /listings/{id}/review/submit`، `realestate.write`)، وما دام تشغيل حي تعرض لوحة **In review** زر
  **Withdraw from review** وتخفى ازرار الحالة اليدوية. العقار المعاد او المرفوض يعرض السبب ومن قرر ومتى. اما السؤال نفسه فيجاب في **My work** عند المراجع.
- سير العمل الافتراضي `realestate-listing-review` (النسخة 1، بالعربية والانجليزية) يسال مراجعي الوحدة **Approve and publish** او **Approve as Coming Soon**
  او **Not approved** (بسبب مطلوب: **Return to the agent** او **Reject**). التعديل اثناء انتظار تشغيل ينهيه ويبدأ تشغيلا جديدا ليرى المراجع النسخة
  الجديدة.
- افعال المحرك `publish` و`schedule` و`return` و`reject`. وترفض الوحدة وكيل العقار نفسه و`expectedVersion` القديم وعقارا لم يعد قيد المراجعة.
- يحتاج العقار وحدة ليرسل. ويبحث عن المعتمدين من وحدة العقار صعودا، ولا يكون الوكيل منهم ابدا.
- `RealEstate:ReviewRequired` (الافتراضي معطل) يجعل المراجعة السبيل الوحيد للسوق. لا تفعله قبل الاعداد ادناه.

**الاعداد على مضيف** (لا شيء منه في المستودع): ثبت الوحدة (تحتاج وحدة Organization ومنصة بعقود مزود سير العمل، وارق المضيف قبل الوحدة)؛ سجل عميل
خدمة النطاق `workflow-realestate` وقارئ الفهرس باسرارهما في اعداد المضيف فقط (`Workflows:Domains:realestate:ClientId` و`:ClientSecret` و
`Workflows:CatalogReader:...`)؛ يضبط مشغل المنصة `Elsa:Providers:realestate = realestate` في اعدادات وحدة `elsa`؛ امنح `workflow-realestate`
الصلاحية `realestate.workflow.command` ومراجعي كل وكالة `realestate.listing.review` على وحدة الوكالة؛ ثم فعل `ReviewRequired`. اذا لم يبدا تشغيل
فالسبب المعتاد ان المزود غير مدرج او ان منحة الامر ناقصة. شغل سير العمل الافتراضي على المحرك الحقيقي بوحدة مزيفة، ولم يشغل مع الوحدة الحقيقية على
مضيف حي مع شخص يجيب، ولم تفحص الشاشات في متصفح.
