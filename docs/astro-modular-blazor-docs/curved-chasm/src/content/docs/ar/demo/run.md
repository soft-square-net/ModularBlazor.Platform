---
title: "تشغيل العرض"
description: "المتطلبات وأمر التشغيل والمنافذ والأوامر اليومية وكونسول العرض."
sidebar:
  order: 3
---


:::note
المنافذ والأمر في هذه الصفحة للعرض الأول. أما المجلد الحالي `demo/arabic-newsroom` فهو
[العرض العربي الثاني](/ar/demo/arabic-demo-2/)، بمنافذ أخرى ووحدات أكثر.
:::

## المتطلبات

- Windows وSDK لـ .NET 10 وDocker Desktop وNode.js (للمسجّل الآلي فقط).
- متغير البيئة `GITHUB_PACKAGES_TOKEN` (رمز `read:packages`) لبناء الوحدات.
- مستودعات `Platform` و`Readers` ومستودعات `Module.*` جنباً إلى جنب في مجلد واحد، كلٌّ على الإصدار الذي تريد عرضه.
  الوحدات الاختيارية: `Module.Audience` (النشرة البريدية) ووحدة خادم الإعلانات `ModularBlazor.Modules.Ads.Server`؛ تُثبَّت إن
  وُجدت بجوار الباقي وكان إصدار المنصة يدعمها.
- المنافذ `5170` (التطبيق) و`5180` (البوابة) و`5190` (الهوية) و`5225`/`5226` (البريد) و`5640` (القراء) حرة.
- اختياري: Ollama محلي على `11434` مع النموذج `qwen3:4b` لمشهد الذكاء الاصطناعي.

## أمر واحد

```powershell
cd ModularBlazor.Samples\demo\arabic-newsroom
powershell -ExecutionPolicy Bypass -File .\demo.ps1 start -ReposRoot D:\ASP\Claude\ModularBlazor\arabicdemo
```

المرة الأولى تبني وتثبّت الوحدات وتزرع البيانات (نحو 30–50 دقيقة)؛ وما بعدها دقائق. في النهاية يطبع الأمر الحسابات وكلمات
مرورها ويكتب `demo-links.html`.

| الأمر | ما يفعله |
| --- | --- |
| `demo.ps1 start` | يشغّل المنصة (ويبني ويثبّت ويزرع في المرة الأولى) |
| `demo.ps1 console` | يفتح كونسول العرض في المتصفح (`http://localhost:5180/demo/index.html`) |
| `demo.ps1 shift` | يضع الفريق في الخدمة من جديد ويستعيد القفل التجريبي؛ شغّله صباح العرض |
| `demo.ps1 unlock` | يفك مدير المستأجر قفل المحتوى المزروع بسبب مكتوب |
| `demo.ps1 switch-off` / `switch-on` | يوقف/يشغّل مفتاح مسارات العمل في المحتوى |
| `demo.ps1 stop` | يوقف المنصة؛ وتبقى البيانات |
| `demo.ps1 reset -Force` | يحذف بيانات العرض ليبدأ من الصفر |

## العناوين

| ما هو | العنوان |
| --- | --- |
| التطبيق (المؤسسة: `alfajr`) | `http://localhost:5170/login` |
| كونسول العرض | `http://localhost:5180/demo/index.html` |
| الموقع العام | `http://alfajr.localhost:5180` |
| صندوق البريد (Mailpit) | `http://localhost:5225` |
| Elsa Studio | `http://localhost:5180/studio/elsa/workflows` |

## قبل العرض بساعة

1. `demo.ps1 shift` ليكون الفريق مسجّل الحضور (الوردية تدوم 22 ساعة).
2. افتح الكونسول وتأكد أن المشهد الأول يفتح التطبيق.
3. سجّل الدخول **مرة واحدة** باسم `alfajr-admin@modular.local` (ليلى المنصور)، ثم لا تخرج: انتقل بـ«التصرف باسم».
4. جرّب التسجيل لعشر ثوانٍ (انظر [تسجيل الفيديو](/ar/demo/recording/)).
