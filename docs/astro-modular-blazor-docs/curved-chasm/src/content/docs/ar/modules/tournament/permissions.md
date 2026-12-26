---
title: صلاحيات Tournament وادوارها ونطاقاتها
description: "صلاحيات وحدة Tournament الثلاث والمسارات التي تحرسها كل صلاحية، والمسارات العامة المجهولة."
sidebar:
  label: الصلاحيات والادوار والنطاقات
  order: 2
---

يمنحها المسؤولون لكل مستاجر.

| الصلاحية | تسمح بـ |
| --- | --- |
| `tournament.read` | قراءة الفرق والقوائم والبطولات والجداول والترتيب والهدافين والتشكيلات؛ ومعاينة خطة جدول |
| `tournament.manage` | انشاء الفرق واللاعبين والبطولات وتعديلها وحذفها؛ واختيار المشاركين والتشكيلات؛ وحفظ الجداول ومسحها؛ واعدادات تقرير المباراة؛ والنشر وايقافه |
| `tournament.score` | ادخال النتائج وتصحيحها ومسحها؛ والنتائج المباشرة؛ ومواعيد البداية؛ وربط تقرير مباراة او فكه؛ والاهداف والبطاقات؛ والتشكيلات |

| المسار تحت `/api/tournament` | يحتاج |
| --- | --- |
| `GET` على `/teams` و`/tournaments` و`/tournaments/sports` والجداول والترتيب والهدافين والتشكيلات وتشكيلات البطولة؛ و`POST .../fixtures/preview` | `tournament.read` |
| `POST` و`PUT` و`DELETE` على `/teams` واللاعبين و`/tournaments` والمشاركين والتشكيلات و`PUT /report-settings` و`PUT` و`DELETE .../fixtures` و`POST .../publish` و`.../unpublish` | `tournament.manage` |
| `PUT` و`DELETE .../matches/{id}/result` و`PUT .../live` و`.../kickoff` و`.../report` و`.../events` و`.../lineup/{teamId}` | `tournament.score` |
| `/public/...` | مجهول؛ المستاجر من اسم المضيف او `X-Tenant`؛ البطولات المنشورة فقط |

كل مسار اخر يحتاج مستدعيا مسجلا في مستاجر. لا تعلن الوحدة ادوارا ولا نطاقات. في الملعب (playground) يحصل `acme-admin@modular.local` على `tournament.*` ويحصل
`editor@modular.local` على `tournament.read` (للتطوير فقط).

زر **Create report** يحتاج ايضا حق الشخص نفسه في الكتابة في Module.Content لان المسودة تصنع باسمه. وقائمة فئات اعدادات التقرير تاتي من Content ايضا.
