---
title: اعدادات Real Estate
description: "كل اعدادات RealEstate وقيمها الافتراضية واين تشرح."
sidebar:
  label: الاعدادات
  order: 8
---

الاعدادات في القسم `RealEstate`. القيم الافتراضية ادناه في بيان الوحدة وتتغير لكل مضيف في صفحة Host Modules. اما مصادر الاستيراد و`AllowedHosts` فتقرا من اعداد المضيف نفسه.

| الاعداد | الافتراضي | المعنى |
| --- | --- | --- |
| `RealEstate:MaxPageSize` | 100 | اكبر صفحة تعيدها قائمة او بحث |
| `RealEstate:LeadRetentionMonths` | 24 | اشهر قبل حذف الاستفسار (من 1 الى 120) |
| `RealEstate:LeadsPerHour` | 60 | استفسارات يقبلها النموذج العام في الساعة للوكالة؛ يقال للباقي حاول لاحقا |
| `RealEstate:LeadForm` | false | عرض نموذج الاستفسار في صفحة العقار؛ ويحتاج ايضا `Site:ModulePages:realestate:AcceptForms=true` في Site |
| `RealEstate:LeadPurgeIntervalHours` | 6 | كل كم ساعة تحذف الاستفسارات المنتهية (من 1 الى 168؛ والصفر يوقف المهمة) |
| `RealEstate:LifecycleIntervalMinutes` | 15 | كل كم دقيقة تفك التعليقات وتنهى العقارات المنتهية والترويج (من 1 الى 1440؛ والصفر يوقفها) |
| `RealEstate:ReviewRequired` | false | المراجعة هي السبيل الوحيد للسوق؛ اعد سير العمل اولا |
| `RealEstate:ResoRequestsPerMinute` | 120 | طلبات RESO في الدقيقة لكل عنوان عميل، او لكل مستدعي حين يطلب تسجيل الدخول؛ والصفر يعطل الحد |
| `RealEstate:ResoRequireSignIn` | false | تحتاج مسارات RESO مستدعيا يملك `realestate.reso` |
| `RealEstate:PrivacyUrl` | فارغ | صفحة خصوصية الوكالة، تعرض مع نص الموافقة |
| `RealEstate:Notify:Leads` | `Assigned` | `Off` او `Assigned` او `AssignedAndNew` |
| `RealEstate:Notify:AppBaseUrl` | فارغ | عنوان تطبيق العميل (http او https مطلق) لزر "My leads" في البريد |
| `RealEstate:Import:Sources:<name>` | لا شيء | مصادر المستورد؛ راجع [الاستيراد والبوابة](/ar/modules/real-estate/import-and-portal/) |
| `RealEstate:Import:AllowedHosts` | فارغ | المضيفات التي يجوز قراءة وكالة بوابة منها؛ الفارغ يعني لا شيء |
| `RealEstate:Import:Pictures` | في الشيفرة | `MaxFileBytes` و`PassBudgetBytes` و`ListingsPerPass` و`FetchTimeoutSeconds` لنسخ الصور |

يسرد البيان قيما افتراضية لتسعة مفاتيح: `MaxPageSize` و`LeadRetentionMonths` و`LeadsPerHour` و`LeadForm` و`LifecycleIntervalMinutes` و`LeadPurgeIntervalHours` و`ReviewRequired`
و`ResoRequestsPerMinute` و`ResoRequireSignIn`. اما `PrivacyUrl` و`Notify` و`Import` فقيمها الافتراضية في الشيفرة فقط.

وفي المضيف ايضا: `Site:ModulePages:realestate` (تفعيل الصفحات)، و`Workflows:Domains:realestate` و`Elsa:Providers:realestate` للمراجعة (راجع [العقارات](/ar/modules/real-estate/listings/))،
و`Access:DevGrants` في الملعب (playground).
