---
title: تقويم المهام
description: "إضافة task-calendar في MudTail: عرضا الشهر والأسبوع للمهام والورديات، مع المرشحات وكشف تعارض الحجز."
sidebar:
  order: 23
---

إضافة `task-calendar` (المجلد `src/MudTail/src/task-calendar/`) تقويم لتخطيط المهام والورديات، وهي منفصلة عن
[التقويم](/ar/guides/mudtail-calendar/) الخاص باختيار التاريخ. البيانات ملك شيفرتك: تعرض الإضافة العناصر التي تعطيها
لها وتطلق الأحداث.

:::note
تستخدم الإضافة من مصدرها. ليس لها ملف مبني ولا تصدير في الحزمة بعد، ولا تشحنها `UI.MudTail`، ولا يوجد لها مكون
Razor، ولا تستطيع [أداة التجميع](/ar/guides/mudtail-bootstrapper/) تضمينها. وهي غير مربوطة
بـ[وحدة الورديات](/ar/modules/shifts/).
:::

## الاستخدام

```js
import { use, createComponent } from 'mudtail';
import taskCalendar from './task-calendar/plugin.js';   // src/MudTail/src/task-calendar/plugin.js; adjust the path

use(taskCalendar);
const cal = createComponent('task-calendar', host, {
  view: 'week',
  items: [
    { id: 't1', kind: 'task', title: 'Stock count', start: '2026-12-20T09:00', end: '2026-12-20T11:30', assignee: 'Sara' },
    { id: 'night', kind: 'shift', title: 'Night', shifts: [
      { id: 'n1', start: '2026-12-20T22:00', end: '2026-12-21T06:00', assignee: 'Omar',
        units: [{ id: 'gate', title: 'Main gate', assignee: 'Omar' }] },
    ] },
  ],
}, {
  select: (e) => openItem(e.item, e.shift),     // openItem, newItem and load are your own functions
  dayclick: (e) => newItem(e.date),
  navigate: (e) => load(e.from, e.to),          // then cal.setItems(list)
});
```

## العناصر

الأوقات نصوص محلية: `YYYY-MM-DD` (طوال اليوم) أو `YYYY-MM-DDTHH:MM`. ويسقط العنصر الذي ليست له بداية صحيحة.

- **المهمة** `{ id, title, kind: 'task', start, end, assignee, tone, notes }`. والمهمة الموقوتة دون نهاية مدتها ساعة.
- **مجموعة الورديات** (`kind: 'shift'`) تضم فترة واحدة من اليوم، مثل الصباح أو الليل، في `shifts`. ولكل وردية وقتها
  وصاحبها `assignee` (وإلا صاحب المجموعة)، وقد تكون لها وحدات `units` مثل صندوق أو بوابة. وعنصر الوردية دون `shifts`
  مجموعة من وردية واحدة.
- قد تمتد الوردية بعد منتصف الليل، فتظهر في اليومين.
- يضيف `tone` الصنف `tone-<value>`، ولا تشحن الإضافة أنماطا له.

## العرضان

- **الشهر:** ستة أسابيع، وكل يوم يسرد عناصره.
- **الأسبوع:** شبكة من 24 ساعة تتجاور فيها العناصر المتداخلة، ومهام اليوم الكامل في شريط أعلاها.

يضم شريط الأدوات السابق واليوم والتالي، ومبدل شهر/أسبوع، ومرشحي **المهام** و**الورديات**. ويعطي سطر الملخص عدد
الورديات المعروضة وساعاتها. وبالإنجليزية يعد أيضا **تعارضات الحجز**: أزواج الورديات المتداخلة لصاحب `assignee` نفسه،
ولا يظهر هذا العدد في الملخص العربي بعد. والمهام لا تحسب.

## الخيارات والأحداث والدوال

| الخيار | المعنى |
| --- | --- |
| `items` | المهام ومجموعات الورديات |
| `view` | `'month'` (الافتراضي) أو `'week'` |
| `date` | اليوم المعروض، والافتراضي اليوم الحالي |
| `kinds` | الأنواع المعروضة، والافتراضي `['task', 'shift']` |
| `firstDay` و`locale` و`dir` و`today` | كما في [التقويم](/ar/guides/mudtail-calendar/) |

| الحدث | محتواه |
| --- | --- |
| `select` | `item`، و`shift` عند اختيار وردية بعينها |
| `unit` | `item` و`shift` و`unit` |
| `dayclick` | `date` |
| `navigate` | `view` و`date` و`from` و`to` |
| `view` | `view` |
| `filter` | `kinds` |

**الدوال:** `setItems` و`getItems` و`setView` و`goTo(day)` و`today` و`setFilter` و`conflicts()` (أزواج معرفات الورديات
المتعارضة ضمن الأنواع المعروضة، في كل العناصر) و`focus` و`dispose`.

تنقل الأسهم بين الأيام (يتبادل الأيسر والأيمن في الاتجاه من اليمين إلى اليسار)، ويطلق Enter أو المسافة الحدث
`dayclick`. والتسميات بالعربية والإنجليزية وتتبع لغة MudTail، والألوان تتبع النسق ومنه الوضع الداكن.

## الحدود

لا سحب وإفلات ولا تحرير داخل التقويم. وصفحة العرض التجريبي **Components ▸ Plugins ▸ Task calendar** (نفذ
`npm run dev` في `src/MudTail`).
