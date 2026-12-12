---
title: MudTail Lite
description: نسخة MudTail الخفيفة للمواقع العامة، وفيها النواة فقط. ملف أنماط بحجم 26 كيلوبايت ومدخل جافاسكربت للنواة، وكل جزء آخر (جدول البيانات والحوارات والتبويبات والنوافذ والمحررات) إضافة تضيفها بسطر واحد.
sidebar:
  order: 16
---

يحمل MudTail الكامل (`mudtail.css` و`mudtail`) كل المكونات. والموقع العام (أخبار أو صفحة هبوط أو نموذج) يستخدم قليلا منها.
**Lite** هو الشيفرة نفسها مقسومة إلى قسمين: **نواة** فيها ما تحتاجه أغلب الصفحات، و**إضافات**، واحدة لكل جزء آخر، لا
تضيفها إلا حيث تستخدمها. والبناء الكامل لم يتغير.

## ما في النواة وما هو إضافة

| | النواة (تحمل دائما) | الإضافات (باختيارك) |
| --- | --- | --- |
| **الأنماط** `mudtail.lite.css` | رموز السمة (فاتحة وداكنة)، والأساس، وشبكة التخطيط، والخطوط، والارتفاع والتدوير، والأزرار، والنماذج، والبطاقات | `datatable` و`dialogs` و`windows` و`drawers` و`tabs` و`appbar` و`accordion` و`loading` و`progress` و`edit-form` و`stat-hero` و`lookups` و`df-blocks` |
| **جافاسكربت** `mudtail/lite` | السمة، والترجمة والاتجاه (والعربية فيها)، والأيقونات، وسلوكيات `data-mud`، ونظام الإضافات، والزر، والتلميح، وقواعد التحقق من النماذج | `accordion` و`datatable` و`designer` و`dialogs` و`dock` و`drawers` و`edit-form` و`explorer` و`image-editor` و`loading` و`lookups` و`monaco` و`progress` و`richtext` و`stat-hero` و`tabs` و`tree` و`windows` |

المحررات الثقيلة (`monaco` و`richtext` و`image-editor` و`designer` و`explorer` و`dock` و`tree`) إضافات جافاسكربت، وأنماطها
هي الحزم في `dist/packs/` (`monaco.css` و`richtext.css` و`tree.css` وغيرها)، تربطها في الصفحات التي تستخدمها فقط. وليست
من إضافات أنماط Lite.

## الأحجام

من بناء محلي للفرع `main` (`npm run build:css:lite` و`npm run build:lite`)، بالبايت قبل الضغط:

| القطعة | الكامل | Lite |
| --- | --- | --- |
| الأنماط | `mudtail.css` ‏230,805 (34,844 مضغوطا) | `mudtail.lite.css` ‏**26,085** (5,004 مضغوطا) |
| مدخل جافاسكربت | `mudtail.js` ‏490,647 (ملف واحد؛ 130,195 مضغوطا) | `mudtail.lite.js` ‏57,588، مع 7 أجزاء مشتركة يستوردها: **94,215 في 8 ملفات** (نحو 31 كيلوبايت مضغوطا) |

تضيف الإضافة جزءها فقط. تتراوح إضافات الأنماط من `appbar.css` (705) إلى `datatable.css` (14,397). ومن إضافات
جافاسكربت: `tabs.js` ‏2,760 و`datatable.js` ‏47,061، فوق أجزاء النواة التي تشاركها.

## استخدام الأنماط

```html
<link rel="stylesheet" href="/node_modules/mudtail/dist/mudtail.lite.css" />
```

أو من مجمع حزم أو تخطيط Astro، عبر تصدير الحزمة:

```js
import 'mudtail/mudtail.lite.css';
```

تحوي أنماط النواة رموز السمة، ومنها السمة الداكنة (`data-theme="dark"`). وهي القواعد نفسها في البناء الكامل، دون
الإضافات. وتنسق أيضا التلميح (`.mud-tooltip`) ونص قارئ الشاشة (`.mud-sr-only`)، فلا تحتاج نواة جافاسكربت إلى
أنماط إضافة لهما. أما الإكمال التلقائي فتنسقه `lookups.css`.

### إضافة أنماط إضافة

تبنى أنماط الإضافة إلى `dist/lite/plugins/<name>.css`. وهي تستخدم رموز السمة، فيجب أن يكون **`mudtail.lite.css` في
الصفحة أيضا**. اربط ما تحتاجه الصفحة فقط:

```html
<link rel="stylesheet" href="/node_modules/mudtail/dist/mudtail.lite.css" />
<link rel="stylesheet" href="/node_modules/mudtail/dist/lite/plugins/tabs.css" />
```

تصدر الحزمة `mudtail/lite/plugins/*`، فيستطيع مجمع الحزم استيرادها بالاسم (`mudtail/lite/plugins/tabs.css`).

وإن كنت تبني Sass بنفسك فأعد إضافة إلى بناء Lite بإلغاء التعليق عن سطرها في `src/styles/lite/mudtail.lite.scss` (مثل
`@use "plugins/tabs";`) ثم شغل `npm run build:css:lite`. وملف الإضافة سطر `@use` واحد للجزء نفسه من Sass الذي يستخدمه
البناء الكامل، فالقواعد متطابقة.

## استخدام جافاسكربت

```js
import { t, setLocale, initTheme, createMudButton } from 'mudtail/lite';
```

تصدر النواة ما يصدره البناء الكامل لتلك الأجزاء بالأسماء نفسها: `initTheme` و`updateTheme` و`t` و`setLocale`
و`getDirection` و`setDirection` و`autoInit` و`registerBehavior` و`registerIcons` و`createMudButton` و`attachTooltip`
وقواعد التحقق وواجهة الإضافات (`definePlugin` و`use` و`loadPlugin`).

ولا تصدر **أجزاء** الإضافات (`MudDataTable` و`MudTabs` و`MudDialog` وغيرها). استوردها من مدخل إضافتها.

### إضافة جافاسكربت إضافة

استيراد واحد لكل إضافة، باسم الملف:

```js
import 'mudtail/lite';                       // النواة
import { MudTabs } from 'mudtail/lite/tabs'; // إضافة
```

صادرات الإضافة هي الأسماء نفسها التي يصدرها البناء الكامل لذلك الجزء، فينتقل الكود المكتوب للبناء الكامل بتغيير مسار
الاستيراد فقط. مثلا يصدر `mudtail/lite/datatable` الصنف `MudDataTable` ودوال الاستعلام (`createQuery` و`applyQuery`
و`fromPagedResponse` وغيرها)، ويصدر `mudtail/lite/windows` الدوال `openWindow` و`getWindowManager` والصنفين `MudWindow`
و`MudWindowManager`.

تبنى النواة والإضافات معا وتتشارك أجزاءها (`dist/lite/chunks/`)، فتوجد **السمة واللغة والأيقونات والسلوكيات مرة واحدة في
الصفحة**. لا تحمل `mudtail` (البناء الكامل) وإضافة من Lite في صفحة واحدة: لكل منهما نسخته من تلك الحالة.

تبقى `gsap` و`lucide` و`monaco-editor` خارجية في هذا البناء، وتأتي من تبعيات MudTail في مجمع الحزم.

## الجمع بين أنماط الإضافة وجافاسكربتها

تعمل أنماط الإضافة وجافاسكربتها التي تحمل الاسم نفسه معا:

| الجزء | أنماط الإضافة | جافاسكربت الإضافة |
| --- | --- | --- |
| التبويبات | `lite/plugins/tabs.css` | `mudtail/lite/tabs` |
| جدول البيانات | `lite/plugins/datatable.css` | `mudtail/lite/datatable` |
| الحوارات | `lite/plugins/dialogs.css` | `mudtail/lite/dialogs` |
| النوافذ | `lite/plugins/windows.css` | `mudtail/lite/windows` |
| الأدراج | `lite/plugins/drawers.css` | `mudtail/lite/drawers` |
| الأكورديون | `lite/plugins/accordion.css` | `mudtail/lite/accordion` |
| التحميل | `lite/plugins/loading.css` | `mudtail/lite/loading` |
| التقدم | `lite/plugins/progress.css` | `mudtail/lite/progress` |
| نموذج التحرير | `lite/plugins/edit-form.css` | `mudtail/lite/edit-form` |
| بطاقة الإحصاء | `lite/plugins/stat-hero.css` | `mudtail/lite/stat-hero` |
| البحث (الإكمال التلقائي) | `lite/plugins/lookups.css` | `mudtail/lite/lookups` |

و`appbar` و`df-blocks` إضافتا أنماط بلا إضافة جافاسكربت. أما `dock` و`tree` و`explorer` و`image-editor` و`monaco`
و`richtext` و`designer` فإضافات جافاسكربت أنماطها الحزم في `dist/packs/`.

## تعلمها خطوة بخطوة

في عرض MudTail التوضيحي دليل من أربع صفحات عن Lite، فيه 12 مثالا حيا لا تحمل إلا ملفات Lite. شغل العرض
(`npx vite --port 3001` في `src/MudTail`، انظر [الاستضافة](/ar/guides/hosting/))، ثم افتح:

1. [ابدأ من هنا](http://localhost:3001/#/components/lite): هل Lite مناسبة لموقعك، وماذا توفر، وصفحتك الأولى.
2. [ملف الأنماط](http://localhost:3001/#/components/lite-css): ربط الملف، والأزرار، والبطاقات على الشبكة، ونموذج، وإضافة جزء واحد.
3. [السكربت](http://localhost:3001/#/components/lite-js): سلوك لعناصرك، وإضافة التبويبات وجدول البيانات، وتحميل الجزء عند الحاجة فقط.
4. [السمة والاتجاه من اليمين](http://localhost:3001/#/components/lite-theme): السمة بالأنماط وحدها، والعربية والاتجاه من اليمين، والانتقال إلى النسخة الكاملة.

الدليل بالإنجليزية والعربية. هذه الروابط تعمل فقط والعرض يعمل على جهازك.

## البناء

من `src/MudTail`:

```bash
npm run build           # يشغل build:lib وbuild:lite و... وbuild:css وbuild:css:lite
npm run build:lite      # جافاسكربت فقط (vite build --mode lite)
npm run build:css:lite  # الأنماط فقط (sass، من src/styles/lite)
```

يجد بناء جافاسكربت إضافة لكل ملف في `src/lite/plugins/`، فإضافة جزء جديد تعني إضافة ملف واحد هناك يعيد التصدير من وحدة
الجزء (انظر الباقي) ثم `npm run build:lite`. وتربط الحزمة `./lite/*` بـ`dist/lite/plugins/*.js`، فيعمل الاستيراد دون
تغيير آخر.

## الاختبارات

يغطي `npm test` هذا التقسيم:

- تبقي أنماط Lite النواة (الأزرار والبطاقات والمدخلات والتموج ورموز السمة والسمة الداكنة) وليس فيها محددات الإضافات
  (`.mud-datatable` و`.mud-dialog` و`.mud-tabs` و`.mud-drawer` وباقيها). والبناء الكامل ما زال يحويها.
- كل إضافة أنماط تبنى إلى ملف أنماط غير فارغ خاص بها، وسطر `@use` واحد يعيد إضافة إلى البناء.
- لا يصل رسم مصدر النواة إلى أي جزء مستبعد. ولا شيفرة للأجزاء المستبعدة في النواة المبنية، وكل علامة منها موجودة في
  إضافتها.
- تحمل كل إضافة من `dist`. وتصدر النواة واجهتها لا الإضافات.

:::note[لم يتحقق منه]
كتبت هذه الصفحة من المصدر والاختبارات وبناء محلي للفرع `main`. لم تحمل Lite في متصفح من أجلها، ولم يشغل مسار Sass `@use` (إلغاء
التعليق عن سطر إضافة).
:::
