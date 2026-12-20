---
title: التقويم
description: "إضافة التقويم في MudTail: عرض شهري لاختيار تاريخ أو مدة، مع استخدام لوحة المفاتيح والنسق الفاتح والداكن والاتجاه من اليمين إلى اليسار."
sidebar:
  order: 22
---

إضافة `calendar` (المجلد `src/MudTail/src/calendar/`) عرض شهري لاختيار تاريخ واحد أو مدة بين تاريخين. ولتخطيط المهام
والورديات انظر [تقويم المهام](/ar/guides/mudtail-task-calendar/).

:::note
تستخدم الإضافة من مصدرها. ليس لها ملف مبني ولا تصدير في الحزمة بعد، ولا تشحنها `UI.MudTail`، ولا يوجد لها مكون
Razor، ولا تستطيع [أداة التجميع](/ar/guides/mudtail-bootstrapper/) تضمينها.
:::

## الاستخدام

```js
import { use, createComponent } from 'mudtail';
import calendar from './calendar/plugin.js';   // src/MudTail/src/calendar/plugin.js; adjust the path

use(calendar);
const cal = createComponent('calendar', host,
  { mode: 'range', value: { start: '2026-12-20', end: '2026-12-24' } },
  {
    change: (e) => console.log(e.start, e.end, e.days),
    navigate: (e) => console.log(e.month),     // 'YYYY-MM'
  });
```

التواريخ نصوص بصيغة `YYYY-MM-DD` لأيام محلية، فلا تزيحها المناطق الزمنية.

| الخيار | المعنى |
| --- | --- |
| `mode` | `'single'` (الافتراضي) أو `'range'` |
| `value` | تاريخ، وللمدة `{ start, end }` (يجوز غياب أي منهما) |
| `month` | الشهر المعروض أولا، والافتراضي شهر الاختيار وإلا شهر اليوم |
| `firstDay` | من `0` (الأحد، الافتراضي) إلى `6` (السبت) |
| `locale` | لتنسيق الأسماء والأرقام، والافتراضي `lang` الصفحة وإلا `en` |
| `dir` | `ltr` أو `rtl`، والافتراضي اتجاه الصفحة |
| `today` | تاريخ يعد هو اليوم |

- **الأحداث:** `change` (وفيه `mode` و`value` و`start` و`end` و`days`) و`navigate` (وفيه `month`).
- **الدوال:** `getValue` و`getRange` و`setValue` و`goTo(day)` و`today` و`focus` و`dispose`.
- في المدة يفتحها الاختيار الأول ويغلقها الثاني بأي ترتيب، والاختيار بعد ذلك يبدأ مدة جديدة.
- يعرض الشهر ستة أسابيع دائما، فلا يقفز ارتفاعه.
- ويعطي `getPlugin('calendar')` أيضا القواعد دون DOM (مثل `monthGrid` و`moveFocus` و`applySelection`).

تتبع التسميات (بالعربية والإنجليزية) لغة MudTail، أما `locale` فينسق الأسماء والأرقام فقط. وتأتي الألوان من متغيرات
`--mud-palette-*`، فيتبع الوضع الداكن الصفحة.

## المفاتيح

الشبكة محطة واحدة في ترتيب Tab.

| المفتاح | الفعل |
| --- | --- |
| السهمان الأيسر والأيمن | يوم واحد (يتبادلان في الاتجاه من اليمين إلى اليسار) |
| السهمان الأعلى والأسفل | أسبوع |
| Home وEnd | أول يوم في الأسبوع أو آخره |
| Page Up وPage Down | شهر، ومع Shift سنة |
| Enter والمسافة | اختيار اليوم |

## الحدود

لا يوجد بعد حد أدنى أو أقصى ولا تواريخ معطلة. وصفحة العرض التجريبي **Components ▸ Plugins ▸ Calendar** (نفذ
`npm run dev` في `src/MudTail`).
