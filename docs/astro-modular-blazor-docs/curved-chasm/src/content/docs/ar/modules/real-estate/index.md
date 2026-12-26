---
title: العقارات Real Estate
description: "وحدة التشغيل Real Estate: عقارات للبيع والايجار بدورة حياة وصفحات عامة واستفسارات (leads) وواجهة RESO Web API ومستورد وبوابة متعددة الوكالات."
sidebar:
  order: 1
---

**Real Estate** (المستودع
[`ModularBlazor.Module.RealEstate`](https://github.com/soft-square-net/ModularBlazor.Module.RealEstate)، ومعرف الوحدة وبادئة
المسار ومخطط قاعدة البيانات كلها `realestate`) تحفظ عقارات وكالة او بوابة: السعر والحالة والموقع والصور واستفسارات الزوار وصلاحيات
الوكلاء. يبقى وصف العقار النصي محتوى، وتحتفظ الوحدة بما يتغير من تلقاء نفسه او يرشح بالارقام او يخص شخصا. تبنى على Module SDK
`1.0.0-preview.46` بطبقات Ardalis Clean Architecture. كتبت هذه الصفحات من README المستودع وملاحظات التصميم والشيفرة.
**اختبرت الوحدة غالبا باختبارات الوحدة والمكونات ومستودعات بديلة فقط: لم تجرب على مضيف حي ولا في متصفح ولا مع شريك او وكالة او خادم بريد
حقيقي.** وحيث تقول الصفحة "لم يجرب" فهذا هو السبب.

## ما تفعله

| المجال | الصفحة |
| --- | --- |
| العقارات والحالات وتاريخ السعر والمواقع والصور والوحدات والزيارات المفتوحة والمراجعة قبل النشر | [العقارات](/ar/modules/real-estate/listings/) |
| الصفحات العامة في الموقع ومغذيات Search وSEO وWidgets وبطاقة العقار وبحث الكتلة | [الموقع العام والمغذيات والكتلة](/ar/modules/real-estate/public-site/) |
| استفسارات الزوار: الموافقة والاحتفاظ والاسناد ومن يرى اي استفسار والبريد | [الاستفسارات](/ar/modules/real-estate/leads/) |
| واجهة RESO Web API للقراءة فقط (OData v4) | [واجهة RESO](/ar/modules/real-estate/reso-api/) |
| قراءة عقارات نظام اخر والبوابة متعددة الوكالات | [الاستيراد والبوابة](/ar/modules/real-estate/import-and-portal/) |
| الاعدادات | [الاعدادات](/ar/modules/real-estate/configuration/) |
| المسارات | [واجهة API](/ar/modules/real-estate/api/) |
| الصلاحيات | [الصلاحيات](/ar/modules/real-estate/permissions/) |
| البناء والتجربة | [التشغيل محليا](/ar/modules/real-estate/running-locally/) |

## الاجزاء

- **وحدة الخادم** (`WebApi.Modules.RealEstate.Web`، ترفع في صفحة Host Modules): مسارات تحت `/api/realestate`، وبيانات المستاجر في
  المخطط `realestate`، ومهام للدورة الحياتية والاحتفاظ بالاستفسارات وتحويلها والاستيراد.
- **عميل API مكتوب الانواع** (`WebApi.Modules.RealEstate.Client`، وحدة عميل مخفية يولدها NSwag من `src/openapi/realestate.json`، ويفشل فحص
  في CI اذا كان المستند قديما).
- **وحدة العميل** (`Module.RealEstate`، ترفع في Client Modules بعد عميل API): الصفحات ادناه بالانجليزية والعربية وجاهزة لليمين لليسار.
- **لوحة في استوديو Content Designer** (تظهر لمن يملك `realestate.read`) تعرض الجزء المحدد في المنشور المفتوح ومشاكله، ويمكنها
  اخفاء الجزء المحدد في العرض الحالي (خطوة تراجع واحدة). لا تكتب قيما ابدا.

| الصفحة | عنصر القائمة | تحتاج |
| --- | --- | --- |
| `/realestate` | RealEstate | `realestate.read` |
| `/realestate/locations` | Locations | `realestate.read` |
| `/realestate/leads` | Leads | مفتوحة لكل مستخدم مسجل، وتقرر الواجهة |
| `/realestate/my-leads` | My leads | مفتوحة لكل مستخدم مسجل |
| `/realestate/agent` | My public profile | `realestate.write` |
| `/realestate/import` | Import sources | `realestate.import` |
| `/realestate/portal` | Portal agencies | `realestate.portal` |
| `/realestate/portal/duplicates` | Possible duplicates | `realestate.portal` |

تتبع روابط القائمة صلاحيات المستخدم على مستوى المستاجر. يبقى "Leads" و"My leads" مفتوحين لان منحة على وحدة واحدة او ملكية استفسار مسند لا تحتاج
صلاحية على مستوى المستاجر. بعد تغيير في وحدة العميل ارفعها من جديد.

## قواعد البيانات

- تتبع حقول العقار مورد Property في RESO Data Dictionary 2.1 حيث يوجد له حقل (`ListPrice` و`BedroomsTotal` و`LivingArea` و`City` و`Latitude`
  وغيرها). تحفظ المساحة بالمتر المربع، وتحول الفدان والقيراط والسهم والدونم والقدم المربع وتطبع الارقام العربية.
- المال رقم مع عملة، وللوحدة تاريخ سعر خاص بها.
- كل تغيير يحمل `version` الذي قراه المستدعي، والقديم يعطي 409.
- لا يوضع في المستودع (وهو عام) اي بيانات مالك او مشتر ولا مفاتيح API ولا مفاتيح مزودي الخرائط.

## الاحداث والتحديث الحي

تنشر الوحدة `realestate.listing-changed.v1` و`realestate.listing-status-changed.v1` (صندوق صادر يرسل بعد نجاح الحفظ)
و`realestate.lead-received.v1` و`realestate.lead-assigned.v1` (معرفات فقط)، وتشترك في `org.unit-moved.v1`. موضوع حي
`realestate:listing:{id}` (النوع `listing`، يحتاج `realestate.read`) يدفع `listing-changed`.

## غير منجز

خريطة بالبلاط (الصفحة تربط بـ OpenStreetMap)، وتبويب XR للمخططات وغرف 360، والبريد للزوار، واعتماد RESO (الواجهة متوافقة لا معتمدة).
راجع بقية الصفحات لقائمة "لم يجرب" الخاصة بكل ميزة.
