---
title: المالية في ERP
description: دليل حسابات لكل شركة، مع أدلة جاهزة للبدء، والاستيراد من Excel أو CSV، والصلاحيات وAPI والأحداث.
sidebar:
  order: 4
  label: Finance
---

تحفظ `ModularBlazor.Module.ERP.Finance` (معرف الوحدة وبادئة المسار `erp-finance`، ومخطط قاعدة البيانات `erp_finance`) دليل حسابات كل شركة.
وهي لا ترحل قيود يومية بعد. وتحتاج إلى [MasterData](/ar/erp/master-data/) لأنها صاحبة الشركات.

## الدليل

- لكل شركة دليلها.
- **الحساب التجميعي** يضم حسابات ولا يقبل قيودا، و**حساب الترحيل** يقبل القيود.
- الأنواع: أصول وخصوم وحقوق ملكية وإيرادات ومصروفات. لا يتغير رمز الحساب ولا نوعه، ويقع تحت حساب تجميعي من نوعه.
- عمق الدليل 8 مستويات على الأكثر.
- يحذف الحساب الذي لا يضم حسابات.

## الشاشة

يفتح مدخل القائمة **المالية** المسار `/erp-finance`. اختر شركة، ثم تصفح دليلها شجرة، ووسعها أو اطوها، وأضف الحسابات أو عدلها
أو احذفها، أو استورد ملفا. وأضف شركة في MasterData أولا.

يمكن أن يبدأ الدليل الفارغ من **دليل شركة خدمات** أو **دليل شركة تجارية**، بالعربية والإنجليزية. ويزيد الدليل التجاري المخزون
والبضاعة المستلمة التي لم تصل فاتورتها والمبيعات وتكلفة المبيعات. هذه نقطة بداية: اعرضها على محاسب.

## الاستيراد

ملف `.xlsx` (الورقة الأولى) أو CSV، بحد أقصى 2 MB و5000 صف. ويسمي الصف الأول الأعمدة:

```csv
Code,Name (English),Name (Arabic),Parent,Type,Group
6,Other costs,تكاليف أخرى,,Expense,yes
6101,Travel,السفر,6,,
```

- يلزم عمود للرمز وعمود اسم واحد على الأقل. وتقبل أسماء الأعمدة والأنواع العربية الشائعة.
- يمكن ترك النوع فارغا تحت حساب رئيسي. والحساب الذي تذكره حسابات أخرى أبا لها يصبح تجميعيا.
- تتجاوز الحسابات الموجودة في الدليل.
- تفحص الشاشة الملف أولا. والملف الذي فيه أي مشكلة لا يستورد منه شيء.

## API والصلاحيات

كل المسارات تحت `/api/erp-finance`.

| المسار | الصلاحية |
| --- | --- |
| `GET /accounts/{company}` | `erp-finance.accounts.read` |
| `POST /accounts/{company}` | `erp-finance.accounts.write` |
| `PUT /accounts/{company}/{code}` و`DELETE /accounts/{company}/{code}?version=` | `erp-finance.accounts.write` |
| `POST /accounts/{company}/starter` مع `{ "chart": "services" }` أو `"trading"` | `erp-finance.accounts.write` |
| `POST /accounts/{company}/import` مع `{ "content", "preview" }` | `erp-finance.accounts.write` |

تقرأ الشاشة قائمة الشركات من MasterData، فيحتاج المستخدم أيضا إلى `erp-masterdata.read`.

## قائمة الاختيار والأحداث

- قائمة الاختيار `erp-finance.accounts` تعرض حسابات الترحيل (دون التجميعية)، وترشح حسب `CompanyCode`. وتحتاج إلى
  `erp-finance.accounts.read`.
- ينشر كل تغيير `erp-finance.account-changed.v1`.
- تعالج `erp-masterdata.company-changed.v1` لتحدث نسختها من الشركة.

## الإعدادات

اضبط `Finance:ApiBaseUrl` على عنوان البوابة. تسأل Finance الوحدة MasterData، باسم المستدعي، عن الشركة التي لم ترها. فإذا كان
الإعداد فارغا أو تعذر الوصول إلى MasterData فشل إنشاء الحسابات أو استيرادها لتلك الشركة بجواب "غير متاح".

انظر [تشغيل وحدات ERP](/ar/erp/#التشغيل). المصدر:
[ModularBlazor.Module.ERP.Finance](https://github.com/soft-square-net/ModularBlazor.Module.ERP.Finance).
