---
title: تقويم المهام
description: "إضافة task-calendar في MudTail: عرضا الشهر والأسبوع للمهام والورديات، مع المرشحات وكشف تعارض الحجز."
sidebar:
  order: 23
---

إضافة `task-calendar` (المجلد `src/MudTail/src/task-calendar/`) تقويم لتخطيط المهام والورديات، وهي منفصلة عن
[التقويم](/ar/guides/mudtail-calendar/) الخاص باختيار التاريخ. البيانات ملك شيفرتك: تعرض الإضافة العناصر التي تعطيها
لها وتطلق الأحداث.

## Blazor

تشحن `UI.MudTail` الإضافة وتحملها مع أول تقويم. والمكون في
`soft.square.net.ModularBlazor.Abstractions.MudTail`.

```razor
<MudTailTaskCalendar Items="_items" View="TaskCalendarView.Week"
                     OnSelect="Open" OnDayClick="AddOn" OnNavigate="LoadAsync" />

@code {
    private IReadOnlyList<CalendarItem> _items =
    [
        new CalendarTask { Id = "t1", Title = "Stock count", Start = new(2026, 12, 20, 9, 0, 0), Assignee = "Sara" },
        new CalendarShiftGroup
        {
            Id = "night", Title = "Night",
            Shifts = [new() { Id = "n1", Start = new(2026, 12, 20, 22, 0, 0), End = new(2026, 12, 21, 6, 0, 0),
                              Assignee = "Omar", Units = [new("gate", "Main gate", "Omar")] }],
        },
    ];

    private void Open(TaskCalendarSelection s) { /* s.Item, s.Shift: your own objects */ }
    private void AddOn(DateOnly day) { }
    private async Task LoadAsync(TaskCalendarRange range) => _items = await Plan.LoadAsync(range.From, range.To); // your service
}
```

| المعامل | المعنى |
| --- | --- |
| `Items` | كائنات `CalendarTask` و`CalendarShiftGroup` بمعرفات `Id` فريدة |
| `View` و`ViewChanged` | `TaskCalendarView.Month` (الافتراضي) أو `Week` |
| `Date` | اليوم المعروض، وتغييره ينقل التقويم إليه |
| `ShowTasks` و`ShowShifts` (ومعهما `…Changed`) | المرشحات |
| `FirstDay` و`Locale` و`Dir` و`Today` | تقرأ عند إنشاء التقويم |
| `OnSelect` و`OnUnitSelect` | `TaskCalendarSelection` (وفيه `Item` و`Shift` و`Unit`) |
| `OnDayClick` | تاريخ اليوم `DateOnly` |
| `OnNavigate` | `TaskCalendarRange` (وفيه `View` و`Date` و`From` و`To`) |

لا يطلق `OnNavigate` عند رسم التقويم أول مرة، فحمل العناصر الأولى بنفسك. ولا يطلق كذلك عند التبديل بين الشهر والأسبوع
(يطلق حينها `ViewChanged`). الأوقات محلية دون منطقة زمنية. **الدوال:** `GoToAsync(day)` و`TodayAsync` و`FocusAsync`.

## JavaScript

```js
import { use, createComponent } from 'mudtail';
import taskCalendar from 'mudtail/task-calendar';   // or loadPlugin('./mudtail.task-calendar.js')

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

مع MudTail Lite استعمل `taskCalendar` من `mudtail/lite/task-calendar` وورقة الأنماط `mudtail/lite/plugins/task-calendar.css`.
وتضمنه [أداة التجميع](/ar/guides/mudtail-bootstrapper/) باسم `task-calendar`.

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
الورديات المعروضة وساعاتها. ويعد أيضا **تعارضات الحجز**: أزواج الورديات المتداخلة لصاحب `assignee` نفسه.
والمهام لا تحسب.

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
