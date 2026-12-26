---
title: تسوية Payments وصيانتها
description: مقارنة تقرير المزود بمدفوعاتنا وإغلاق المدفوعات المنتهية بجدول أو يدويا وتصدير مرجع الدافع أو مسحه.
sidebar:
  label: التسوية والصيانة
  order: 5
---

:::note[المصدر]
قرئ من `ModularBlazor.Module.Payments` على `main`: `ReconciliationUseCases.cs` و`HousekeepingUseCases.cs` و`PaymentsExpirySweeper.cs` وفئات النقاط.
:::

## التسوية (`payments.reconcile`)

الصفحة `/payments/reconciliation`. تسجل الفروقات و**لا تغير شيئا**.

- `POST /reconciliation/runs` مع `provider` و`from` و`to` (نافذة حتى 31 يوما) و`lines` اختياريا: تقرير مستورد (`providerRef` و`paid` و`amountMinor` و`currency`). بدون `lines` تسأل الوحدة المزود، وهذا لا يدعمه إلا محول يستطيع سرد المعاملات.
- `GET /reconciliation/differences?state=` يسرد ما وجدته الجولات: مدفوع عند المزود فقط ومدفوع عندنا فقط ومجهول عند المزود ومبلغ مختلف.
- `POST /reconciliation/differences/{id}/resolve` مع `note` يغلق فرقا (مدقق).

## إغلاق المدفوعات المنتهية

- خدمة خلفية تغلق المدفوعات المنتهية لكل مستأجر نشط بعد دقيقة من تحميل الوحدة ثم كل `Payments:SweepIntervalMinutes` (الافتراضي 5، و`0` يوقفها والمسار يعمل). حتى 20 دفعة لكل مستأجر في الدورة. كل دفعة تغلق تنشر `payments.intent-expired.v1` وتدقق باسم "system". آمنة على كل النسخ.
- `POST /housekeeping/expire` (`payments.maintain`) يفعل ذلك يدويا 100 في المرة (`more` بقيمة true تعني ناد مجددا).

## خصوصية الدافع

الصفحة `/payments/housekeeping` ("Upkeep" في القائمة).

- `GET /privacy/export?payerRef=` (`payments.pii.export`): المدفوعات المحفوظة لمرجع دافع واحد، حتى 500، ويدقق ببصمة.
- `POST /privacy/erase` (`payments.pii.erase`): يمسح المرجع من مدفوعاته. تبقى المبالغ والإيصالات والمحاولات والاستردادات. يدقق ببصمة.

مدد الاحتفاظ (كم تبقى المدفوعات وسجل التدقيق) قرار المالك: لا يحذف شيء بالعمر.

## حدود المعدل

المسارات العامة محدودة لكل عنوان ودفعة في ذاكرة كل نسخة: الـ webhooks 120 في الدقيقة وبدء الدفع أو تأكيده 30 في الدقيقة. تجاوز الحد يجيب 429 مع `Retry-After`. خلف وكيل يجب أن يضبط المضيف العنوان المعاد توجيهه.
