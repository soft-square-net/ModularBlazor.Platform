---
title: اعدادات Tournament
description: "اعدادات Tournament الثلاثة واعدادات المضيف التي تعتمد عليها ميزات الوحدة."
sidebar:
  label: الاعدادات
  order: 6
---

الاعدادات في القسم `Tournament`، وقيمها الافتراضية من بيان الوحدة وتتغير لكل مضيف في صفحة Host Modules.

| الاعداد | الافتراضي | المعنى |
| --- | --- | --- |
| `Tournament:MaxPageSize` | 100 | اكبر صفحة تعيدها قائمة |
| `Tournament:ApiBaseUrl` | فارغ | عنوان البوابة الذي تستعمله الصفحات العامة للبحث عن تقرير مباراة في Content (`GET {ApiBaseUrl}/api/content/public/{publicId}`)؛ الفارغ يعني لا روابط تقارير في الصفحات العامة |
| `Tournament:RequestTimeoutSeconds` | 5 | كم يجوز ان يستغرق البحث عن تقرير قبل ترك الرابط |

اماكن اخرى للضبط:

- **Module.Site**: `Site:Tournaments:Enabled=true` يعرض صفحات البطولات.
- **لكل بطولة**، لا اعداد عام: التقرير التلقائي وفئة Content له (لوحة **Match reports** في صفحة Tournaments).
- **المضيف**: `Access:DevGrants` في الملعب فقط.

لا تشترك الوحدة في احداث ولا تعلن مواضيع حية.
