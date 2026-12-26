---
title: تشغيل Payments محليا
description: بناء الوحدة وتثبيتها على مضيف والملعب (playground) بـ Aspire مع المزود التجريبي.
sidebar:
  label: التشغيل محليا
  order: 8
---

:::note[المصدر]
قرئ من `ModularBlazor.Module.Payments` على `main`: `README.md` و`playground/`.
:::

```bash
dotnet build
dotnet test
```

حزم المنصة تحتاج `GITHUB_PACKAGES_TOKEN` (رمز بصلاحية `read:packages`)، وإصدار المنصة مثبت في `global.json`. بعد تغيير نقطة نهاية صدر وثيقة OpenAPI من جديد وأودعها مع العميل المولد.

**التثبيت:** اضغط ناتج بناء `WebApi.Modules.Payments.Web` وارفعه في Host Modules (`/host-modules`) وفعله. ثم ارفع الأجزاء العميلة في Client Modules (`/client-modules`)، عميل الـ API أولا: `soft.square.net.WebApi.Modules.Payments.Client.dll` ثم `soft.square.net.Module.Payments.dll`.

**الملعب:** `dotnet run --project playground --launch-profile dev` يشغل PostgreSQL وخدمة الهوية وWebApi وعميل Blazor من نسخة Platform بجوار المستودع (المنافذ 5090 و5080 و5070). الملف `install` يبدأ المنصة بدون الوحدة لترفع `playground/out/payments.zip`. المستأجران `acme` و`globex` مزروعان، ويملك `acme-admin@modular.local` الصلاحية `payments.*` و`editor@modular.local` الصلاحية `payments.read` في `acme`. فعل `Payments:FakeProviderEnabled` لتجرب دفعة دون أي مزود حقيقي. الـ API في `http://localhost:5080/scalar`. احذف مجلد Docker المسمى `payments-playground-data` والمجلد `playground/.data` للبدء من جديد.

ما زال README يقول إن بند القائمة في الملعب يفتح "صفحة Notes" (بقايا من القالب)، والبنود الفعلية Payments وReconciliation وUpkeep.
