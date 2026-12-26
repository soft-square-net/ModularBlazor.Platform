---
title: الموقع العام ومغذيات Real Estate وكتلة العقار
description: "الصفحات العامة التي يعرضها Module.Site، ومغذيات Search وSEO وWidgets، ونقطة بطاقة العقار وبحث العقارات لكتلة Content Designer."
sidebar:
  label: الموقع العام والمغذيات والكتلة
  order: 4
---

كل ما هنا مجهول الهوية ومرتبط بالمستاجر (من اسم المضيف او ترويسة `X-Tenant`)، ولا يظهر الا **العقارات في السوق** (Active او Coming Soon وغير
المخفية من بوابة). العقار المسودة او المباع او المسحوب او المجهول 404، ولا يعاد الا الحقول العامة: لا مالك ولا وكيل ولا استفسار ولا وحدة ولا تاريخ سعر.

## صفحات في الموقع

`GET /api/realestate/public/pages?lang=&base=&path=&page=&query=` تجيب عقد **module pages** في Module.Site. فعله في مضيف Site:

```json
"Site": { "ModulePages": { "realestate": { "Enabled": true, "Prefix": "properties", "Api": "api/realestate/public/pages",
  "Titles": { "ar": "العقارات", "en": "Properties" } } } }
```

| العنوان | الصفحة |
| --- | --- |
| `/{lang}/properties[?filters][&page=]` | بحث بالغرض والمدينة والنوع والسعر من والى وغرف النوم والنص؛ 12 في الصفحة؛ المميز اولا |
| `/{lang}/properties/{id}` | عقار واحد مع JSON-LD من نوع `RealEstateListing` (فيه `image` و`geo` و`hasMap`) وفتات الخبز ومعرض وخريطة طابق وروابط الكتيب وجولة 360 ورابط OpenStreetMap |
| `/{lang}/properties/agencies` و`/agencies/{slug}` | وكالات البوابة وعقارات وكالة (راجع [الاستيراد والبوابة](/ar/modules/real-estate/import-and-portal/)) |
| `/{lang}/properties?agency={slug}` | بحث مضيق على وكالة |

المرشحات نموذج GET عادي وتقبل الارقام الهندية العربية، وتهمل القيم غير المقروءة. البحث المرشح `noindex`. تعرض الصفحات العربية الارقام الهندية العربية.
المخرجات مشفرة HTML بلا سكربت.

**نموذج الاستفسار** (معطل افتراضيا): يمكن لصفحة العقار عرض النموذج (الاسم والهاتف والبريد والرسالة ومربع الموافقة غير المعلم وحقل فخ مخفي).
يحتاج **الاثنين معا**: `RealEstate:LeadForm=true` هنا و`Site:ModulePages:realestate:AcceptForms=true` في Module.Site (فعل اعداد Site اولا لان
Site يرفض صفحة فيها نموذج ارسال ما دام لا يقبل النماذج). يرسل Site الحقول فقط الى `POST /public/pages` ولا يرسل عنوان القارئ ولا الكوكيز.
راجع [الاستفسارات](/ar/modules/real-estate/leads/).

## مغذيات للوحدات الاخرى

| نقطة النهاية (تحت `/api/realestate/public`) | الاجابة |
| --- | --- |
| `GET /listings?page=&pageSize=&lang=` | حتى 500 مدخل `{ id, key, title, summary, text, cover, modifiedAt }` الاقدم اولا مع الاجمالي، ويحمل `listedBy` لعقار وكالة |
| `GET /listings/{id}?lang=` | مدخل واحد، و404 اذا لم يكن في السوق (يزيله القارئ من فهرسه) |
| `GET /listings/{id}/card?lang=&base=&price=` | `{ id, title, html }`: بطاقة عقار واحد، و`price=false` يحذف السعر، و`no-store` |
| `GET /widgets/{type}?lang=&base=&limit=&purpose=&city=&propertyType=` | قطعة HTML من البطاقات لـ Module.Widgets: النوع `featured` او `latest`؛ `limit` من 1 الى 12 (الافتراضي 4)؛ `purpose` هو `sale` او `rent`؛ النوع المجهول 404؛ وعدم وجود نتائج قطعة فارغة |
| `GET /lead-consent?lang=&listing=` و`POST /leads` | نص الموافقة ووجهة نموذج الاستفسار |

تقرا Module.Search وModule.Seo (خريطة الموقع) وModule.Widgets هذه عبر البوابة، وتخبر احداث الوحدة `realestate.listing-*` وحدة Search متى تعيد قراءة مدخل.
لم يفحص هنا هل وجهت هذه القارئات الى النقاط على مضيف حي.

## كتلة بطاقة العقار

يضيف المحرر كتلة **Listing card** الى منشور في Content Designer ويختار عقارا. الاجزاء في ثلاثة مستودعات: نوع حقل DynamicFields، ومكون العرض ولوح Content
Designer، وهذه الوحدة. نصيب هذه الوحدة:

- **نقطة البطاقة** `GET /public/listings/{id}/card`. تجيب **404 ما لم يكن العقار في السوق** وغير مخفي من بوابة وفي مستاجر المستدعي، فتترك الصفحة
  الكتلة بدل عرض بطاقة قديمة. المحتوى نفسه كبطاقات المربعات فتبدو البطاقة واحدة في الشريط الجانبي وفي المنشور. العنوان من المستوى 3.
- **بحث العقارات** `realestate.listings`، `GET /api/realestate/lookups/listings` (يقدمها المضيف، ويحتاج `realestate.read`)، يغذي خاصية `Lookup` في
  Dynamic Fields المستعملة منتقيا للكتلة. المفتاح معرف العقار والنص عنوانه؛ يبحث في العنوان والمدينة ويرشح بالغرض والنوع والمدينة، الاحدث اولا، ويسرد
  عقارات Active وComing Soon غير المخفية من بوابة. حل مفتاح مخزن يجيب ايضا عقارا غادر السوق وعنوانه موسوم "(not on the market)" او "(غير معروض)"، ولا
  يجيب ابدا مسودة او عقارا قيد المراجعة. الصفوف حقول عامة فقط. من يملك `realestate.read` على وحدة فقط (لا على المستاجر) لا يستطيع استعماله.

جانب هذه الوحدة (نقطة البطاقة وبحث العقارات) على `main`. لم يفحص هل صدر حقل DynamicFields ومكون عرض Content Designer للكتلة، ولم يجرب المسار كله في متصفح؛ راجع
`docs/t10-listing-card-block-plan.md` في مستودع الوحدة.
