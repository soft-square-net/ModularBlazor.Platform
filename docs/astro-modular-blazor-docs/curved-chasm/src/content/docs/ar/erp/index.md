---
title: وحدات ERP
description: أولى وحدات ERP في ModularBlazor (اللبنات المشتركة والبيانات الأساسية ودليل الحسابات)، وما تغطيه اليوم، وطريقة تشغيلها.
sidebar:
  order: 1
  label: نظرة عامة
---

نظام ERP مجموعة من وحدات أثناء التشغيل، لكل منها مستودع خاص واسم على صورة `ModularBlazor.Module.ERP.<Name>`. وهو في
مرحلة مبكرة: تستطيع حفظ الشركات والعملات وأسعار الصرف ودليل الحسابات. **لا يرحل أي شيء قيود يومية بعد.**

| الجزء | ما هو | معرف الوحدة | الصفحة |
| --- | --- | --- | --- |
| [BuildingBlocks](/ar/erp/building-blocks/) | مكتبة NuGet للأنواع المشتركة: المال وأرقام المستندات ورسائل الترحيل | لا يوجد (ليست وحدة) | لا توجد |
| [MasterData](/ar/erp/master-data/) | الشركات والعملات وأسعار الصرف | `erp-masterdata` | `/erp-masterdata` |
| [Finance](/ar/erp/finance/) | دليل حسابات كل شركة | `erp-finance` | `/erp-finance` |

## كيف تترابط

```mermaid
flowchart LR
    B["BuildingBlocks<br/>مكتبة"] -.-> M["MasterData"]
    B -.-> F["Finance"]
    O["Organization<br/>(اختيارية)"] -->|وحدة الشركة التنظيمية| M
    M -->|حدث company-changed<br/>وسؤال عن الشركات غير المعروفة| F
```

- تشحن كل وحدة نسختها الخاصة من BuildingBlocks.
- ثبت **MasterData قبل Finance**. تحتفظ Finance بنسخة من كل شركة تستعملها، وتحدثها من الحدث
  `erp-masterdata.company-changed.v1`، وتسأل MasterData عن الشركة التي لم ترها بعد. ولا تشير إلى شيفرة MasterData.
- يمكن أن تشير الشركة إلى وحدة تنظيمية من [وحدة Organization](/ar/modules/organization/). وبدونها تعمل الشركات ولا يمكن
  إعطاؤها وحدة تنظيمية.
- [شبكة قيود اليومية في MudTail](/ar/guides/mudtail-journal-grid/) مكون واجهة مستقل. ولا تستعمله وحدة Finance اليوم:
  شاشتها تستعمل عرض الشجرة في MudTail.

## الصلاحيات

| الصلاحية | تسمح بـ |
| --- | --- |
| `erp-masterdata.read` | قراءة الشركات والعملات وأسعار الصرف |
| `erp-masterdata.write` | إنشائها وتغييرها |
| `erp-finance.accounts.read` | عرض دليل الحسابات |
| `erp-finance.accounts.write` | تغيير دليل الحسابات |

تظهر مداخل القائمة لكل مستخدم مسجل الدخول، وتقرر API ما يسمح لكل منهم. ومن يعمل على الدليل يحتاج أيضا إلى
`erp-masterdata.read`، لأن صفحة Finance تقرأ قائمة الشركات من MasterData.

## التشغيل

في كل مستودع وحدة بيئة تجربة Aspire خاصة. وهي تبني المنصة من المصدر، فضع نسخة من
[ModularBlazor.Platform](https://github.com/soft-square-net/ModularBlazor.Platform) في مجلد اسمه `Platform` بجانب
الوحدات، وشغل Docker، واضبط `GITHUB_PACKAGES_TOKEN` (رمز له `read:packages`):

```text
<workspace>/Platform
<workspace>/ModularBlazor.Module.ERP.MasterData
<workspace>/ModularBlazor.Module.ERP.Finance
```

```bash
# MasterData first: the Finance playground loads it too, from its build output
cd ModularBlazor.Module.ERP.MasterData
dotnet build
cd ../ModularBlazor.Module.ERP.Finance
dotnet run --project playground --launch-profile dev
```

افتح `http://localhost:5070` وادخل المستأجر `acme` بالحساب `acme-admin@modular.local` (صلاحيات الوحدتين) أو
`editor@modular.local` (قراءة فقط). كلمات مرور التطوير في ملف المنصة
`WebApi.Identity.Server/appsettings.Development.json`. تستعمل بيئات التجربة منافذ المختبر (5070 و5080 و5090)، فأوقف
المختبر وبيئات التجربة الأخرى أولا. ولتشغيل MasterData وحدها نفذ الأمر نفسه في مستودعها.

للتثبيت على منصة حقيقية، ارفع ملف zip لجزء الخادم من صفحة **Host modules** ثم مجمعي العميل من صفحة **Client modules**،
ومجمع `.Client` أولا. ثم اضبط إعدادات الوحدة:

| الإعداد | الوحدة | القيمة |
| --- | --- | --- |
| `Finance:ApiBaseUrl` | Finance | عنوان البوابة. مطلوب لإيجاد الشركات |
| `MasterData:ApiBaseUrl` | MasterData | عنوان البوابة. مطلوب فقط لربط شركة بوحدة تنظيمية |
| `MasterData:MaxPageSize` | MasterData | أكبر صفحة لأسعار الصرف، والافتراضي 100 |

الشاشتان بالعربية والإنجليزية.

هذه الخطوات مأخوذة من ملفات README والمصدر في المستودعات، ولم تنفذ أثناء كتابة هذه الصفحة.

## إنشاء وحدة ERP أخرى

استعمل `New-ErpModule.ps1` من قالب الوحدات: انظر
[وحدات ERP من القالب](/ar/backend/module-template-clean-architecture/#وحدات-erp).

## المصدر

[BuildingBlocks](https://github.com/soft-square-net/ModularBlazor.Module.ERP.BuildingBlocks) ·
[MasterData](https://github.com/soft-square-net/ModularBlazor.Module.ERP.MasterData) ·
[Finance](https://github.com/soft-square-net/ModularBlazor.Module.ERP.Finance)
