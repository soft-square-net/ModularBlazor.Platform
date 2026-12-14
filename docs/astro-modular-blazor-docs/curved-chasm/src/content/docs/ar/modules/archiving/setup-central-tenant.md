---
title: إعداد مستأجر الأرشيف المركزي
description: إنشاء وحدات المؤسسة والمستأجرين الثلاثة وروابط المستأجرين وإعدادات المضيف، خطوة بخطوة.
sidebar:
  order: 20
---

تحتاج وحدة [Organization](/ar/modules/organization/) (الخدمة المركزية والموصّل) و[Storage](/ar/modules/storage/) وArchiving على المضيف.
في المستودع `ModularBlazor.Samples` ملعب `samples/ArchivingCentral` ينفذ كل هذا على منافذ جديدة، وملف `setup.ps1` فيه هو المرجع العملي.

## 1. المؤسسة

أنشئ مؤسسة ثم:

- قطاعًا **الخدمات المركزية** وفيه قسم **الأرشيف المركزي**: هذه الوحدة ستملك مستأجر الأرشيف؛
- قطاعًا لكل مطبوعة (يملك مستأجر المطبوعة).

## 2. المستأجرون

أنشئ **بذرة مستأجر** لكل واحد: بذرة الأرشيف جذرها القسم، وبذرة كل مطبوعة جذرها قطاعها، كلها لمعرّف نشر المضيف
(`Platform:DeploymentId`). ينشئ المضيف المستأجرين خلال دورة المطابقة.

## 3. الاتفاقيات

لكل مطبوعة اطلب **رابط مستأجرين** من وحدة المطبوعة إلى وحدة الأرشيف المركزي بالقدرتين `archive.deposit` و`archive.read`،
ثم اقبله من جهة الأرشيف. الإعدادات: `defaultVisibility` (`owner` أو `publications` أو `organization`) و`collectionQuotaBytes` اختياريًا.
إلغاء الرابط يوقف ما أتاحه فورًا ولا يمحو شيئًا.

## 4. إعدادات المضيف

ضعها في إعدادات المضيف (`Modules:Settings:archiving:Archiving:<Key>`)؛ الأسرار في مخزن الأسرار لا في فهرس الوحدات.

| الإعداد | القيمة |
| --- | --- |
| `Archiving:CentralTenant` | معرّف مستأجر الأرشيف، مثل `archive` |
| `Archiving:ApiBaseUrl` | البوابة التي ينادي منها الأرشيف الوحدات المجاورة |
| `Archiving:DeploymentId` | قيمة `Platform:DeploymentId` للمضيف: الرابط يذكر بذورًا والاتفاقية مستأجرين، فيسأل الأرشيف Organization أي مستأجر أنشأته كل بذرة |
| `Archiving:ServiceAuthority` و`ServiceClientId` و`ServiceClientSecret` | عميل خدمة الوحدة (client credentials)؛ أدرجه في `Organization:ServiceClients` للخدمة المركزية |
| `Tenancy:CrossTenant:Grants` | عنصر لكل مطبوعة وقدرة: `{ Caller: "daily", Server: "archive", Capability: "archive.deposit" }` ثم مثله لـ`archive.read` |
| `DataProtection:KeysPath` | حلقة مفاتيح دائمة مشتركة بين كل مستأجري المضيف: يحفظ Storage بها أسرار الاتصالات ويجب أن تُفتح تذاكر التصدير في مستأجر الأرشيف |

## 5. Storage في مستأجر الأرشيف

ينشئ عميل خدمة الأرشيف مجلدات المجموعات في مستأجر الأرشيف، فيحتاج صلاحيات هناك: `storage.lifecycle` و`storage.archive-read`
(يطلبهما بيان وحدة Archiving)، و**`storage.archive-write`** التي تمنحها **في مستأجر الأرشيف وحده** (ليست في البيان
عمدا، لأن منح البيان تذهب إلى كل المستأجرين). وبها ينشئ العميل المجموعات ويضبط حصصها ويستورد إليها ويطلب الاستعادة
ويحذف الملفات نهائيا، داخل المجموعات فقط (انظر [صلاحيات Storage](/ar/modules/storage/permissions/)). لا تمنحه
`storage.admin` أبدا. وسكربت `setup.ps1` في عينة ArchivingCentral يمنحها. وعلى أحدهم فتح الملفات مرة واحدة لينشأ الجذر
المشترك. ثم [اربط حاوية](/ar/modules/archiving/connect-a-bucket/).

## تحقق

- `GET /api/archiving/central/agreements` في مستأجر الأرشيف يعرض كل رابط `Active` مع `deposits` و`reads`.
- `GET /api/archiving/connector/status` في المطبوعة يقول `configured` و`serviceClientConfigured`.
- إن أجاب أول إيداع "No active agreement" فالناقص هو الرابط أو التفويض عبر المستأجرين أو `Archiving:DeploymentId`.
