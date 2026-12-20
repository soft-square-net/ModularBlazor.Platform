---
title: البيانات الأساسية في ERP
description: شركات المستأجر وعملاته وأسعار الصرف، مع شاشاتها وAPI وصلاحياتها وقوائم الاختيار والأحداث.
sidebar:
  order: 3
  label: MasterData
---

تحفظ `ModularBlazor.Module.ERP.MasterData` (معرف الوحدة وبادئة المسار `erp-masterdata`، ومخطط قاعدة البيانات `erp_masterdata`) شركات ERP
وعملاته وأسعار الصرف. ولها ترحيلات للمستأجرين على PostgreSQL وSQL Server وMySQL وOracle.

## السجلات

| السجل | القواعد |
| --- | --- |
| الشركة | كيان قانوني داخل المستأجر: رمز، واسم بالعربية والإنجليزية، وعملة أساسية، ودولة من حرفين، ورقم التسجيل الضريبي، والسجل التجاري، وشهر بداية السنة المالية، ووحدة تنظيمية اختيارية. لا يتغير الرمز ولا العملة الأساسية. ويجب أن تكون العملة الأساسية فعالة |
| العملة | رمز من ثلاثة أحرف، واسم بالعربية والإنجليزية، ومن 0 إلى 4 خانات عشرية |
| سعر الصرف | سعر واحد لكل زوج ويوم، بحد أقصى 6 خانات عشرية. إدخاله ثانية يستبدله. ويجب أن تكون العملتان فعالتين |

تعطل الشركات والعملات ولا تحذف. ويحذف سعر الصرف وحده. ترسل التعديلات `version`، والقيمة القديمة تعطي تعارضا.

## الشاشات

يفتح مدخل القائمة **البيانات الأساسية** المسار `/erp-masterdata` وفيه ثلاثة تبويبات:

- **الشركات**: جدول ونموذج.
- **العملات** (`/erp-masterdata/currencies`): يضيف زر **إضافة العملات الشائعة** الناقص من EGP وUSD وEUR وGBP وSAR وAED وKWD.
- **أسعار الصرف** (`/erp-masterdata/rates`): أدخل سعرا، وتصفح الأسعار من الأحدث.

## API

كل المسارات تحت `/api/erp-masterdata`.

| المسار | الصلاحية |
| --- | --- |
| `GET /companies` و`GET /companies/{code}` | `erp-masterdata.read` |
| `POST /companies` و`PUT /companies/{code}` | `erp-masterdata.write` |
| `GET /currencies` | `erp-masterdata.read` |
| `POST /currencies` و`POST /currencies/standard` و`PUT /currencies/{code}` | `erp-masterdata.write` |
| `GET /rates?from=&to=&page=&pageSize=` | `erp-masterdata.read` |
| `GET /rates/resolve?from=&to=&on=` | `erp-masterdata.read` |
| `PUT /rates` و`DELETE /rates/{id}?version=` | `erp-masterdata.write` |

يعطي `resolve` آخر سعر أدخل في ذلك اليوم أو قبله، في أي من الاتجاهين. والسعر المدخل بالاتجاه المعاكس يقلب، ويبين الجواب
ذلك. ويعيد 404 إذا لم يوجد سعر.

## قوائم الاختيار والأحداث

- قوائم اختيار للوحدات الأخرى: `erp-masterdata.companies` و`erp-masterdata.currencies`، ومفتاحها الرمز. وتحتاج إلى
  `erp-masterdata.read`.
- تنشر `erp-masterdata.company-changed.v1` و`erp-masterdata.currency-changed.v1` و
  `erp-masterdata.exchange-rate-changed.v1`، وكل منها يحمل السجل كاملا.
- تعالج `org.unit-moved.v1` لتبقي مسارات وحدات الشركات صحيحة.

## الوحدات التنظيمية

لإعطاء شركة وحدة تنظيمية، ثبت [وحدة Organization](/ar/modules/organization/) واضبط `MasterData:ApiBaseUrl` على عنوان
البوابة. تتحقق MasterData من الوحدة لدى Organization باسم المستدعي. ولا يعاد التحقق من وحدة لم تتغير، فيمكن تعديل باقي
بيانات الشركة أثناء تعطل Organization. ولا تتضمن بيئة التجربة للوحدة Organization.

انظر [تشغيل وحدات ERP](/ar/erp/#التشغيل). المصدر:
[ModularBlazor.Module.ERP.MasterData](https://github.com/soft-square-net/ModularBlazor.Module.ERP.MasterData).
