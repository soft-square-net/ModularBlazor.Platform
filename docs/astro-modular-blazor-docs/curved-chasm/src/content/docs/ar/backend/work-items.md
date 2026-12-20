---
title: عناصر العمل (Work items)
description: عقد عناصر العمل المشترك في WebApi.Contracts — WorkItemRef وWorkItemAssignee وWorkItemSnapshot وحدثا work-item-assigned وwork-item-state-changed لكل وحدة.
sidebar:
  order: 17
---

تملك عدة وحدات **عناصر عمل** (work items): عناصر المحتوى في Content، ومشاريع المنشورات في NewsRoom، وغيرها لاحقا. تحتفظ
كل وحدة بعناصرها وحالاتها وقواعدها. وما تتشاركه عقد صغير في `WebApi.Contracts/WorkItems`، لتتابع الوحدات الأخرى
("عملي"، التحديثات الحية، التقارير) عناصر كل وحدة عبر [أحداث التكامل](/ar/backend/integration-events/) دون استدعاء المالك.

## الأنواع

| النوع | الشكل | مثال |
| --- | --- | --- |
| `WorkItemRef` | `(Module, Type, Id)`، ونصه `module:type:id` | `content:content:42`، `newsroom:post-project:7` |
| `WorkItemAssignee` | `(Kind, Id)`، و`Kind` هو `User` أو `Shift` أو `Role` أو `Unit` | `WorkItemAssignee.Shift("s-7")`، ونصه `shift:s-7` |
| `WorkItemSnapshot` | `(Ref, Title, State, Assignee?, DueAt?, UnitId?)`، مع `Sequence` و`Titles` اختياريتين | ما تحتاجه القائمة لعرض العنصر |

- **`Titles`** العنوان بكل لغة (`{"en":…,"ar":…}`)، لعنوان تكتبه الوحدة بنفسها كالإشعار. تعرض "أعمالي" لغة القارئ،
  وإلا فـ`Title`، لذا يبقى `Title` مطلوبًا. رموز اللغات بحروف صغيرة، ويُحفظ JSON حتى 2000 حرف.
- **`State`** اسم الحالة لدى المالك (`InProgress`، `InReview`). المالك وحده يعطيها معنى.
- **`Assignee`** فارغ (null) إذا لم يسند العنصر. وفي JSON يكون `{"kind":"shift","id":"s-7"}`.
- **`UnitId`** الوحدة التنظيمية التي ينتمي إليها العنصر، إن وجدت.
- يقرأ `WorkItemRef.Parse` و`TryParse` الصيغة النصية. وقد يحتوي المعرف نفسه على `:`.

## الأحداث

تنشر كل وحدة أنواع أحداثها، والمرجع هو الموضوع (subject):

| نوع الحدث | البيانات | المساعد |
| --- | --- | --- |
| `{module}.work-item-assigned.v1` | `WorkItemAssigned(Item, PreviousAssignee?)` | `WorkItemEvents.Assigned(module)` |
| `{module}.work-item-state-changed.v1` | `WorkItemStateChanged(Item, PreviousState)` | `WorkItemEvents.StateChanged(module)` |
| `{module}.work-item-removed.v1` | `WorkItemRemoved(Ref)`، مع `Reason` و`Sequence` اختياريتين | `WorkItemEvents.Removed(module)` |

النشر، في `SaveChanges` نفسه الذي يحمل التغيير:

```csharp
var snapshot = new WorkItemSnapshot(new WorkItemRef("content", "content", item.Id.ToString()),
    item.Title, item.State.ToString(), WorkItemAssignee.User(userId), item.DueAt, item.UnitId);

events.PublishWorkItemAssigned(snapshot, previousAssignee, unitPath: item.UnitPath);
await db.SaveChangesAsync(ct);
```

`PublishWorkItemAssigned` و`PublishWorkItemStateChanged` امتدادان لـ`IIntegrationEvents`. يأخذان الوحدة من
`Ref.Module`، فتنشر الوحدة باسمها.

الاشتراك في عناصر عمل كل الوحدات:

```csharp
Subscriptions = [WorkItemEvents.AnyAssigned, WorkItemEvents.AnyStateChanged] // "#.work-item-assigned.v1", ...

services.AddIntegrationHandler<MyWorkHandler>(WorkItemEvents.AnyAssigned);
services.AddIntegrationHandler<MyWorkHandler>(WorkItemEvents.AnyStateChanged);

public sealed class MyWorkHandler(MyWorkDbContext db) : IIntegrationEventHandler
{
    public Task HandleAsync(IntegrationEnvelope e, CancellationToken ct)
    {
        var item = WorkItemEvents.IsAssigned(e.Type)
            ? e.DataAs<WorkItemAssigned>().Item
            : e.DataAs<WorkItemStateChanged>().Item;
        // upsert the row of item.Ref in this module's own table
        return Task.CompletedTask;
    }
}
```

تستخدم الأنماط `#` لا `*`، لأن معرف الوحدة قد يحتوي على نقاط. ويعطي `WorkItemEvents.ModuleOf(type)` الوحدة الناشرة
لنوع حدث من أحداث عناصر العمل.

هذه السجلات عقود للمنصة لا أنواع وحدات، فيجوز للوحدات أن تتشاركها. أما أحداث الوحدة الأخرى فتبقى بسجلاتها الخاصة.

تقرأ الوحدة الأساسية [`mywork`](/ar/backend/my-work/) هذا العقد: تحتفظ بقائمة كل شخص عبر الوحدات. وتعلن الوحدة في بيانها
صفحات أنواعها وحالاتها المغلقة، وتنشر `work-item-removed` عند حذف عنصر أو أرشفته.

ويقرأ [عبء العمل](/ar/modules/newsroom/) في NewsRoom الحالات المغلقة المعلنة نفسها ليحسب العمل المفتوح فقط. والعنصر الذي
لا يحتاج عملا، مثل `impersonation:notice`، يستبعده الإعداد `NewsRoom:NotWorkItemTypes`، فالعقد نفسه ليس فيه علامة
"ليس عملا". ومراجعة المنشور في Content عنصر عمل أيضا (`content:post-review:{postId}`، وحالاته المغلقة `done` و`returned`
و`handed-back`).
