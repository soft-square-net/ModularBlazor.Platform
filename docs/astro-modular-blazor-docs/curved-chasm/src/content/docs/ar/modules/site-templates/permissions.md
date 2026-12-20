---
title: صلاحيات وادوار ونطاقات SiteTemplates
description: "صلاحيتا وحدة SiteTemplates، والمسارات التي تحرسها كل منهما، والمسار العام المجهول."
sidebar:
  label: الصلاحيات والادوار والنطاقات
---

يمنحها المديرون لكل مستاجر.

| الصلاحية | تسمح ب |
| --- | --- |
| `sitetemplates.read` | رؤية القوالب |
| `sitetemplates.manage` | تغييرها ورؤية سجلها واستعادة اصدار سابق |

| المسار تحت `/api/sitetemplates` | يحتاج |
| --- | --- |
| `GET /templates` | `sitetemplates.read` |
| `PUT /templates` و`/templates/history*` و`/templates/restore/{version}` | `sitetemplates.manage` |
| `GET /public/page` | مجهول، والمستاجر من اسم المضيف او `X-Tenant` |

لا تعلن الوحدة ادوارا ولا نطاقات خاصة بها.
