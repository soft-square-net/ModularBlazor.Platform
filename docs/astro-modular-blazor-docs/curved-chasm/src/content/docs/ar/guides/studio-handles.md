---
title: مقابض الاستوديو
description: تتيح IStudioHandles للوحة من وحدة أخرى الوصول إلى جلسة الاستوديو المفتوحة (العرض، الثقافة، التحديد، المشكلات) وتطبيق تخطيط بخطوة تراجع واحدة.
sidebar:
  order: 15
---

تتيح [لوحات الاستوديو](/ar/guides/studio-panels/) لوحدة ما أن تضيف لوحة إلى استوديو وحدة أخرى. وتتيح **مقابض الاستوديو**
لهذه اللوحة أن تعمل على ما فتحه الاستوديو: يقرأ مساعد الذكاء الاصطناعي مشكلات الجزء المحدد ويقترح تخطيطا، وتضع لوحة
"ذات صلة" من Search كتلة أخبار ذات صلة. لا ترجع اللوحة إلى وحدة الاستوديو: كلاهما يستعمل العقد في
`ModularBlazor.Abstractions`.

```csharp
@inject IStudioHandles StudioHandles
[Parameter] public ContributionContext? Context { get; set; }   // سياق الاستوديو، مثل content.post = 42

var studio = StudioHandles.Find("contentdesigner", Context!.Value);
if (studio is null) return;                          // لم يفتح الاستوديو العنصر بعد

var result = await studio.ApplyLayoutAsync(studio.View,
    [StudioLayoutOp.Hide("byline"), StudioLayoutOp.Token("headline", "color", "accent")],
    new StudioLayoutOptions { Label = "Apply suggested layout", Source = "Module.Ai", BaseRevision = suggestion.Revision });

if (!result.Applied) Snackbar.Add(result.Reason);    // forbidden أو stale أو invalid أو unsupported أو busy
```

## ما يعرضه المقبض

| العضو | المعنى |
|---|---|
| `Studio`، `ContextKey`، `ContextValue` | `contentdesigner`، `content.post`، `42` |
| `View` | العرض الجاري تصميمه: `StudioViews.Desktop` أو `Tablet` أو `Mobile` أو `Amp` |
| `Culture` | ثقافة المحتوى المعروض (`ar`، `en`): لغة الخبر أو ترجمته، **لا** لغة الواجهة |
| `Selection` | معرّف الجزء المحدد، أو null |
| `Revision` | يزيد مع كل تغيير في التصميم (تعديل، تراجع، إعادة، إعادة تحميل) |
| `Changed` | تغير العرض أو الثقافة أو التحديد أو التصميم أو المشكلات |
| `Problems(selection?)` | المشكلات والتحذيرات، منفصلة حسب `Severity` (`Problem` يمنع النشر، و`Warning` لا يمنعه)، مع الجزء والمسار ومصدرها (`check` أو `content`) |

## ما يجوز للوحة فعله

| العضو | المعنى |
|---|---|
| `ApplyLayoutAsync(view, ops, options)` | يطبق العمليات على عرض بوصفها **خطوة تراجع واحدة**، كلها أو لا شيء |
| `Select(partId)` | يحدد جزءا (null يلغي التحديد)؛ false إن لم يكن في التصميم جزء كهذا |
| `CheckAsync()` | يشغّل فحص الاستوديو؛ ثم تحوي `Problems` النتيجة |

العمليات مفردات صغيرة ومفتوحة (`StudioLayoutOps`):

| النوع | الحقول |
|---|---|
| `move` | `Target`، `Parent`، `Index` |
| `hide`، `show` | `Target` (في هذا العرض فقط) |
| `span` | `Target`، و`Value` = عدد الأعمدة |
| `token` | `Target`، و`Value` = `{ property, token }`: أحد رموز السمة المثبتة، لا قيمة خام أبدا |
| `insert` | `Parent`، `Index`، و`Value` = الجزء الجديد (مثل `{ template, data }`) |
| `remove` | `Target` |
| `setdata` | `Target` = جزء كتلة، و`Value` = كائن `data` الجديد كاملا؛ ويبقى الجزء بمعرفه ومكانه وإعدادات العروض (`StudioLayoutOp.SetData`، منذ preview.38) |

الاستدعاء المرفوض لا يغير شيئا ويعيد `StudioLayoutResult.Refused(code, reason)`:

| الرمز | متى |
|---|---|
| `forbidden` | لا يحق للمستخدم ترتيب هذا العنصر |
| `stale` | تغير التصميم منذ `BaseRevision` (صيغ الاقتراح على تصميم أقدم) |
| `invalid` | عملية لا تناسب التصميم (جزء مجهول، رمز غير مثبت) |
| `unsupported` | لا يعرف الاستوديو العملية أو العرض |
| `busy` | الاستوديو يحفظ أو يحمّل |

**القيم ليست على المقبض.** يُحفظ النص وبيانات SEO والتواريخ عبر واجهة المحتوى نفسه، بصلاحياته وإصداره (كما يفعل التحرير
في مكانه داخل الاستوديو)، لا عبر التراجع في التصميم أبدا.

## قراءة الكتل وإضافة المشكلات

قد ينفذ مقبض الاستوديو أيضا `IStudioDesignView` (‏`handle as IStudioDesignView`): كتل قالب واحد في العرض، وهل العرض
مرتبط، ومناطقه، وصلاحيات الكتل للمستخدم. وتضيف الوحدة ملاحظاتها إلى قائمة مشكلات الاستوديو عبر
`IStudioProblemSources`. وكلاهما موصوف في [لوحات الاستوديو](/ar/guides/studio-panels/#الكتل-والمشكلات-وقراءة-التصميم).

## الحفظ والنشر وإلغاء النشر

قد ينفّذ المقبض أيضًا `IStudioCommits`: يخبر حدثه `Committed` اللوحة حين يُحفظ العنصر أو يُنشر أو يُلغى نشره من هذه
الجلسة. يُطلق في تبويب المتصفح الذي أجرى التغيير، وبعد أن يقبله الخادم فقط.

```csharp
if (handle is IStudioCommits commits) commits.Committed += OnCommitted;   // حين ترتبط اللوحة بالمقبض
...
if (handle is IStudioCommits commits) commits.Committed -= OnCommitted;   // في Dispose، وحين يختفي المقبض
```

| الحقل | معناه |
|---|---|
| `Kind` | `saved` أو `published` أو `unpublished` (`StudioCommitKinds`) |
| `Target` | `design` (العروض؛ النشر وإلغاؤه دائمًا هذا)، `values` (نص أو قيمة من الخصائص)، `display` (تجاوز عرض) |
| `Studio` و`ContextKey` و`ContextValue` | الاستوديو والعنصر، كما في المقبض |
| `UserId` | المستخدم المسجّل الذي أجراه |
| `Version` | الإصدار المخزّن بعده، إن عُرف |
| `Revision` و`View` و`Culture` | قيم الجلسة وقتها |
| `At` | وقت قبول الخادم له (UTC) |
| `Republished` | في النشر: كان تصميم منشورًا من قبل |
| `PartId` | الجزء الذي يخصه، إن خصّ جزءًا |

**إلغاء الاشتراك.** المعالج المتروك على المقبض يُبقي وحدته محمّلة (لا يمكن تفريغ تجميعتها). أزِله في `Dispose` وحين
يُظهر `IStudioHandles.Changed` أن المقبض زال؛ ويُسقط الاستوديو كل المعالجات عند إغلاق العنصر. لا حدث على مستوى المضيف،
فلا يمسك المضيف معالج أي وحدة. لا ترى شيفرة الخادم هذه الأحداث: فهي تقرأ أحداث المحتوى نفسه.

## للاستوديو

يسجل الاستوديو مقبضا لكل عنصر يفتحه، ويتخلص من التسجيل حين يُغلق العنصر:

```csharp
_registration = StudioHandles.Register(new StudioSessionHandle(session));   // يطبق IStudioHandle
...
_registration.Dispose();
```

يستبدل تسجيل الاستوديو والعنصر نفسيهما مرة أخرى المقبضَ القديم. وسجل المضيف (`StudioHandleRegistry`) خاص بكل تبويب في
المتصفح. ويطبق مصمم المحتوى المقبض على `StudioSession` في إصداره الخاص (C1).

## الاختبار

يقوم `StudioHandleDouble` (في مساحة الأسماء `ModularBlazor.Abstractions.Shell.Testing`) مقام الاستوديو: يسجل كل استدعاء
مطبق بوصفه خطوة تراجع واحدة، ويتحقق من معرّفات الأجزاء التي تعطيه إياها، ويرفض حين يُطلب منه، ويتيح للاختبار ضبط العرض
والثقافة والتحديد والمشكلات.

```csharp
var studio = new StudioHandleDouble("contentdesigner", "content.post", "42") { Parts = { "root", "byline" } };
var registry = new StudioHandleRegistry();
registry.Register(studio);
// ... اعرض اللوحة واضغط تطبيق ...
studio.Applied.Single().Ops.ShouldContain(StudioLayoutOp.Hide("byline"));
studio.UndoLabels.ShouldBe(["Apply suggested layout"]);
studio.CanArrange = false;   // يُرفض الاستدعاء التالي بالرمز forbidden
```
