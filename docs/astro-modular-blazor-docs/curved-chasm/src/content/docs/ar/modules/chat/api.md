---
title: واجهة Chat API
description: مسارات Chat تحت /api/chat مجمعة حسب المجال مع الصلاحية التي يحتاجها كل مسار.
sidebar:
  label: واجهة API
  order: 4
---

:::note[المصدر]
قرئ من `ModularBlazor.Module.Chat` على `main`: `ChatRoutes.cs` وفئات النقاط. وثيقة OpenAPI المصدرة في `src/openapi/chat.json` ومنها يولد العميل `WebApi.Modules.Chat.Client`.
:::

كل المسارات تحت `/api/chat` وتحتاج مستخدما مسجل الدخول داخل مستأجر (ترويسة `X-Tenant` أو مستأجر الرمز)، عدا webhook خادم الوسائط. قواعد المجال تجيب بتفاصيل المشكلة (403 و404 و409).

## المحادثات والأشخاص

| المسار | الصلاحية | ماذا يفعل |
| --- | --- | --- |
| `GET /conversations` | `chat.read` | محادثاتي الأحدث أولا مع غير المقروء |
| `POST /conversations/direct` | `chat.send` | فتح المحادثة مع عضو في المستأجر |
| `POST /conversations` | `chat.manage` | إنشاء مجموعة خاصة، الرد 201 |
| `GET /conversations/channels` | `chat.read` | القنوات المفتوحة وهل أنا فيها |
| `POST /conversations/channels` | `chat.manage` | إنشاء قناة مفتوحة أملكها |
| `POST /conversations/{id}/join` | `chat.send` | الانضمام إلى قناة مفتوحة |
| `POST /conversations/{id}/leave` | `chat.read` | مغادرة مجموعة أو قناة (يمرر دور المالك) |
| `POST /conversations/{id}/members` | `chat.manage` | إضافة أعضاء (للمالك فقط وإلا 409) |
| `GET /conversations/{id}/messages` | `chat.read` | أحدث صفحة أو ما فاتني (`afterSeq`) أو الأقدم (`beforeSeq`)، و404 لغير العضو |
| `POST /conversations/{id}/messages` | `chat.send` | إرسال، النص قد يكون فارغا مع ملف واحد على الأقل (حتى 5)، و409 عند سباق مرسلين |
| `PUT /conversations/{id}/messages/{seq}` | `chat.send` | تعديل (المرسل خلال المهلة) |
| `DELETE /conversations/{id}/messages/{seq}` | `chat.send` | حذف (المرسل أو المالك) ويبقى أثر |
| `POST /conversations/{id}/read` | `chat.read` | تقديم موضع قراءتي |
| `POST /conversations/{id}/typing` | `chat.send` | إشعار مباشر بالكتابة لا يخزن |
| `GET /people?q=` | `chat.read` | بحث عن أعضاء المستأجر بالاسم |
| `GET /search?q=` | `chat.read` | بحث في محادثاتي (يوحد الألف والياء والتاء المربوطة والتشكيل والأرقام) |

الإشعارات المباشرة تذهب إلى موضوع كل عضو `user:{id}`: `chat.message` و`chat.message.changed` و`chat.read` و`chat.conversation` و`chat.peer-read` و`chat.call` و`chat.group-call` و`chat.report-resolved`.

## النشاط ورسائل النظام

| المسار | الصلاحية | ماذا يفعل |
| --- | --- | --- |
| `GET /activity/badge` | `chat.read` | محادثات غير مقروءة مع الدعوات المنتظرة (شارة الـ dock) |
| `GET /activity/notices` | `chat.read` | إشعارات "بانتظارك" |
| `POST /activity/heartbeat` و`GET /activity/presence` | `chat.read` | الحضور بين من أشاركهم محادثة |
| `POST /system/messages` | `chat.system` | رسالة نظام في قناة أو مجموعة بالمعرف أو العنوان المطابق (ما تناديه خطوة HTTP في Elsa) |

## المكالمات

| المسار | الصلاحية |
| --- | --- |
| `GET /calls/ice` و`GET /calls/config` | `chat.call` |
| `POST /calls/signal` | `chat.call` |
| `POST /calls/room` و`POST /calls/guest-room` | `chat.call` |
| `GET /calls/history/{conversationId}` | `chat.call` |
| `POST /calls/webhook` | مجهول، والمستأجر اختياري، وتوقيع خادم الوسائط هو الاعتماد |

التفاصيل في [المكالمات](/ar/modules/chat/calls/).

## مؤسسات أخرى

| المسار | الصلاحية |
| --- | --- |
| `GET` و`PUT /external/policy` | `chat.manage` |
| `GET /external/me` و`GET /external/invitations` | `chat.read` |
| `PUT /external/me` و`POST /external/invitations` و`.../{id}/accept` و`.../decline` و`.../block` | `chat.send` |
| `POST /external/call-guests` و`GET /external/call-guests/{conversationId}` و`.../{id}/accept` و`.../{id}/decline` و`DELETE .../{id}` و`GET /external/call-invitations` | `chat.call` |

## الإشراف وبياناتي والتشفير

| المسار | الصلاحية |
| --- | --- |
| `POST /conversations/{id}/messages/{seq}/report` | `chat.send` |
| `GET /moderation/reports` و`POST .../{id}/resolve` و`POST .../{id}/context` | `chat.audit` |
| `GET` و`POST /moderation/holds` و`POST .../{id}/release` و`POST .../{id}/export` | `chat.audit` |
| `GET /moderation/audit` | `chat.audit` |
| `GET /me/export` و`GET /me/reports` | `chat.read` |
| `POST /me/erase` | `chat.send` |
| `GET /encryption` و`POST /encryption/enable` و`POST /encryption/rotate` | `chat.manage` |

قبول محادثة مع مؤسسة أخرى وبلاغ من مؤسسة أخرى وإشارة مكالمة تعمل أيضا كأوامر داخل الوحدة في نطاق المستأجر الآخر، وليست نقاط نهاية، فلا يستطيع عميل مناداتها.
