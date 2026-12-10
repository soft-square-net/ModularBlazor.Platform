---
title: "الدرس 1: أول تشغيل في عشر خطوات"
description: "من مجلد فارغ إلى كونسول يعمل، مع نقطة تحقق بعد كل خطوة."
sidebar:
  order: 7
---


**المدة:** 10 دقائق عملاً + وقت البناء · **المستوى:** مبتدئ · **ما ستتعلمه:** تشغيل العرض والتأكد من سلامته.

| # | افعل | تحقق |
| --- | --- | --- |
| 1 | أنهِ [الإعداد](/ar/demo/setup/) | `docker info` و`dotnet --version` يردّان بلا خطأ |
| 2 | `cd ModularBlazor.Samples\demo\arabic-newsroom` | `dir` يُظهر `demo.ps1` |
| 3 | `$env:GITHUB_PACKAGES_TOKEN = '...'` | `$env:GITHUB_PACKAGES_TOKEN.Length` أكبر من صفر |
| 4 | `powershell -ExecutionPolicy Bypass -File .\demo.ps1 start -ReposRoot <مجلدك>` | تظهر عناوين `== ...` بالتوالي |
| 5 | انتظر `== Ready` (30–50 دقيقة أول مرة) | تُطبع الحسابات و`demo-links.html` يُكتب |
| 6 | شغّل `demo.ps1 console` أو افتح `http://localhost:5180/demo/index.html` | تظهر بطاقات المشاهد |
| 7 | اضغط «افتح الشاشة» في المشهد الأول | يفتح التطبيق على شاشة الدخول للمؤسسة `alfajr` |
| 8 | سجّل الدخول بحساب `alfajr-admin@modular.local` وكلمة المرور المطبوعة | تظهر لوحة التحكم بالعربية من اليمين إلى اليسار |
| 9 | افتح `http://alfajr.localhost:5180/` | الموقع العام يعرض أخباراً عربية |
| 10 | `demo.ps1 stop` ثم `demo.ps1 start` | يعود `== Ready` خلال دقائق وبياناتك كما هي |

:::tip[أين كلمة المرور؟]
تُطبع مرة عند `start` وتبقى في `.data/secrets.json`. هي واحدة لكل حسابات العرض على جهازك.
:::

## إن لم تنجح خطوة

- الخطوة 4: `GITHUB_PACKAGES_TOKEN` فارغ أو بلا `read:packages`. أعد ضبطه في الجلسة نفسها.
- الخطوة 5: توقف عند `Docker`؟ شغّل Docker Desktop. توقف عند «earlier setup stopped half way»؟ `demo.ps1 reset -Force` ثم `start`.
- الخطوة 6: يعرض الكونسول واجهة Elsa بدل الكونسول؟ العنوان يجب أن ينتهي بـ `/demo/index.html` لا `/demo/`.
- الخطوة 8: «بيانات غير صحيحة»؟ تأكد من المؤسسة `alfajr` وانسخ كلمة المرور من `.data/secrets.json`.

انتقل إلى [الدرس 2](/ar/demo/tutorial-2-story/).
