---
title: تشغيل Real Estate محليا
description: "بناء وحدة Real Estate واختبارها وتثبيتها، وملعب Aspire مع اعادة التحميل عند الحفظ."
sidebar:
  label: التشغيل محليا
  order: 10
---

## البناء والاختبار

```bash
dotnet build
dotnet test
```

حزم المنصة من مصدر soft-square-net على GitHub Packages الذي يحتاج رمزا حتى وان كانت الحزم عامة: رمز وصول شخصي (classic) بصلاحية `read:packages` في متغير البيئة
`GITHUB_PACKAGES_TOKEN`. اصدار المنصة مثبت مرة واحدة في `global.json` (Module SDK `1.0.0-preview.46`).

| مشروع الاختبار | ماذا يختبر |
| --- | --- |
| `WebApi.Modules.RealEstate.UnitTests` | قواعد Core ومعالجات حالات الاستخدام بـ NSubstitute |
| `WebApi.Modules.RealEstate.IntegrationTests` | DbContext والتعيينات والمواصفات على SQLite |
| `Module.RealEstate.Tests` | وحدة العميل بـ bUnit بالانجليزية والعربية مع ملفات HTML ذهبية |
| `WebApi.Modules.RealEstate.WorkflowTests` | عدة العقود في المنصة على مسارات المراجعة الحقيقية في خادم اختبار |

تعاد كتابة الملفات الذهبية بـ `UPDATE_GOLDEN=1` وتراجع الفروق. بعد تغيير النموذج اضف ترحيلا لكل مزود قاعدة بيانات (`Add-Migration.ps1` من نسخة Platform). وبعد تغيير نقطة نهاية
صدر وثيقة OpenAPI من جديد (`Export-ModuleOpenApi.ps1`)؛ ويفشل فحص `OpenAPI` في CI اذا كان `src/openapi/realestate.json` قديما.

## التثبيت على مضيف

اضغط ناتج بناء `WebApi.Modules.RealEstate.Web` (`bin/<Configuration>/net10.0`) وارفعه في Host Modules (`/host-modules`، بصفة مسؤول المنصة) ثم فعله: تعمل ترحيلات المستاجر لكل
مستاجر وتظهر المسارات تحت `/api/realestate`. ارفع اجزاء العميل في Client Modules (`/client-modules`) وعميل API اولا (`soft.square.net.WebApi.Modules.RealEstate.Client.dll`
ثم `soft.square.net.Module.RealEstate.dll`). ارق المضيف قبل الوحدة اذا استعملت المراجعة (راجع [العقارات](/ar/modules/real-estate/listings/)).

## الملعب (playground)

`playground/` تطبيق Aspire AppHost (PostgreSQL وخدمة الهوية وWebApi واحد وعميل Blazor) يبني المنصة من نسخة
[ModularBlazor.Platform](https://github.com/soft-square-net/ModularBlazor.Platform) بجانب المستودع. يستعمل منافذ المختبر (الهوية 5090 وAPI 5080 والعميل 5070) فاوقف المختبر اولا.

```bash
dotnet run --project playground --launch-profile dev
```

| الملف الشخصي | ما يفعل |
| --- | --- |
| `dev` (الافتراضي) | يحمل الوحدة من ناتج بنائها مباشرة، للتطوير فقط، مثبتة ومفعلة عند البدء؛ حفظ ملف يعيد بناءها وتحميلها (نحو 5 الى 8 ثوان) |
| `install` | يبدا المنصة بدون الوحدة كما في الانتاج؛ ارفع `playground/out/realestate.zip` والملفين في `playground/out/client/` |

تحتاج اعادة التحميل عند الحفظ Module SDK `1.0.0-preview.43` او اعلى ونسخة Platform فيها اعادة التحميل للتطوير؛ ابدا بدونها بـ `-- --Playground:Watch=false`. في التطوير تزرع المنصة
المستاجرين `acme` و`globex`؛ يحصل `acme-admin@modular.local` على `realestate.*` ويحصل `editor@modular.local` على `realestate.read`. سجل الدخول في `http://localhost:5070` وافتح
**RealEstate**. تبقى البيانات في حجم Docker `realestate-playground-data` وفي `playground/.data`؛ احذفهما للبدء من جديد.
