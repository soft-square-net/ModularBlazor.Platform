---
title: "العرض العربي الثاني"
description: "تشغيل النسخة الثانية من العرض العربي: كل الوحدات، واستوديو Content Designer الجديد، وMinIO، والأرشيف المركزي، ولوحة النشر."
sidebar:
  order: 3
---

النسخة الثانية من [العرض العربي](/ar/demo/)، ببيانات ومنافذ خاصة بها، مبنية من `main` الحالي للمنصة والوحدات. وهي في
[ModularBlazor.Samples](https://github.com/soft-square-net/ModularBlazor.Samples)، في المجلد `demo/arabic-newsroom` على
الفرع `main`. وبعض الإضافات اللاحقة موجودة على [فرع آخر](#على-الفرع-claudedemo-central-archive-فقط) فقط.

:::caution[للتطوير فقط]
تنشأ الحسابات والأسرار على جهازك عند أول تشغيل. أبق العرض على جهازك.
:::

## المتطلبات

كما في [العرض الأول](/ar/demo/run/): ويندوز وحزمة .NET 10 وDocker Desktop والمتغير `GITHUB_PACKAGES_TOKEN` لبناء
الوحدات. ضع `Platform` و`Readers` والمستودعات التالية جنبا إلى جنب. كلها مطلوبة، ويتوقف السكربت ويسرد الناقص:

`Module.Organization`، `Module.Shifts`، `Module.DynamicFields`، `Module.Keywords`، `Module.Taxonomies`،
`Module.Content`، `Module.NewsRoom`، `Module.Storage`، `Module.Media`، `Module.Archiving`، `Module.Seo`،
`Module.ContentDesigner`، `Module.Site`، `Module.Elsa`، `Module.Search`، `Module.Ai`، `Module.Readers`،
`Module.Impersonation`، `Module.Audience`، `Module.GeoIP`، `Module.Widgets`، `Modules.Ads.Server`.

## التشغيل

```powershell
git -C ModularBlazor.Samples switch main
cd ModularBlazor.Samples\demo\arabic-newsroom
powershell -ExecutionPolicy Bypass -File .\demo.ps1 start -ReposRoot <folder with Platform, Readers and the modules>
powershell -ExecutionPolicy Bypass -File .\demo.ps1 console
```

الأوامر `stop` و`reset -Force` و`shift` و`unlock` و`switch-on` / `switch-off` تعمل كما في [العرض الأول](/ar/demo/run/).
ويغير أول تشغيل ملفين في نسخة المنصة لديك: `wwwroot/appsettings.json` لعميل الويب (المنافذ والصفحة الرئيسية)
و`appsettings.Development.json` لخدمة الهوية (مستأجر العرض). استعمل نسخة تستطيع استعادتها.

## العناوين

| ماذا | العنوان |
| --- | --- |
| التطبيق (المؤسسة `alfajr` أو `archive`) | `http://localhost:5270/login` |
| وحدة تحكم العرض | `http://localhost:5280/demo/index.html` |
| الموقع العام | `http://alfajr.localhost:5280` |
| الهوية | `http://localhost:5290` |
| صندوق البريد (Mailpit؛ وSMTP على 5326) | `http://localhost:5325` |
| Readers | المنفذ `5740` |
| MinIO: واجهة S3 ووحدة التحكم | المنفذان `5300` و`5301` |

البيانات في وحدات تخزين Docker ‏`arabicdemo2-data` و`arabicdemo2-opensearch` و`arabicdemo2-minio`، ومعرف النشر
`arabicdemo2`.

## ما يضيفه

- **وحدات أكثر:** خادم الإعلانات، وGeoIP (دون قاعدة بيانات، فالعناوين مجهولة)، وصفحات إدارة Audience.
- **الودجات:** [وحدة Widgets](https://github.com/soft-square-net/ModularBlazor.Module.Widgets) ولوحة **Widgets** في
  الاستوديو. يأخذ مسؤول المستأجر `widgets.read` و`widgets.manage` و`widgets.place`، ويأخذ المصمم `widgets.read`
  و`widgets.place`. ولم تشغل هذه الإضافة على عرض جديد من الصفر.
- **استوديو Content Designer الجديد** مفعل للمستأجر، مع حفظ تخطيطات الأخبار العامة قوالب بأسماء عربية.
- **لوحة النشر صفحة رئيسية:** يضبط السكربت [`Shell:HomePage`](/ar/guides/menus/#الصفحة-الرئيسية) على `readers/export, contents/desk`:
  أول صفحة تربطها قائمة المستخدم. فتفتح لوحة النشر لمن لديه صلاحيتها، ويصل المحرر البسيط (أدناه) إلى *مكتبي*. وقائمة الوحدات
  تحت **حالة الوحدات**.
- **محرر بسيط:** الأمر `demo.ps1 simple-editor` يضيف كاتبة هي سلمى فؤاد بأربعة منشورات (مسودة وآخر معاد إليها وآخر قيد المراجعة
  وآخر منشور) ومهمتين بموعد نهائي، ويعطي النوعين *تقرير مباراة* و*وصفة* اسمين عربيين (والاسم الذي وضعه المستأجر يبقى)،
  ويضع دليلا عربيا في صفحة واحدة (`simple-editor-guide.md`). آمن عند إعادة التشغيل. ويحتاج صفحة *مكتبي* من Content. شوهد
  يعمل على العرض الجاري؛ ولم يجر تشغيل كامل من الصفر.
- **بيانات البطولة:** يصنع `seed-tournament.ps1`، الذي يشغله `seed-extras.ps1`، «كأس النخيل» الوهمي: أربعة فرق بثلاثة عشر لاعبا
  لكل فريق، ودوري من مرحلة واحدة، وتشكيلتين للمباراة الأولى، ونتيجة 2-1 بأهداف وتمريرة حاسمة وبطاقة صفراء وتبديل. ويتخطى ما
  هو موجود. ولا يثبت `install.ps1` وحدة Tournament على `main`، فعلى عرض جديد يكتفي هذا الجزء بتحذير حتى تثبت الوحدة. انظر
  [Tournament](/ar/modules/tournament/).
- **روابط في الصفحات المنشورة:** يضبط `install.ps1` عنوان صفحة الكلمة المفتاحية (`/{language}/tags/{slug}`) وصفحة الكاتب
  (`AuthorUrlTemplate`، `/{language}/authors/{slug}`) و`Content:Render:SiteBaseUrl` (لتربط البطاقات في القوائم بمنشوراتها)
  و`Seo:PublicBaseUrl` (لتحتفظ روابط الخلاصات بمنفذ العرض؛ ويحتاج Module.Seo يقرؤه). والسكربت صار يحتفظ بإعدادات الوحدة
  الموجودة عند إعادة التثبيت؛ فقد كان يبحث في المكان الخطأ ويضيع ما عدل يدويا. وفحص سكربت التثبيت نحويا ولم يشغل من الصفر.
- **المناوبات:** `demo.ps1 shift` يخطط مناوبة العرض لتنتهي حيث تبدأ المناوبة التالية المخططة للمكتب (والمسودات تحسب)، وينهي
  مناوبته الأقدم أولا، ويتوقف برسالة لا بخطأ إن كانت مناوبة أخرى تشغل وقت المكتب أو تبدأ التالية بعد أقل من 15 دقيقة. وذلك لأن
  Shifts لم يعد يسمح بتداخل مناوبتين لوحدة واحدة. جرب على عرض جار بـWindows PowerShell 5.1؛ ولم يجرب PowerShell 7.
- **MinIO تخزينا ثانويا:** اتصال التخزين `minio` والحاوية `arabicdemo2`. تبقى الملفات الجديدة على القرص المحلي حتى يضع
  مسؤول المنصة المستأجر أو طبقة عليه (صفحة اتصالات التخزين). تسمح الحاوية بالتنزيل دون دخول، وينقص إصدار MinIO هذا
  إصلاحات أمنية. وقد يفشل سحب الصورة على جهاز لا يحتفظ بها (لم يتحقق من ذلك).
- **الأرشيف المركزي:** مستأجر ثان `archive` (الوحدة *Central Services > Central Archive*)، ومسؤوله
  `archive-admin@modular.local` بكلمة مرور العرض. و`alfajr` مرتبط به (`archive.deposit` و`archive.read` وحصة 1 GB
  للمجموعات). أودع من مستكشف الملفات أو من خبر. ويعمل `central-archive.ps1` عند كل تشغيل ويضيف الناقص فقط.
- **مضيفات إيداع إضافية:** يرفض إيداع ملف في حاوية S3 خاصة بالمستأجر ما لم يعرف التخزين المضيف. اكتب هذه المضيفات في
  `.data\exchange-hosts.txt`، واحدا في كل سطر (خارج Git)، ثم أعد التشغيل. وتمرر إلى `Storage:Exchange:AllowedHosts`.

## على الفرع claude/demo-central-archive فقط

هذه الإضافات **ليست على `main`**. وذلك الفرع بدوره لا يتضمن إضافة الودجات أعلاه، فلا يوجد فرع واحد فيه كل شيء.

```powershell
git -C ModularBlazor.Samples switch claude/demo-central-archive
```

- **Collabora Online:** تفتح مستندات Office من مستكشف الملفات في محرر (Collabora CODE في حاوية على
  `http://localhost:9980`، انظر [محرر المستندات في Storage](/ar/modules/storage/)). اضبط `DEMO_OFFICE=off` لتركه. وCODE هو
  إصدار التطوير، أما الإنتاج فيحتاج إلى اشتراك Collabora Online.
- **اتصال تخزين بمجلد:** اتصال تخزين اسمه `folder` في `.data\folder-storage`، أو في المجلد أو المشاركة الشبكية المعطاة في
  `DEMO_STORAGE_FOLDER`. ولم تجرب مشاركة شبكية.
- **قارئ الويب:** يعرض `http://alfajr.localhost:5280/reader/` أحدث الأخبار والأقسام وصفحة الخبر، بالعربية أو الإنجليزية، من
  [خدمة Readers](/ar/modules/readers/) العامة فقط. ليس فيه بحث، ولم يفحص زر المزيد وعدد من أنواع الكتل. وفي وحدة تحكم العرض
  رابط إليه.

## ما لم يتحقق منه

- إعداد كامل من الصفر مع كل التغييرات اللاحقة (MinIO والأرشيف المركزي والصفحة الرئيسية)، والدخول إلى مستأجر الأرشيف
  من المتصفح.
- عند إضافة العرض كانت صفحة **القرارات المعلقة** في Elsa تجيب بالخطأ 500؛ ولم يعد فحصها.
