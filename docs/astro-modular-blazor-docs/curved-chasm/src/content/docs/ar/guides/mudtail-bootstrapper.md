---
title: أداة التجميع MudTail Bootstrapper
description: "اختر أجزاء MudTail التي تستخدمها وابن ملف CSS وملف JavaScript مطابقين لها."
sidebar:
  order: 21
---

تبني أداة التجميع (المجلد `src/MudTail/scripts/bootstrap/`) ملف أنماط واحدا وملف سكربت واحدا يضمان نواة
[Lite](/ar/guides/mudtail-lite/) والأجزاء التي تختارها فقط. استخدمها حين تحتاج الصفحة مثلا إلى التبويبات وجدول
البيانات، ولا ينبغي أن تحمل شريط الإرساء أو محرر الشيفرة.

## الاستخدام

نفذ هذه الأوامر في `src/MudTail` بعد `npm install`:

```powershell
npm run bootstrap -- list                                  # the components, and what each requires
npm run bootstrap -- resolve datatable tabs                # what the selection pulls in, and what it leaves out
npm run bootstrap -- build my-admin datatable lookups      # writes dist/bootstrap/my-admin/
```

يكتب البناء `<name>.css` و`<name>.js` و`report.json` (الاختيار، والمتطلبات المضافة، والأحجام). اسم الحزمة حروف
صغيرة وأرقام وشرطات. ويغير `--out <dir>` مجلد الإخراج. وعدم اختيار شيء يعطي النواة وحدها. والمعرف المكتوب خطأ يعد
خطأ، فلا يسقط جزء بصمت.

## استخدام المخرجات

حمل ملف الأنماط بوسم `<link>` والسكربت كوحدة ES. ويبقي السكربت `gsap` و`lucide` و`monaco-editor` **استيرادات
مجردة**، فمرره عبر المجمع لديك أو أعط الصفحة خريطة استيراد (import map).

```js
import { initTheme, MudDataTable } from './dist/bootstrap/my-admin/my-admin.js';
import './dist/bootstrap/my-admin/my-admin.css';

initTheme();
```

تضم الحزمة النواة. فلا تحمل `mudtail` أو `mudtail/lite` في الصفحة نفسها: ستكون نسخة ثانية من النسق واللغة
والأيقونات.

## ما في النواة

متغيرات النسق، والأساس، والشبكة، والخطوط، والأزرار، والنماذج، والبطاقات، والتلميح، والترجمة، والأيقونات، وسلوكيات
`data-mud`، ونظام الإضافات.

## المكونات

| المعرف | المتطلبات (تضاف تلقائيا) |
| --- | --- |
| `accordion` و`tabs` و`dialogs` و`drawers` و`windows` و`progress` | لا شيء |
| `loading` | `progress` |
| `edit-form` | `dialogs` و`loading` |
| `datatable` | `edit-form` و`dialogs` و`loading` |
| `lookups` و`stat-hero` و`tree` و`dock` و`richtext` و`monaco` و`designer` و`journal-entry-grid` و`calendar` و`task-calendar` | لا شيء |
| `explorer` | `tree` |
| `image-editor` | `loading` و`progress` |
| `appbar` و`df-blocks` و`site` | لا شيء؛ أنماط فقط |

تتبع المتطلبات إلى آخرها: فـ `datatable` تجلب أيضا `progress` عبر `loading`.

و`site` هي أنماط الموقع العام (التحريرية والرياضية والمعرض وهيكل الموقع). أما سكربتات معرض الصور والشريط الإخباري
والقائمة الكبيرة والإظهار فهي في النواة أصلا. ويبقى على مضيفك تقديم Monaco وعماله (workers) للجزء `monaco`.

## كيف تبنى

ملف الأنماط ملف SCSS مولد يستدعي بـ `@use` الأجزاء المختارة، ويترجمه sass. والسكربت وحدة مولدة تعيد تصدير مداخل
Lite المختارة، ويجمعها Vite ويحذف غير المستخدم. والمصادر هي نفسها المستخدمة في البناء الكامل وبناء Lite.

ويسرد `manifest.mjs` كل جزء: ملفات أنماطه، ومداخل سكربتاته، ووحداته، ومتطلباته `requires`، وأسماء أصناف تميزه. وأي
جزء Lite جديد يحتاج إلى سطر فيه، ويفحص ذلك اختبار.

## الحدود

- **لا يمكن اختيارها:** إضافات المحرك (Animator) والفيديو وXR والإعلانات والخرائط، فلها بناء مستقل، وإضافتا
  [التقويم](/ar/guides/mudtail-calendar/) و[تقويم المهام](/ar/guides/mudtail-task-calendar/)، فهما ليستا في البيان بعد.
- يحتوي سكربت النواة دائما على بعض المحددات المساعدة مثل `mud-appbar` و`mud-toolbar` و`mud-drawer` و`mud-tabs`.
  والمضمون غيابه للجزء غير المختار هو **أنماطه** فقط.
