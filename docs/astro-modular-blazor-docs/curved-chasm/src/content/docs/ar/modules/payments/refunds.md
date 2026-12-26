---
title: استرداد Payments
description: كيف يطلب الاسترداد ويعتمد في الصفحة أو عبر محرك Elsa ويرسل للمزود وما لم ينجز.
sidebar:
  label: الاسترداد
  order: 4
---

:::note[المصدر]
قرئ من `ModularBlazor.Module.Payments` على `main`: `README.md` و`PaymentsModule.cs` و`PaymentsWorkflowNames.cs` و`WorkflowEndpoints.cs` و`refund-approval.v1.json` ونقاط الاسترداد.
:::

## طلب واعتماد وإرسال

- `POST /intents/{id}/refunds` (`payments.refund.request`) مع `amountMinor` و`reason`: استرداد كامل أو جزئي لدفعة مدفوعة. ينتظر معتمدا.
- `POST .../refunds/{refundId}/approve` (`payments.refund.approve`): لا يجوز لك اعتماد طلبك. يرسل الاسترداد للمزود، والاعتماد مجددا يعيد المحاولة بالمفتاح نفسه. يحفظ معرف معاملة المزود على الاسترداد.
- `POST .../refunds/{refundId}/reject` مع سبب: لا يرسل شيء.
- حالات الاسترداد `Requested` و`Completed` و`Failed`. إن لم يجب المزود (5xx أو انتهاء مهلة) لا يعلم شيء فاشلا وتستعمل إعادة المحاولة المفتاح نفسه.

## الاعتماد عبر محرك سير العمل

الدفعة التي تحمل `UnitPath` (`/{root}/.../{unit}` بمعرفات من 32 رقما، تخزن وتعرض على الدفعة وتحمل في كل حدث `payments.*`) تعلن استرداداتها لمحرك سير العمل في المنصة: النطاق `payments` والسجل `refund` وحدث البدء `requested`. تسأل خطوة **Ask user** في المحرك من يملك `payments.refund.approve` في وحدة الدفعة أو وحدة فوقها، الأقرب أولا، ولا تسأل من طلب الاسترداد. أول جواب صالح يفوز، ثم تفعل الوحدة ما تفعله الصفحة (`approve` يرسل الاسترداد و`reject` يرفضه). الدفعة بلا وحدة تبقى على اعتماد الصفحة، واعتماد الصفحة يبقى متاحا أيضا. حين يتسلم المحرك استردادا تعرض صفحة الموظفين "يسأل معتمد في My work" بدل زري الاعتماد والرفض.

- **المسارات** `/api/payments/workflow/refunds/{id}/` `requested` و`approvers` و`approve` و`reject`: تحتاج `payments.workflow.command` الخاصة بعميل سير عمل النطاق فقط. يخزن معرف الأمر فتحصل إعادة المحاولة على الجواب نفسه.
- **سير العمل الافتراضي:** `Workflows/refund-approval.v1.json` (سؤال ثم اعتماد أو رفض).
- **الإعداد** (كما في عينة Leave): سجل عميل سير العمل في خدمة الهوية، واضبط `Workflows:Domains:payments:ClientId` و`:ClientSecret` على المضيفات، وامنح العميل `payments.workflow.command` في كل مستأجر، ويضبط مشغل المنصة `Elsa:Providers:payments = payments` في إعدادات وحدة `elsa`، ثم أعد تشغيل المضيفات التي تشغل `elsa`. لا تودع سرا في المستودع.

## غير منجز وغير متحقق منه

- لا إشارة سحب (لا يسحب استرداد) ولا مستويات مبالغ (مستوى واحد والعتبات تعديل في سير العمل).
- شغلت مجموعات العقود على المسارات الحقيقية في خادم اختبار فقط. لم يشغل المحرك مع هذه الوحدة من البداية إلى النهاية.
- لم يجرب استرداد Paymob على دفعة في بيئة تجريبية (انظر [المزودون](/ar/modules/payments/providers/)).
