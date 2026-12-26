---
title: البطولات Tournament
description: "وحدة التشغيل Tournament: الفرق والقوائم والبطولات والجداول والنتائج والترتيب وتشكيلات المباريات والاهداف والبطاقات وواجهة عامة مجهولة للموقع."
sidebar:
  order: 1
---

**Tournament** (المستودع
[`ModularBlazor.Module.Tournament`](https://github.com/soft-square-net/ModularBlazor.Module.Tournament)، ومعرف الوحدة وبادئة المسار ومخطط قاعدة البيانات `tournament`)
تدير بطولات اي رياضة وكرة القدم اولا، بالعربية والانجليزية ومن اليسار لليمين ومن اليمين لليسار. تبنى على Module SDK `1.0.0-preview.26` بطبقات Ardalis Clean Architecture.
كتبت هذه الصفحات من README المستودع والشيفرة. **اختبرت الوحدة باختبارات الوحدة والمكونات وSQLite وتكامل Module.Site؛ لا بطولة حية ولا مباراة حقيقية ولا جهاز حقيقي
وراءها، ولم تفحص صفحات Blazor في متصفح لاجل هذا التوثيق.**

## ما تفعله

| المجال | الصفحة |
| --- | --- |
| الرياضات والفرق والقوائم والتشكيلات المسجلة للبطولة والبطولات والمشاركون وتوليد الجداول | [البطولات والجداول](/ar/modules/tournament/tournaments-and-fixtures/) |
| النتائج والجداول وتقدم الادوار الاقصائية والنتائج المباشرة والاهداف والبطاقات وتشكيلات المباريات والدقائق الملعوبة | [النتائج والتشكيلات والاحداث](/ar/modules/tournament/results-and-lineups/) |
| الواجهة العامة المجهولة وصفحات Module.Site والمربعات وموعد البداية وتقارير المباريات | [الصفحات العامة والتقارير](/ar/modules/tournament/public-and-reports/) |
| الاعدادات | [الاعدادات](/ar/modules/tournament/configuration/) |
| المسارات | [واجهة API](/ar/modules/tournament/api/) |
| الصلاحيات | [الصلاحيات](/ar/modules/tournament/permissions/) |
| البناء والتجربة | [التشغيل محليا](/ar/modules/tournament/running-locally/) |

## الاجزاء

- **وحدة الخادم** (`WebApi.Modules.Tournament.Web`، ترفع في Host Modules): مسارات تحت `/api/tournament`.
- **عميل API مكتوب الانواع** (`WebApi.Modules.Tournament.Client`، وحدة عميل مخفية يولدها NSwag من `src/openapi/tournament.json`).
- **وحدة العميل** (`Module.Tournament`، ترفع في Client Modules بعد عميل API) بهذه الصفحات:

| الصفحة | ما فيها |
| --- | --- |
| `/tournament` (قائمة "Tournaments") | قائمة ونموذج (اسماء ورياضة وتواريخ) والمشاركون والنشر وايقافه واعدادات تقارير المباريات |
| `/tournament/teams` (قائمة "Teams") | قائمة وبحث واضافة وتعديل وحذف الفرق؛ وقائمة اللاعبين مع استيراد "paste a list" |
| `/tournament/squads/{id}` | التشكيلة التي يحضرها كل فريق للبطولة |
| `/tournament/fixtures/{id}` | اختيار الصيغة ومعاينة الخطة وحفظها |
| `/tournament/results/{id}` | الجداول والنتائج وحقول المباشر وافضل الهدافين وروابط الاحداث والتشكيلات و**Create report** و**Link report** |
| `/tournament/results/{id}/events/{matchId}` | اهداف وبطاقات مباراة منتهية |
| `/tournament/results/{id}/lineup/{matchId}` | تشكيلات مباراة وتبديلاتها |

تظهر الاخطاء مثل 403 و409 رسائل. عناصر القائمة مفتوحة للمستخدمين المسجلين وتقرر الواجهة.

## الاحداث

تنشر الوحدة `tournament.tournament-published.v1` و`...-unpublished.v1` و`...-changed.v1` و`tournament.result-recorded.v1` و`...-cleared.v1` و`tournament.live-score-changed.v1`
و`tournament.match-events-changed.v1` و`tournament.lineup-changed.v1` و`tournament.report-changed.v1` عبر صندوق الاحداث الصادرة في الحفظ نفسه. ولا تشترك في شيء.

## غير منجز

انشاء تقرير مباراة تلقائيا من الواجهة وحدها (تفعله صفحة النتائج)، وترجمة تقرير من صفحات Tournament، ومسودات Social مباشرة من `tournament.result-recorded.v1`، واي قاعدة رياضة
خارج جدول ملفات الرياضات.
