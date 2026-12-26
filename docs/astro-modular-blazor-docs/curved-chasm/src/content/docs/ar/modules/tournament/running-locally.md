---
title: تشغيل Tournament محليا
description: "بناء وحدة Tournament واختبارها وتثبيتها، وملعب Aspire مع اعادة التحميل عند الحفظ."
sidebar:
  label: التشغيل محليا
  order: 8
---

## البناء والاختبار

```bash
dotnet build
dotnet test
```

حزم المنصة من مصدر soft-square-net على GitHub Packages الذي يحتاج رمزا حتى وان كانت الحزم عامة: رمز وصول شخصي (classic) بصلاحية `read:packages` في متغير البيئة
`GITHUB_PACKAGES_TOKEN`. اصدار المنصة مثبت في `global.json` (Module SDK `1.0.0-preview.26`).

| مشروع الاختبار | ماذا يختبر |
| --- | --- |
| `WebApi.Modules.Tournament.UnitTests` | قواعد Core (الجداول والنتائج والترتيب والتشكيلات) ومعالجات حالات الاستخدام |
| `WebApi.Modules.Tournament.IntegrationTests` | DbContext والتعيينات والمواصفات على SQLite |
| `Module.Tournament.Tests` | وحدة العميل بـ bUnit بالانجليزية والعربية مع ملفات HTML ذهبية |

تعاد كتابة الملفات الذهبية بـ `UPDATE_GOLDEN=1` وتراجع الفروق. بعد تغيير النموذج اضف ترحيلا لكل مزود قاعدة بيانات (`Add-Migration.ps1` من نسخة Platform). وبعد تغيير نقطة نهاية صدر
وثيقة OpenAPI من جديد (`Export-ModuleOpenApi.ps1`)؛ ويفشل فحص `OpenAPI` في CI اذا كان `src/openapi/tournament.json` قديما.

## التثبيت على مضيف

اضغط ناتج بناء `WebApi.Modules.Tournament.Web` وارفعه في Host Modules (`/host-modules`، بصفة مسؤول المنصة) ثم فعله: تعمل ترحيلات المستاجر لكل مستاجر وتظهر المسارات تحت `/api/tournament`.
ارفع اجزاء العميل في Client Modules (`/client-modules`) وعميل API اولا (`soft.square.net.WebApi.Modules.Tournament.Client.dll` ثم `soft.square.net.Module.Tournament.dll`).

## الملعب (playground)

`playground/` تطبيق Aspire AppHost (PostgreSQL وخدمة الهوية وWebApi واحد وعميل Blazor) يبني المنصة من نسخة
[ModularBlazor.Platform](https://github.com/soft-square-net/ModularBlazor.Platform) بجانب المستودع، على منافذ المختبر (الهوية 5090 وAPI 5080 والعميل 5070؛ اوقف المختبر اولا).

```bash
dotnet run --project playground --launch-profile dev
```

الملف الشخصي `dev` يحمل الوحدة من ناتج بنائها مباشرة ويعيد تحميلها عند حفظ ملف (يحتاج Module SDK `1.0.0-preview.26` او اعلى؛ عطله بـ `-- --Playground:Watch=false`). الملف `install` يبدا بدون الوحدة
لترفع `playground/out/tournament.zip` والملفين في `playground/out/client/`. في التطوير تزرع المستاجرين `acme` و`globex`؛ يحصل `acme-admin@modular.local` على `tournament.*` ويحصل
`editor@modular.local` على `tournament.read`. سجل الدخول في `http://localhost:5070` وافتح **Tournaments**. تبقى البيانات في حجم Docker `tournament-playground-data` وفي `playground/.data`.
