---
title: فتح باستخدام
description: تسجل الوحدة معالج ملفات (أنواع الملفات، والفعل، والحوار، والصلاحية)؛ ويعرض مستعرض الملفات المعالجات المناسبة لملف ويفتح أحدها في نافذة.
sidebar:
  order: 14
---

مستعرض الملفات في وحدة Storage هو مكان الملفات. وتفتح وحدات أخرى هذه الملفات: محرر صور يعدل صورة، وMedia يصفها،
ومحرر مستندات يفتح مستندا. تصرح كل منها بـ**معالج ملفات**، ويسأل مستعرض الملفات **سجل "فتح باستخدام"** (`IFileHandlers`)
عن المعالجات التي تقبل ملفا ما. لا يحتاج إلى مرجع إليها، ولا تُنزّل وحداتها إلا حين يُفتح معالج.

```mermaid
sequenceDiagram
    participant M as Module.Media (المعالج)
    participant S as كتالوج الخادم
    participant F as مستعرض الملفات (Module.Storage)
    participant H as المضيف (IModuleDialogs)
    M->>S: الرفع: تُقرأ [assembly: FileHandler(...)] من البيانات الوصفية
    S->>F: البيان، دون المعالجات التي لا يحق للمستخدم استعمالها
    F->>F: IFileHandlers.For(file)
    F->>H: OpenAsync(handler, file): حواره، في نافذة
    H->>M: تحميل الوحدة، وعرض الحوار مع الملف
```

## التصريح بمعالج

المعالج حوار من حوارات وحدتك (`[ClientDialog]`) مع خاصية على مستوى التجميع:

```csharp title="Module.Media/AssemblyInfo.cs"
[assembly: FileHandler("describe", "Describe", "Module.Media/describe",
    Verb = FileVerbs.Describe,
    MimeTypes = new[] { "image/*", "video/*", "application/pdf" },
    Extensions = new[] { ".jpg", ".png", ".webp", ".mp4", ".pdf" },
    Permissions = new[] { "media.items.write" },
    Icon = "tag",
    Priority = 10)]
```

| الوسيط | المعنى |
|---|---|
| المعرّف | محلي للوحدة؛ يُعرض بالشكل `{moduleId}:{id}` |
| العنوان | عنوان القائمة بالإنجليزية؛ تترجمه ملفات i18n للوحدة (المفتاح = العنوان) |
| الحوار | أحد حوارات الوحدة نفسها، `{moduleId}/{name}`. يُفتح في نافذة ما لم يطلب المستدعي غير ذلك |
| `Verb` | `FileVerbs.View` (الافتراضي) أو `Edit` أو `Describe` |
| `MimeTypes` | `type/subtype` أو `type/*`، أو `*/*` لملف من أي نوع. يطابق الملف حين يطابق نوع MIME **أو** امتداده |
| `Extensions` | `.png` (تضاف النقطة إن غابت)، للملفات ذات نوع MIME مجهول أو عام |
| `Permissions` | يحتاج المستخدم إلى إحداها ليُعرض عليه المعالج، وإلا أسقطه الخادم من كتالوج المستخدم |
| `Icon` | اسم أيقونة من Lucide |
| `Priority` | الأعلى أولا (-1000..1000، الافتراضي 0): محرر مخصص فوق عارض عام |
| `Multiple` | يقبل المعالج عدة ملفات معا (كلمات مفتاحية تضاف إلى كل الصور المحددة). الافتراضي false: ملف واحد |

يتحقق الخادم من كل معالج عند رفع الوحدة. ويُسقَط المعالج الذي لا يكون حواره من حوارات الوحدة نفسها، أو الذي فعله غير
معروف، أو الذي لا يحوي نوع MIME صالحا ولا امتدادا، ويظهر تحذير عند الرفع.

تقرأ المعالجات عند رفع الحزمة، ولا تقرأ الحزمة غير المتغيرة مرة أخرى. فبعد تحديث المضيف ليقبل `*/*` ارفع الحزم التي تعلنه
(Media وStorage) من جديد، أو ارفع بناءها التالي.

## الحوار

يستقبل الحوار `FileHandlerParameters` ويقرأ الملف عبر واجهة مصدره، التي تتحقق من صلاحيات المستخدم مرة أخرى:

```razor
@attribute [ClientDialog("Module.Media/describe", Title = "Describe", Window = true, WindowWidth = "900px", WindowHeight = "70vh")]
@code {
    [CascadingParameter] public IDialogReference Dialog { get; set; } = default!;
    FileHandlerParameters? _p;

    protected override void OnInitialized() => _p = Dialog.GetParameters<FileHandlerParameters>();
    // _p.File: Id, Name, MimeType, Size, Version, Source ("storage"); _p.Verb: "describe"
    // معالج Multiple فُتح بعدة ملفات: تحويها _p.Files كلها (_p.File أولها)؛ و_p.All تصلح للحالتين

    void Saved(string? version) => Dialog.Close(new FileHandlerResult(Changed: true, Version: version));
}
```

يُغلق المعالج الذي يغير الملف بـ`FileHandlerResult` ليحدّث مستعرض الملفات عرضه؛ ويُغلق العارض دون نتيجة.

## استعمال السجل (مستعرض الملفات)

```csharp
@inject IFileHandlers FileHandlers

var file = new FileRef(item.Id, item.Name, item.MimeType, item.Size, item.Version);

// قائمة "فتح باستخدام"، الأفضل أولا، مجمعة حسب الفعل
foreach (var handler in FileHandlers.For(file))
    menu.Add(handler.LocalTitle, handler.Icon, () => FileHandlers.OpenAsync(handler, file));

// النقر المزدوج: أفضل معالج عرض
if (FileHandlers.Default(file) is { } view) _ = FileHandlers.OpenAsync(view, file);
```

| العضو | ما يفعله |
|---|---|
| `For(file, verb?)` | المعالجات التي تقبل الملف، الأفضل أولا: الأولوية (الأعلى أولا)، ثم الفعل (عرض، تحرير، وصف)، ثم معرّف الوحدة، ثم المعرّف. وتُسقط المعالجات التي لا يملك المستخدم أيا من صلاحياتها |
| `Default(file, verb = View)` | أفضل معالج لفعل ما، أو null |
| `OpenAsync(handler, file, options?)` | يفتح حوار المعالج مع الملف عبر `IModuleDialogs`: نافذة تبقى مفتوحة عند التنقل، ما لم تمرر خيارات (`new DialogOptions { Window = WindowOptions.Modal }` لحوار مشروط) |
| `All(verb?)` | كل المعالجات التي يحق للمستخدم استعمالها، أيا كان الملف، بالترتيب نفسه. لقائمة تُبنى مرة واحدة ثم تُظهر أو تُخفى لكل ملف بـ`FileHandlerInfo.Matches` (وهكذا يعمل مستعرض MudTail) |
| `For(files, verb?)` | المعالجات التي تقبل عدة ملفات معا: معالجات `Multiple` التي تطابق كل ملف منها |
| `OpenAsync(handler, files, options?)` | يفتح عدة ملفات بمعالج `Multiple` (يتلقى حواره `Files`)؛ وعدة ملفات لمعالج ملف واحد ترمي `ArgumentException` |
| `Changed` | ربما تغيرت القائمة (الدخول، الوحدات، الصلاحيات) |

المطابقة في `FileHandlerInfo.Matches` و`FileHandlerInfo.For` (في Share.All)، فيستطيع الخادم استعمال القواعد نفسها.

## من يسجل ماذا

| المرحلة | الوحدة | المعالج |
|---|---|---|
| S2 | Storage | محرر الصور في MudTail (`Edit`، JPEG وPNG وWebP)، ويحفظ إصدارا جديدا؛ ونقطة التركيز لنسخ الصورة (`Describe`)؛ ومحرر المستندات، Collabora Online عبر WOPI (`Edit` و`View`، المستندات والجداول والعروض) |
| MD1 | Media | `Describe` (أي ملف، `Multiple`) |

ويتحقق مستعرض الملفات من قائمة صلاحيات الملف نفسه أيضا: يحتاج معالج `View` إلى حق قراءة الملف، ومعالج `Edit` إلى حق
الكتابة فيه، ولا يُعرض أي منهما لملف لم يُفحص من الفيروسات بعد.

## الاختبار

`FileHandlerRegistry` هو السجل فوق أي قائمة معالجات؛ أعطه `IModuleDialogs` وهميا لتتحقق مما تفتحه الصفحة:

```csharp
var registry = new FileHandlerRegistry(() => handlers, fakeDialogs, fakePermissions);
registry.For(new FileRef("42", "photo.png", "image/png")).ShouldNotBeEmpty();
```
