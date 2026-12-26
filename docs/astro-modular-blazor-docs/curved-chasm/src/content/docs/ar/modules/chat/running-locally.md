---
title: تشغيل Chat محليا
description: بناء الوحدة وتثبيتها على مضيف والملعب (playground) بـ Aspire مع ملفاته وحساباته.
sidebar:
  label: التشغيل محليا
  order: 8
---

:::note[المصدر]
قرئ من `ModularBlazor.Module.Chat` على `main`: `README.md` و`playground/` وبنية الحل.
:::

## الطبقات

`WebApi.Modules.Chat.Core` (مجمع Conversation) و`.UseCases` (أوامر واستعلامات Mediator) و`.Infrastructure` (`ChatDbContext` وهجرات المستأجر لكل مزود قاعدة بيانات) و`.Web` (التجميعة الرئيسية وجدول مسارات Carter ونقاط REPR) و`.Client` (عميل NSwag مكتوب الأنواع، وحدة عميلة مخفية) و`Module.Chat` (الوحدة العميلة بملفي `i18n/en.json` و`i18n/ar.json`). رسائل الصفحة بالعربية تبحث بنص الخادم الإنجليزي، فأي رسالة خادم جديدة تحتاج مدخلا في `ar.json` لتقرأ جيدا بالعربية.

## البناء

```bash
dotnet build
dotnet test
```

حزم المنصة من موجز GitHub Packages لـ soft-square-net وتحتاج رمزا بصلاحية `read:packages` في `GITHUB_PACKAGES_TOKEN` رغم أن الحزم عامة. إصدار المنصة مثبت في `global.json`. بعد تغيير نقطة نهاية صدر وثيقة OpenAPI من جديد وأودعها مع العميل المولد.

## التثبيت على مضيف

اضغط ناتج بناء `WebApi.Modules.Chat.Web` وارفعه في صفحة Host Modules (`/host-modules` كمسؤول منصة) ثم فعله. تعمل هجرات المستأجرين لكل مستأجر وتربط المسارات تحت `/api/chat`. ثم ارفع الأجزاء العميلة في Client Modules (`/client-modules`)، عميل الـ API أولا: `soft.square.net.WebApi.Modules.Chat.Client.dll` ثم `soft.square.net.Module.Chat.dll`.

## الملعب

`playground/` هو AppHost بـ Aspire (PostgreSQL وخدمة الهوية وWebApi واحد وعميل Blazor وحاوية LiveKit) يبنى من نسخة Platform بجوار المستودع.

```bash
dotnet run --project playground --launch-profile dev
```

- `dev` يحمل الوحدة من ناتج بنائها مثبتة ونشطة عند البدء (للتطوير فقط).
- `install` يبدأ المنصة بدونها كما في الإنتاج: ارفع `playground/out/chat.zip` وملفي dll العميلين.
- المنافذ منافذ المختبر (الهوية 5090 والـ API 5080 والعميل 5070) فأوقف المختبرات الأخرى. الـ API في `http://localhost:5080/scalar`.
- المستأجران `acme` و`globex` مزروعان. في `acme` يملك `acme-admin@modular.local` الصلاحية `chat.*` و`editor@modular.local` الصلاحية `chat.read`. كلمات المرور في إعدادات التطوير لخدمة الهوية في المنصة.
- `Playground:Sfu=off` يتخطى حاوية LiveKit. احذف مجلد Docker المسمى `chat-playground-data` والمجلد `playground/.data` للبدء من جديد.

للمحادثة مع مؤسسة أخرى انظر [المحادثات مع مؤسسات أخرى](/ar/modules/chat/organisations/). الوسائط لا تجرب إلا على جهاز حقيقي.
