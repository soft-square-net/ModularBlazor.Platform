---
title: صلاحيات وادوار ونطاقات Widgets
description: "صلاحيات وحدة Widgets الثلاث، والمسارات التي تحرسها كل منها، والمسار العام المجهول."
sidebar:
  label: الصلاحيات والادوار والنطاقات
---

يمنحها المديرون لكل مستاجر.

| الصلاحية | تسمح ب |
| --- | --- |
| `widgets.read` | رؤية اعدادات المربعات وقراءة ما اوقف في منشور |
| `widgets.manage` | تغيير الاعدادات ورؤية السجل واستعادة اصدار |
| `widgets.place` | وضع كتلة `widget-area` في منشور مصمم وايقاف المربعات في منشور واحد. **ليست** ضمن `widgets.manage` |

| المسار تحت `/api/widgets` | يحتاج |
| --- | --- |
| `GET /settings` | `widgets.read` |
| `PUT /settings` و`/settings/history*` و`/settings/restore/{version}` | `widgets.manage` |
| `GET /posts/{post}/overrides` | `widgets.place` او `widgets.read` |
| `PUT` و`DELETE /posts/{post}/overrides` | `widgets.place` |
| `GET /public/page` | مجهول، والمستاجر من اسم المضيف او `X-Tenant` |

لا تعلن الوحدة ادوارا ولا نطاقات خاصة بها.
