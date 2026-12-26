---
title: واجهة Payments API
description: مسارات Payments تحت /api/payments مع الصلاحية التي يحتاجها كل مسار.
sidebar:
  label: واجهة API
  order: 7
---

:::note[المصدر]
قرئ من `ModularBlazor.Module.Payments` على `main`: `PaymentsRoutes.cs` وفئات النقاط. وثيقة OpenAPI في `src/openapi/payments.json`. كل نداء يحتاج مستخدما مسجل الدخول داخل مستأجر عدا webhook المزود.
:::

| المسار (تحت `/api/payments`) | الصلاحية | ماذا يفعل |
| --- | --- | --- |
| `POST /intents` | `payments.request` | طلب دفعة |
| `GET /intents?page=&pageSize=&state=` | `payments.read` | مدفوعات المستأجر الأحدث أولا |
| `GET /intents/{id}` | مسجل الدخول | دفعة بمعرفها العام، والدفعة المفتوحة المنتهية تنتهي هنا |
| `GET /methods` | مسجل الدخول | الطرق التي يختار منها الدافع الآن |
| `POST /intents/{id}/attempts` | مسجل الدخول | بدء الدفع: تحويل أو مرجع قسيمة |
| `POST /intents/{id}/confirm` | مسجل الدخول أو رابط الدافع | إنهاء الدفعة أو قراءتها عند المزود |
| `POST /intents/{id}/refunds` | `payments.refund.request` | طلب استرداد |
| `POST /intents/{id}/refunds/{refundId}/approve` و`.../reject` | `payments.refund.approve` | حسم استرداد |
| `POST /intents/{id}/fake-report?succeed=` | مسجل الدخول | للتطوير فقط، و404 ما لم يفعل المزود التجريبي |
| `GET /providers` و`GET /providers/available` و`PUT /providers/{provider}` | `payments.providers.manage` | حسابات المزودين |
| `POST /webhooks/{provider}` | مجهول | تقرير موقع من مزود |
| `POST /reconciliation/runs` و`GET /reconciliation/differences` و`POST /reconciliation/differences/{id}/resolve` | `payments.reconcile` | التسوية |
| `POST /housekeeping/expire` | `payments.maintain` | إغلاق المدفوعات المنتهية |
| `GET /privacy/export?payerRef=` | `payments.pii.export` | مدفوعات دافع واحد |
| `POST /privacy/erase` | `payments.pii.erase` | مسح مرجع دافع |
| `POST /workflow/refunds/{id}/requested` و`approvers` و`approve` و`reject` | `payments.workflow.command` | نداءات محرك سير العمل |

قواعد المجال وخسارة السباق تجيب بتفاصيل المشكلة (403 و404 و409). لرسائل قواعد الخادم نصوص عربية.

تطلب الوحدات الأخرى المدفوعات بـ `PaymentRequest` (في `Core/Contracts`) وتستمع لأحداث `payments.*` الموصوفة في [النظرة العامة](/ar/modules/payments/).
