---
title: وحدات أثناء التشغيل
description: كيف يثبت مضيف WebApi في المنصة وحدة مرفوعة ويفعلها ويخدمها والواجهة تعمل، على كل نسخة في كل مجموعة، دون إعادة تشغيل.
sidebar:
  order: 8
---

يرفع مضيف WebApi في المنصة (`src/WebApi/WebApi` في `ModularBlazor.Platform`) الوحدة ويفعلها ويخدمها **والواجهة تعمل**، وتتقارب كل نسخة في كل مجموعة
إلى حالة الوحدات نفسها. تشرح هذه الصفحة الآلية وحدودها المقيسة.

| المشروع | دوره |
| --- | --- |
| `WebApi` | المضيف. يحمل مجلد `Modularity/` بيئة التشغيل. والصورة نفسها تعمل في كل مجموعة. |
| `WebApi.Contracts` | `IRuntimeModule` و`ModuleManifest`. يشير إليه المضيف، فهو مشترك دائما. |
| `Modules/Core/*` | الوحدات الأساسية (`identity` و`tenancy` و`client-modules` و`menus`)، تشحن مع كل إصدار من WebApi. |
| `ModularBlazor.Samples`: ‏`samples/Greeting` | وحدة مخصصة نموذجية (مشروع واحد). **لا** يشير إليها المضيف: تضغط مخرجات بنائها وترفع. |
| `ModularBlazor.Samples`: ‏`samples/Inventory` | وحدة مخصصة نموذجية مقسمة إلى مشاريع Domain وApplication وInfrastructure. |
| `ModularBlazor.Samples`: ‏`samples/Pulse` | وحدة نموذجية لها خط معالجة خاص وخدمة مستضافة. |
| `ModularBlazor.Module.Shifts` و`ModularBlazor.Module.Content` | وحدات غرفة الأخبار (بطبقات): المناوبات، والمنشورات وسير عملها. انظر [المحتوى](/ar/modules/contents/). |
| `ModularBlazor.Module.Elsa` | Elsa 3.9 وحدة تشغيل بخط معالجة خاص و`HotUnload = false`. انظر [Elsa](/ar/modules/elsa/). |
| `Aspire/Hybird` | مختبر قابل للتشغيل: بوابة، وأربع مجموعات، وخدمة الهوية، ووسيط، وRedis، وPostgreSQL. انظر [مختبر البنية الهجينة](/ar/backend/hybrid-lab/). |

المسارات تحت `src/WebApi/` في `ModularBlazor.Platform`، عدا `Aspire/Hybird` ‏(`src/Aspire/Hybird`)؛ أما الوحدات المخصصة
فتعيش في مستودعاتها الخاصة ([المستودعات والحزم](/ar/backend/repositories/)).

## الوحدات الأساسية والمخصصة

تعيش الوحدات الأساسية في `src/WebApi/Modules/Core/`، والمخصصة في مستودعاتها الخاصة. ويعمل النوعان بالطريقة نفسها أثناء التشغيل (سياق التحميل نفسه، والحاوية الفوقية،
والتبديل والبث)؛ ويختلفان في طريقة وصولهما:

| النوع | البناء | الوصول إلى الفهرس | الإزالة |
| --- | --- | --- | --- |
| أساسية (`Modules/Core/`) | يبنيها WebApi مع كل إصدار؛ وتنسخ مخرجاتها إلى `CoreModules/<AssemblyName>/` | تزرع بحالة `Active` عند البدء | يمكن إلغاء تفعيلها وتفريغها وإعادة ضبطها، لكن لا يمكن إلغاء تثبيتها ولا استبدالها برفع (`409`)؛ ولا تُرقى إلا بإصدار |
| مخصصة (مستودعات الوحدات) | تبنى وحدها بـ Module SDK، خارج إصدار WebApi | يرفعها المسؤول (`POST /api/admin/modules`) | بالكامل: تثبيت وتفعيل وإلغاء تفعيل وتفريغ وإلغاء تثبيت |

- يضبط `Modules/Directory.Build.props` و`Core/Directory.Build.props` الوحدات الأساسية وتحزيمها.
- تعطي Module SDK ‏(`soft.square.net.ModularBlazor.Module.Sdk`) الوحدات المخصصة قواعد الطبقات نفسها (`<Name>.Domain`
  و`<Name>.Application` و`<Name>.Infrastructure`) من NuGet. ومشروع Infrastructure هو التجميعة الرئيسية للوحدة.
- لا تطبق المجموعة أيا من النوعين إلا إذا تضمنته قائمة `Modules:Enabled` الخاصة بها، أو كانت القائمة فارغة، ولم تتضمنه
  قائمة `Modules:Excluded`.

### الوحدات الأساسية

| الوحدة | المشروع (`Modules/Core/`) | المسارات |
| --- | --- | --- |
| `identity` 1.2.0 | `WebApi.Modules.Core.Identity` | `GET /api/identity/me` (مع الصلاحيات)، و`POST /users/names`؛ وإدارة المنح `GET`/`POST /grants` و`DELETE /grants/{id}`؛ و`GET /permissions` (فهرس الصلاحيات). انظر [المصادقة: التنفيذ](/ar/backend/auth-implementation/) |
| `tenancy` 2.3.0 | `WebApi.Modules.Core.Tenancy` | `GET /api/tenancy/tenants`، و`/tenants/{id}`، و`/current`؛ و`POST /tenants` (يجهز قاعدة البيانات)، و`PATCH /tenants/{id}` (إعادة التسمية، والمضيفون، والتعليق)، و`POST /tenants/{id}/activate` و`/suspend` و`/provision` (إصلاح)؛ وقراءة القائمة أو مستأجر واحد، وكل عمليات الكتابة، تتطلب `platform.tenants.manage`؛ والاشتراكات (`GET /subscriptions` تقرير، و`/tenants/{id}/subscriptions` إضافة وتمديد وإلغاء؛ للعلم فقط). انظر [المستأجرون وبياناتهم](/ar/backend/tenancy-data/) |
| `client-modules` 1.0.0 | `WebApi.Modules.Core.ClientModules` | كتالوج وحدات عميل Blazor: ‏`GET /api/client-modules/manifest`، والملفات، والرفع، والتثبيت، والإعدادات، والإصدارات. انظر [عميل Blazor لـ WebApi](/ar/guides/blazor-webapi-client/) |
| `menus` 1.0.0 | `WebApi.Modules.Core.Menus` | تغييرات المسؤولين على القوائم، للمنصة ولكل مستأجر: ‏`GET /api/menus` (لأي أحد، مع ETag)، و`GET`/`PUT /api/menus/admin` (‏`menus.manage` في المستأجر، أو `platform.modules.manage`). انظر [القوائم](/ar/guides/menus/) |
| `mywork` 1.0.0 | `WebApi.Modules.Core.MyWork` | `GET /api/my-work`: عناصر عمل المتصل عبر الوحدات. انظر [عملي](/ar/backend/my-work/) |

**البذر.** عند البدء، وقبل أول مزامنة، تسجل كل نسخة كل حزمة أساسية مشحونة تحت قفل الفهرس، فتبذر النسخ المتزامنة مرة واحدة:

- غير موجودة في الفهرس ← تثبت بحالة `Active`، وتعلم كـ `Core`، مع بصمة الحزمة؛
- بصمة حزمة مختلفة وإصدار مشحون ≥ إصدار الفهرس ← ترقى في مكانها، مع الاحتفاظ بحالة المسؤول وإعداداته؛
- في الفهرس إصدار أحدث (نسخة أقدم أثناء إصدار متدرج) ← تترك كما هي، ولا تخفض أبدا.

إن تغير شيء، تنشر النسخة `core-seeded` لتعيد النسخ العاملة المزامنة. ولا يعيد البذر ضبط اختيار المسؤول أبدا. ويشير
`Modules:CorePath` (افتراضيا `CoreModules`) إلى مكان آخر عند الحاجة. وأثناء التطوير تغير إعادة البناء بصمة الحزمة، فتعيد
النسخة المعاد تشغيلها بذر الوحدة (تبديلها) حتى بالإصدار نفسه؛ فارفع الإصدار في الإصدارات الحقيقية.

## الوحدات ذات الطبقات

تستخدم وحدات الأعمال (المحتوى، والمناوبات، والمبيعات، ووحدة Inventory النموذجية) طبقات البنية النظيفة. أما وحدات
الربط الصغيرة (`identity` و`tenancy` و`greeting`) فتبقى مشاريع مفردة: ثلاثة مشاريع هناك تضيف عبء بناء وتحزيم دون أن تحمي
أي منطق نطاق.

```text
ModularBlazor.Module.<Name>/src/
  WebApi.Modules.<Name>.Domain          aggregates, rules, DomainException      → WebApi.SharedKernel
  WebApi.Modules.<Name>.Application     use cases, specifications, DTOs         → Domain, WebApi.Contracts
  WebApi.Modules.<Name>.Infrastructure  IRuntimeModule, endpoints, DbContext,   → Application, WebApi.Data, Carter
                                        migrations (the entry assembly)
```

- **إعداد البناء:** تختار Module SDK مراجع كل طبقة بحسب لاحقة اسم المشروع، فلا يشير مشروع الطبقة إلا
  إلى الطبقة التي تحته. وكل تجميعة يشحنها المضيف (SharedKernel وContracts وData وEF Core وArdalis وCarter) يبنى عليها ولا تشحن
  أبدا: فالحزمة هي تجميعات الوحدة الثلاث فقط.
- **نقاط النهاية في تجميعة الدخول:** لا تربط بيئة التشغيل إلا أصناف `ICarterModule` في التجميعة التي تحوي `IRuntimeModule`.
- **`WebApi.SharedKernel`** (يشحنه المضيف، دون EF): `IAggregateRoot` و`EntityBase<TId>` و`AggregateRoot<TId>` و`ITenantOwned`
  و`DomainException`، و`IRepository<T>` / `IReadRepository<T>` (Ardalis.Specification، لجذور التجميعات فقط).
- **المستودعات:** يسجل `AddTenantDbContext<T>()` المستودع `EfRepository<T>` في حاوية الوحدة فوق أول DbContext لها؛ والوحدة
  ذات السياقات المتعددة تربط التجميعات بـ `AddTenantRepository<TContext, T>()`. وتقرأ المستودعات قاعدة بيانات المستأجر الحالي
  وتكتب فيها؛ وتحفظ `Add` و`Update` و`Delete` فورا.
- **المواصفات:** تمر القراءات عبر `Specification<T>` / `Specification<T, TResult>`؛ وتسقط القوائم إلى كائنات نقل بيانات بـ
  `Select` وتستخدم `AsNoTracking`.
- **دون MediatR:** خدمات تطبيق بدلا منه. فذاكرات MediatR للمعالجات وخطوطها تُبنى بالانعكاس، وهي ثابتة ومفاتيحها أنواع
  الوحدة، فتمنع تفريغ الوحدات. ويجوز للوحدة أن تشحن وسيطا **مولَّدا بالمصدر** ([Mediator](https://github.com/martinothamar/Mediator))
  خاصا بها: جدول معالجاته شيفرة في تجميعة الوحدة نفسها، ويُسجَّل في حاوية الوحدة، فيُفرَّغ معها
  ([الشروط](/backend/create-a-module/#a-source-generated-mediator-inside-the-module)).
- يستهدف Ardalis.Specification 9.3.1 الإصدار EF Core 9 ويعمل على EF Core 10 في المضيف؛ تحقق ذلك في المختبر.

بيانات المستأجرين والترحيلات ومحركات قواعد البيانات الأربعة: [المستأجرون وبياناتهم](/ar/backend/tenancy-data/).

## دورة الحياة

```text
upload ─► Install ─► Activate ─────────► Deactivate ─► Unload ─► Uninstall
          │          │                    │             │
          │          ├ load assembly      ├ routes 404  ├ dispose module services
          │          ├ build services     │             ├ evict framework caches
          │          └ map routes (live)  │             └ unload the load context
          └ read the manifest in a throw-away load context, register it in the catalog
```

كل استدعاء إداري يكتب **حالة مرغوبة** في الفهرس المشترك. ثم تتقارب إليها كل نسخة:

| الحالة المرغوبة | يضبطها | على كل نسخة تفعل مجموعتها الوحدة |
| --- | --- | --- |
| `Installed` | التثبيت (وحدة جديدة)، والتفريغ | غير محملة |
| `Active` | التفعيل | محملة؛ ومساراتها مربوطة في مجموعات `Api` |
| `Inactive` | إلغاء التفعيل | تزال المسارات؛ وتبقى محملة إن كانت محملة |
| محذوفة | إلغاء التثبيت | تفرغ وتحذف الحزمة |

- **التثبيت** يحفظ الحزمة، ويقرأ البيان من التجميعة، ويسجله مع إعداداته الافتراضية. وإعادة تثبيت وحدة موجودة
  **ترقية**: تحتفظ بحالة الوحدة وتبدل كل نسخة إلى الإصدار الجديد.
- **التفعيل** يحمل التجميعة، ويبني خدمات الوحدة، ويربط مساراتها. فتجيب فورا.
- **إلغاء التفعيل** يزيل المسارات (404) لكنه يبقي الوحدة محملة، فيكون التفعيل التالي فوريا.
- **التفريغ** يتخلص كذلك من خدمات الوحدة ويفرغ تجميعاتها؛ انظر
  [تفريغ وحدات التشغيل](/ar/backend/runtime-module-unloading/).
- **عند بدء التشغيل** تتقارب النسخة إلى الفهرس، فتعود الوحدات التي حالتها `Active` إلى العمل.

الفهرس هو `modules.json` مع الحزم، في مجلد واحد تتشاركه كل النسخ.

## وحدة

```csharp
public sealed class GreetingModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("greeting", "Greeting", "1.0.0", "greeting")
    {
        DefaultSettings = new Dictionary<string, string?> { ["Greeting:Prefix"] = "Hello" }
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings)
    {
        services.Configure<GreetingOptions>(settings.GetSection("Greeting"));
        services.AddSingleton<GreetingCounter>();
        services.AddScoped<GreetingService>();
    }
}

public sealed class GreetingEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/{name}", (string name, GreetingService greetings) => greetings.Greet(name));
    }
}
```

تخدم نقاط نهايتها تحت `/api/{RoutePrefix}` (هنا `/api/greeting/...`). وما دامت مسارات الوحدة مربوطة، يكون لها مستند
OpenAPI خاص بها، `/openapi/modules/greeting.json`، يظهر في Scalar على `/scalar`؛ انظر قسم "OpenAPI وScalar" أدناه.

## المجموعات والنسخ

الصورة نفسها تعمل في كل مجموعة. وثلاثة إعدادات تحدد ما تفعله النسخة:

| الإعداد | القيم | الأثر |
| --- | --- | --- |
| `Modules:Pool` | اسم (`core`، `sales`، `worker`) | يظهر في الحالة والسجلات؛ وهو مصدر رسائل البث |
| `Modules:Role` | `Api` (افتراضي) أو `Worker` | `Api` يربط مسارات الوحدات المفعلة؛ و`Worker` يحملها (خدمات ومستهلكون) دون مسارات |
| `Modules:Enabled` | قائمة معرفات وحدات؛ والفارغة تعني الكل | تطبق المجموعة هذه الوحدات فقط وتتجاهل بقية الفهرس |
| `Modules:Excluded` | قائمة معرفات وحدات؛ فارغة افتراضيا | لا تطبق المجموعة هذه الوحدات أبدا، حتى لو كانت `Modules:Enabled` فارغة: "كل الوحدات عدا المستخرجة" |

يصل الاستدعاء الإداري إلى نسخة **واحدة** عبر البوابة. ودون مساعدة لن تعلم به النسخ الأخرى أبدا: قبل وجود البث، كان
تفعيل `greeting` بهذه الطريقة يترك `/api/greeting` يجيب بـ 404 على ثلاث من نسخ مجموعة sales الأربع. لذا فحالة
الوحدات **فهرس مشترك مع بث**:

```text
admin call ─► any replica ─► catalog (modules.json + packages, cross-process lock): desired state per module
                    │
                    ├─► SyncAsync here
                    └─► RabbitMQ fanout "modules.state" ─► every other replica ─► SyncAsync
```

- **الفهرس هو مصدر الحقيقة.** تتم الكتابة تحت قفل بين العمليات. ورسالة `ModuleStateChanged` تقول فقط "تغير شيء
  ما"، فالرسالة الضائعة تصلحها الرسالة التالية، أو المزامنة التي تعمل عند البدء وبعد الاشتراك مباشرة.
- **`SyncAsync` متساوية الأثر.** تفرغ الوحدات التي لم تعد مطلوبة هنا، وتبدل الوحدات التي تغيرت حزمتها أو إعداداتها،
  ثم توصل كل وحدة مفعلة في المجموعة إلى حالتها المرغوبة.
- **تربط كل نسخة طابورها الحصري** بمبادلة البث `modules.state`، فتتلقى كل نسخة كل تغيير. وتتجاهل النسخة رسائلها
  هي: فقد طبقت التغيير بالفعل.
- **البث اختياري.** يفعل حين يضبط `ConnectionStrings:broker` (`builder.AddRuntimeModuleBroadcast("broker")`)؛ والنسخة
  الواحدة دون وسيط تعمل بالطريقة نفسها، دون البث.

### تبديل دون توقف

إعادة التثبيت (`InstalledAt` أحدث) أو تغيير الإعدادات يجعل كل نسخة **تبدل**: تحمل نسخة جديدة، وتستبدل مسارات
القديمة بمسارات الجديدة في تحديث واحد لمصدر البيانات، ثم فقط تحرر النسخة القديمة. لا ترى الطلبات أي فترة 404: في
المختبر، أعادت ترقية مع تغيير إعدادات تحت الحمل 300 من 300 طلب بالرمز 200. وإن فشل تحميل النسخة الجديدة، تحتفظ
النسخة بالنسخة العاملة وتبلغ عن الخطأ.

## أربع مشكلات وحلولها

### 1. جدول المسارات يبنى عند البدء

`ModuleEndpointDataSource` هو `EndpointDataSource` يضاف إلى التطبيق مرة واحدة فارغا. عند التفعيل، يعمل
`ICarterModule.AddRoutes()` الخاص بالوحدة على `ModuleRouteBuilder` خاص، داخل مجموعة مسارات `/api/{prefix}`. تدخل
نقاط النهاية الناتجة مصدر البيانات، فيطلق رمز التغيير، ويعاد بناء التوجيه دون إعادة تشغيل. ويزيلها إلغاء التفعيل
بالطريقة نفسها؛ ويستبدلها التبديل في تحديث واحد.

### 2. حاوية حقن التبعيات مجمدة بعد البدء

الوحدة المثبتة لاحقا لا تستطيع إضافة خدمات إلى حاوية المضيف. `ModuleContainer` **حاوية فوقية** لكل وحدة:

- تبنى خدمات الوحدة (`GreetingService` و`GreetingCounter` و`IOptions<GreetingOptions>`) في الحاوية الفوقية.
- ويأتي كل ما عدا ذلك (`ILogger` وإعدادات المضيف وخدمات الطلب ذات النطاق) من المضيف.
- تعمل كل نقطة نهاية للوحدة و`HttpContext.RequestServices` مضبوط على نطاق للوحدة فوق نطاق الطلب، فتعيش خدمات
  النطاق الخاصة بالوحدة طلبا واحدا بالضبط.
- **أي نوع يذكر نوعا من الوحدة يبنى دائما في الحاوية الفوقية**، حتى `ILogger<GreetingService>`. فحاوية المضيف
  تخزن كل نوع يطلب منها، وذلك التخزين سيبقي الوحدة في الذاكرة إلى الأبد.

### 3. هوية الأنواع عبر سياقات التحميل

تحمل كل وحدة في **`AssemblyLoadContext` قابل للجمع** خاص بها (`ModuleLoadContext`):

- أي تجميعة يشحنها المضيف (الإطار وCarter و`WebApi.Contracts`) تحل من المضيف. وإلا لكان `IRuntimeModule` في
  الوحدة نوعا مختلفا عن نوع المضيف، ولفشل كل تحويل.
- تحمل التبعيات الخاصة بالوحدة (تستخدم الوحدة النموذجية Humanizer) في سياقها الخاص، اعتمادا على ملف `.deps.json`.
- تحمل التجميعات **من البايتات**، فلا تقفل ملفات الحزمة أبدا ويمكن استبدالها بينما ما زالت نسخة تشغل الإصدار القديم.

### 4. يجب أن يتبع OpenAPI المسارات

يسجل مصدر البيانات أيضا كـ `IActionDescriptorChangeProvider`، ويشترك التطبيق عند البدء في `EndpointDataSource`
على مستوى حقن التبعيات. ودون هذا الاشتراك يحتفظ بأول قائمة نقاط نهاية رآها: فيتقادم OpenAPI وتبقى نقاط النهاية
القديمة في الذاكرة.

## OpenAPI وScalar

يعمل OpenAPI في بيئة التطوير، أو في أي مكان مع `OpenApi:Enabled=true` (`OpenApi/ModularOpenApi.cs`). تحصل كل وحدة
مربوطة المسارات على **مستند خاص بها**، ويسرد Scalar المستندات الموجودة الآن.

| العنوان | المحتوى |
| --- | --- |
| `/openapi/webapi.json` | نقاط النهاية المدمجة في المضيف: إدارة الوحدات و`/api/pool` و`/health` |
| `/openapi/modules/{id}.json` | نقاط نهاية وحدة واحدة؛ و**404** ما لم تكن مسارات الوحدة مربوطة على هذه النسخة |
| `/openapi` | المستندات المتاحة الآن: `[{name, title, url, isDefault}]` |
| `/scalar` (ويحول `/` إليه) | Scalar؛ يسرد مبدل المستندات فيه المستندات نفسها، ويعاد بناؤه عند كل تحميل للصفحة |

- **خانة واحدة لوحدات كثيرة.** تصل الوحدات بعد بناء حاوية حقن التبعيات، فلا يمكن تسجيلها كمستندات OpenAPI مسماة.
  يسجل المضيف مستندين: `webapi`، الذي يستبعد كل نقطة نهاية تحمل `RuntimeModuleMetadata` (فلا يلمس أنواع الوحدات
  أبدا)، وخانة داخلية `modules`. يضبط `/openapi/modules/{id}.json` الوحدة المطلوبة في `AsyncLocal`، ويبقي
  `ShouldInclude` الخاص بالخانة نقاط نهاية تلك الوحدة فقط. ويولد المستند عند الطلب عبر `IOpenApiDocumentProvider` ولا
  يخزن مؤقتا.
- **القائمة تتبع المسارات.** تقرأ من نقاط نهاية الوحدات الحية، فتختفي الوحدة من Scalar فور إلغاء تفعيلها أو تفريغها.
- **خدمات الوحدة ليست أجسام طلبات.** يسأل ApiExplorer حاوية المضيف هل المعامل خدمة، والمضيف لا يعرف خدمات الوحدات.
  فيحذف `ModuleServiceParameterFilter` الجسم المستنتج لنقاط نهاية الوحدة التي لم يصرح مندوب طلبها بجسم.
- **خلف البوابة**، المستندات لكل نسخة، فتعرض ما تربطه تلك المجموعة. ترسل مسارات البوابة `/pools/{pool}/**`
  الترويسة `X-Forwarded-Prefix: /pools/{pool}`؛ وتبنى منها عناوين المستندات وعنوان الخادم في كل مستند (ويتجاهلها
  التوجيه). لذا يسرد `/pools/sales/scalar` الوحدة `greeting`، ويبقى "Try it" على `/pools/sales/...`. انظر
  [مختبر البنية الهجينة](/ar/backend/hybrid-lab/).

لم يعد `/openapi/v1.json` موجودا.

## الإعدادات

تنسخ القيم الافتراضية في البيان إلى الفهرس عند التثبيت. ويستطيع المسؤول استبدالها
(`PUT /api/admin/modules/{id}/settings`)؛ فتبدل كل نسخة حملت الوحدة إلى نسخة مضبوطة بالقيم الجديدة، دون توقف. وإعادة
التثبيت تحتفظ بقيم المسؤول للمفاتيح التي لا تزال في الإصدار الجديد.

**الاستثناء: Elsa.** ينسخ وقت التشغيل سلسلة اتصال Elsa وبيانات عميلها وعنوانيها من إعدادات المضيف إلى الوحدة ذات المعرف
`elsa`. وهذه المفاتيح بيد المضيف وحده: لا تخزنها واجهة الإعدادات أبدا، والمجمع الذي يشغل `elsa` من دونها يظهر خطأ إعداد في صفحة
وحدات المضيف (انظر [Elsa](/ar/modules/elsa/)).

**تجاوزات المضيف.** يستبدل `Modules:Settings:{id}:{key}` في إعدادات نسخة ما الإعداد `{key}` للوحدة `{id}` عندما تحمل
تلك النسخة الوحدة، ويغلب القيمة المخزنة في الفهرس. استعمله للقيم التي تختلف من نشر إلى آخر، مثل
`Modules__Settings__client-modules__ClientModules__Path=/data/client-modules`.

- لا يكتب التجاوز في الفهرس أبدا.
- يذكر السجل مفاتيحه (لا قيمها) عند التحميل.
- يقرأ عند التحميل، فتغييره يحتاج إلى إعادة تشغيل.
- هو إعدادات عادية، فليس مكانا للأسرار هو الآخر.

**الوحدات المحلية (في Development فقط).** يوجه `Modules:Local:{id}=<folder>` وقت التشغيل إلى مجلد مخرجات بناء الوحدة.
فعند بدء التشغيل يثبت وقت التشغيل المجلد كأنه رفع إذا تغيرت ملفاته، ويفعّله في المرة الأولى. وتستعمله ساحات تجربة الوحدات،
فيظهر التغيير بإعادة البناء وإعادة التشغيل دون حزم أو رفع. ويتجاهل خارج Development.

## ما لم يغط بعد

- جدول وحدات حقيقي بدلا من `modules.json` وملف قفل.
- توقيع الحزم والتحقق منها. (واجهة الإدارة محمية: تحتاج إلى `platform.modules.manage`.)
- مستهلكو رسائل الوحدات وخدماتها المستضافة (أداة نطاق المستأجر موجودة).
- الخدمات ذات المفاتيح داخل الوحدات.
- استعادة تبعيات `.nupkg`: اشحن التبعيات في صيغة `.zip` بدلا من ذلك.
- تصريف الطلبات الجارية قبل التفريغ (التبديل لا يحتاج إليه: تبقى النسخة القديمة تخدم حتى تستبدل).

نقاط النهاية والإعدادات وقواعد التحزيم: [مرجع واجهة وحدات التشغيل](/ar/reference/runtime-modules-api/).
