---
title: صلاحيات وادوار ونطاقات Social
description: "صلاحيات Social الاحدى عشرة، والمسارات التي تحرسها كل منها، وهوية سير العمل التي تؤكد الموافقات، والاستدعاءات القانونية المجهولة."
sidebar:
  label: الصلاحيات والادوار والنطاقات
---

:::note[المصدر]
قرئت من `ModularBlazor.Module.Social` فرع `main` (`9cd1085`): `SocialPermissions.cs` وجدول المسارات في README و
`LegalEndpoints.cs`. لم تشغل.
:::

يمنحها مديرو المستاجر. الوحدة مرتبطة بالمستاجر: سجل الدخول الى مستاجر لاستخدامها.

## الصلاحيات

| الصلاحية | تسمح ب |
| --- | --- |
| `social.accounts.manage` | ربط الحسابات وفصلها، وتحديد من ينشر على كل حساب، وتسجيل تطبيق المستاجر الخاص. لا تعمل اثناء التصرف باسم مستخدم اخر |
| `social.publish` | معاينة النص التمهيدي، ونشر قصة، وحذف هذا المنشور، وارسال مسودة او جدولتها او الغاؤها او تقديمها، وانشاء مسودات الفيديو. ومحدودة ايضا لكل حساب بقائمة الناشرين |
| `social.analytics.read` | قراءة سجل المنشورات |
| `social.rules.manage` | انشاء القواعد التي تصنع المسودات وتغييرها وحذفها |
| `social.posts.approve` | **صلاحية القرار** في سير الموافقة: من يملكها في وحدة القصة يطلب منه القبول او الرفض. تمنح للاشخاص |
| `social.workflow.command` | صلاحية **هوية** سير العمل: تؤكد التقديمات وترسل القرارات. تمنح لخدمة سير العمل ولا تمنح لشخص (محجوبة اثناء التصرف باسم اخر) |
| `social.embeds.read` | قراءة عنوان التضمين ومقتطفه لفيديوهات القصة على YouTube، للوحدات التي تعرض فيديو |
| `social.stats.read` | قراءة الارقام التي اعطتها الشبكات للمنشورات، والمجاميع لكل قصة |
| `social.comments.read` | قراءة التعليقات المخزنة. **فيها اسماء عرض المعلقين وهي بيانات شخصية: امنحها في اضيق نطاق** |
| `social.settings.read` | قراءة الجاهزية وصفحة الاعدادات |
| `social.settings.manage` | تغيير صندوق البريد لتواصل تطبيقات المنصة. محجوبة اثناء التصرف باسم اخر |

## المسارات

كلها تحت `/api/social`.

| المسار | يحتاج |
| --- | --- |
| `GET /readiness` | اي من `settings.read` و`accounts.manage` و`publish` |
| `GET /accounts` | `accounts.manage` او `publish` او `settings.read` او `analytics.read` |
| `POST /accounts/telegram` و`/accounts/{network}/start` و`.../complete` و`.../select` و`PUT /accounts/{id}/posters` و`DELETE /accounts/{id}` | `social.accounts.manage` |
| `GET /apps` و`PUT /apps/{network}` و`DELETE /apps/{network}` | `social.accounts.manage` (و`GET` ايضا `settings.read`) |
| `GET /teaser` و`POST /posts` و`DELETE /posts/{id}` و`POST /posts/{id}/send` و`/schedule` و`/cancel` و`/submit` | `social.publish` |
| `GET /posts` | `publish` او `analytics.read` |
| `GET /videos` و`GET /videos/{postId}` | `publish` او `analytics.read` |
| `POST /videos` و`PUT /videos/{postId}` | `social.publish` |
| `GET /videos/embeds?storyId=` | `embeds.read` او `publish` او `analytics.read` |
| `GET /stats?storyId=` و`GET /stats/posts/{postId}` | `social.stats.read` |
| `POST /stats/posts/{postId}/refresh` | `social.publish` |
| `GET /stats/posts/{postId}/comments` | `social.comments.read` |
| `DELETE /stats/posts/{postId}/comments` | `comments.read` او `publish` |
| `GET /settings` | `settings.read` او `settings.manage`؛ و`PUT /settings`: `social.settings.manage` |
| `GET /rules` | `social.rules.manage` او `accounts.manage` |
| `POST` و`PUT` و`DELETE /rules...` | `social.rules.manage` |
| `POST /workflow/posts/{id}/confirm-submitted` و`/approve-approvers` و`/reject-approvers` و`/approve` و`/reject` | `social.workflow.command`. مسارات محرك سير العمل: ليست للاشخاص وليست في وثيقة OpenAPI ولا في العميل |

`{network}` هي `facebook` او `youtube` او `x` او `instagram` او `linkedin` او `tiktok`؛ ومسارات البدء والاكمال والاختيار
لكل شبكة في [الاعداد](/ar/modules/social/setup/).

## المسارات المجهولة

بلا تسجيل دخول لان الشبكات والقراء يستدعونها. تجيب تحت `/api/social/legal` على النطاق الرئيسي للمنظمة (انظر
[الصفحات القانونية والحذف](/ar/modules/social/legal/)).

| المسار | الحماية |
| --- | --- |
| `GET /legal/privacy` و`/terms` و`/data-deletion` و`/data-deletion/status?code=` | صفحات عامة. استعلام الحالة يحتاج رمزا من 32 خانة سداسية عشرية |
| `POST /legal/meta/data-deletion` و`/meta/deauthorize` | يفحص `signed_request` بـ HMAC-SHA256 والسر `Social:Facebook:AppSecret` قبل قراءته |
| `POST /legal/tiktok/webhook` | يفحص ترويسة `TikTok-Signature` (HMAC-SHA256 على الوقت والجسم) ويرفض وقتا يبعد اكثر من 300 ثانية |

## الادوار وهوية سير العمل

الوحدة لا تعلن ادوارا. الموافقة تستخدم منحتين مختلفتين في النوع:

- **المعتمدون** يملكون `social.posts.approve` على **وحدة** القصة (والمنحة على وحدة اعلى تشملها). يستثنى من قدم المنشور ما لم
  تسمح القاعدة بان يوافق المؤلف.
- **هوية سير العمل** (عميل النطاق `social` في `Workflows:Domains:social`) تملك `social.workflow.command` في المستاجر. بدونها
  ترفض استدعاءات المحرك.
