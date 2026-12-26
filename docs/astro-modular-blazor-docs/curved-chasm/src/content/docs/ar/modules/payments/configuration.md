---
title: إعدادات Payments
description: إعدادات Payments الثلاثة وقيمها الافتراضية وأين توجد أسرار المزودين وإعدادات هوية سير العمل.
sidebar:
  label: الإعدادات
  order: 6
---

:::note[المصدر]
قرئ من `ModularBlazor.Module.Payments` على `main`: `PaymentsModule.cs` (قيم البيان) و`PaymentsOptions.cs`.
:::

تتغير من صفحة Host Modules في القسم `Payments`.

| المفتاح | الافتراضي | المعنى |
| --- | --- | --- |
| `Payments:MaxPageSize` | `100` | أكبر صفحة تعيدها قائمة المدفوعات |
| `Payments:FakeProviderEnabled` | `false` | يسجل المزود التجريبي داخل العملية ومساره للمحاكاة. للتطوير والاختبار فقط. |
| `Payments:SweepIntervalMinutes` | `5` | وتيرة إغلاق المدفوعات المنتهية لكل مستأجر نشط. `0` يوقف الجدولة. |

اعتمادات المزودين **ليست** إعدادات: تخزن لكل مستأجر كسر محمي للكتابة فقط عبر `PUT /providers/{provider}` ([المزودون](/ar/modules/payments/providers/)). إعدادات عميل سير العمل (`Workflows:Domains:payments:ClientId` و`:ClientSecret` و`Elsa:Providers:payments`) موصوفة في [الاسترداد](/ar/modules/payments/refunds/).
