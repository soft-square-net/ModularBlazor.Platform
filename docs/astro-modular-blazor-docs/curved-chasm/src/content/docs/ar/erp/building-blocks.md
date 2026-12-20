---
title: لبنات ERP المشتركة
description: المكتبة التي تشترك فيها كل وحدات ERP (المال والكميات والتقريب وأرقام المستندات المتسلسلة ورسائل الترحيل إلى Finance).
sidebar:
  order: 2
  label: BuildingBlocks
---

`ModularBlazor.Module.ERP.BuildingBlocks` مكتبة NuGet بلا أي اعتماديات. وهي **ليست** وحدة أثناء التشغيل: تشحن كل وحدة ERP
نسختها الخاصة. وتشير MasterData وFinance إلى الإصدار 0.1.0.

| النوع | الغرض |
| --- | --- |
| `Money` و`Quantity` | مبلغ مع عملته، وكمية مع وحدتها. لا تجمع عملتان أو وحدتان مختلفتان |
| `Amounts` | دقة قاعدة البيانات وخانات العملة والتقريب |
| `DocumentNumberKey` و`DocumentNumberFormat` | أرقام المستندات لكل شركة ونوع مستند وسنة |
| `PostingRequested` و`EntryPosted` و`PostingRejected` و`PostingEvents` | طلب قيد مستند من Finance، وجوابها |

## المال والتقريب

```csharp
var net = new Money(100m, "EGP");
var tax = (net * 0.14m).Round();                         // 14.00 EGP
var parts = new Money(100m, "EGP").Allocate([1, 1, 1]);  // 33.34, 33.33, 33.33
```

- لا يقرب شيء إلا بطلبك (`Round` و`Convert` و`Allocate`). والتقريب للنصف بعيدا عن الصفر.
- الخانات العشرية حسب ISO 4217: خانتان افتراضيا، وصفر لعملات مثل `JPY`، وثلاث لـ`KWD` و`BHD` و`JOD` وغيرها.
- كل عمود `decimal(19, scale)`: المال 4، والكمية 6، والتكلفة 6، وسعر الصرف 6.
- يقسم `Allocate` مبلغا حسب أوزان بحيث يساوي مجموع الأجزاء المبلغ تماما.

## أرقام المستندات

```csharp
new DocumentNumberFormat("INV-{yyyy}-{n:6}").Format(42, new DateOnly(2026, 12, 14)); // INV-2026-000042
```

في النمط `{n}` واحدة بالضبط (و`{n:6}` تملأ حتى ست خانات)، ويمكن استعمال `{yyyy}` و`{yy}` و`{mm}`. والأرقام دائما من 0 إلى
9. المكتبة تنسق فقط: أما صف العداد وقفله حتى لا تنقطع الأرقام فمن شأن قاعدة بيانات الوحدة.

## رسائل الترحيل

الرسائل عقد بين وحدة لديها ما يقيد وبين Finance. ترسل الوحدة الوقائع (نوع المستند والدور والمبلغ)، ولا ترسل حسابات ولا
مدينا ودائنا.

| الحدث | مرسله |
| --- | --- |
| `erp-<module>.posting-requested.v1` | الوحدة صاحبة المستند |
| `erp-finance.entry-posted.v1` | Finance |
| `erp-finance.posting-rejected.v1` | Finance، مع رمز ثابت وسبب |

:::note
هذه أنواع فقط. وحدة [Finance](/ar/erp/finance/) الحالية لا تعالج طلبات الترحيل. وتحمل الرسائل `CompanyId` رقميا، بينما تعرف
API وأحداث MasterData الشركة برمزها.
:::

## استعمالها في وحدة

الحزم في مستودع حزم soft-square-net على GitHub Packages. أضف `ModularBlazor.Module.ERP.*` إلى ربط مصدر الحزم في
`NuGet.Config`:

```xml
<packageSource key="soft-square-net">
  <package pattern="soft.square.net.*" />
  <package pattern="ModularBlazor.Module.ERP.*" />
</packageSource>
```

ينشر وسم `v*` ذلك الإصدار، وينشر التشغيل اليدوي لسير عمل Build في المستودع إصدارا تجريبيا (`0.1.0-ci.<run>`). ويضيف
`New-ErpModule.ps1` الإشارة إليها تلقائيا.

المصدر: [ModularBlazor.Module.ERP.BuildingBlocks](https://github.com/soft-square-net/ModularBlazor.Module.ERP.BuildingBlocks).
