---
title: صفحات Tournament العامة وتقارير المباريات
description: "الواجهة العامة المجهولة وكيف يعرض Module.Site البطولات والمربعات وموعد البداية وتقارير المباريات وترجمتها ومسودات Social."
sidebar:
  label: الصفحات العامة والتقارير
  order: 5
---

## الواجهة العامة

البطولة عامة ما دامت منشورة فقط. الواجهة المجهولة تحت `/api/tournament/public` (المستاجر من المضيف او `X-Tenant`) لا تجيب الا عن بطولات منشورة: المسودة والمعرف المجهول يعطيان
مشكلة 404 نفسها فلا يتسرب شيء. `lang` مطلوب (`ar` و`en-GB` ...)؛ و`digits=arabic` يعرض الارقام الهندية العربية. الاجوبة `Cache-Control: no-store`؛ ويخزن Module.Site بحسب `stamp`
الذي يزيد مع كل تغيير في البطولة وجداولها وكل نتيجة.

| المسار | يعيد |
| --- | --- |
| `GET /public/tournaments?lang=&page=&pageSize=` | البطولات المنشورة الاحدث اولا: المعرف والاسم والرياضة والتواريخ وعدد الفرق |
| `GET /public/tournaments/{id}?lang=&digits=` | `{ name, sport, startsOn, endsOn, stamp, sections }`؛ و`sections` فيها HTML جاهز بالاسم: `teams` و`standings` و`fixtures` و`bracket`، و`scorers` عند وجود هدف؛ وتسرد `matches` المباريات المجدولة |
| `GET /public/tournaments/{id}/teams/{teamId}?lang=&digits=` | مكان فريق في جدوله وتشكيلته ومبارياته، HTML، مع `squad: [{ name, shirtNumber, position }]` (اسماء فقط) |
| `GET /public/tournaments/{id}/matches/{number}?lang=&digits=` | مباراة واحدة مع `homeScore` و`awayScore` و`kickoffAt` و`stamp` و`html` (النتيجة والوقت الاضافي والترجيح ورابط التقرير والاهداف والبطاقات بالدقيقة والتشكيلات) و`lineups: { home, away }`؛ و404 للمسودة ورقم مجهول ومباراة معفاة ومباراة فريقاها غير معروفين |
| `GET /public/matches?page=&pageSize=` | لخريطة الموقع: كل بطولة منشورة مع `numbers` مبارياتها التي لها صفحة ومعرفات `teams` |
| `GET /public/tournaments/{id}/widgets/{standings\|next\|scorers}?lang=&limit=&team=&digits=` | `{ html, stamp }` لـ Module.Widgets؛ `limit` من 1 الى 20؛ و`next` هي المباريات التالية التي لم تلعب؛ و404 عند عدم وجود ما يعرض |
| `GET /public/reports/{reportPublicId}/match?lang=` | `{ tournamentId, tournamentName, matchId, home, away, homeScore, awayScore, kickoffAt }` للمباراة التي تربط ذلك المنشور؛ و404 والا |

يتبع HTML عرف Widgets: كل قيمة مشفرة HTML، وبلا سكربت ولا `style` ولا معالج حدث ولا رابط، والاسماء داخل `<bdi>`، والجداول بـ `scope`، والاصناف تبدا بـ `tournament-*` ليصممها Site، والشجرة
ادوار اعمدة (صف flex لا SVG) تنعكس وحدها من اليمين لليسار. في صفحة البطولة كل مباراة `<li id="match-{number}">` فيشير `/tournaments/{id}#match-7` اليها.

## في الموقع العام

يعرض Module.Site الصفحات `/{lang}/tournaments` و`/{lang}/tournaments/{id}` و`.../teams/{teamId}` من هذه المسارات: اضبط `Site:Tournaments:Enabled=true` في مضيف Site (راجع README
الخاص بـ Site؛ وتغيير Site هو PR رقم 37 في Module.Site). يكتب Site `SportsEvent` من schema.org لكل مباراة مجدولة فريقاها معروفان في JSON-LD لصفحة البطولة، ويعرض المباراة في صفحة التقرير. صفحات الفرق في
خريطة موقع SEO. لم يفحص هنا هل وجه مضيف Site حي الى هذه المسارات.

## موعد البداية

`PUT /api/tournament/tournaments/{id}/matches/{matchId}/kickoff` مع `{ version, kickoffAt }` (UTC، وnull يلغي الجدولة، و`tournament.score`، والمباراة المعفاة لا تجدول). تعنون صفحة
النتائج الحقل "UTC". تغيير الموعد يغير `stamp` الصفحة.

## تقارير المباريات

تقرير المباراة منشور Content من اي نوع، وتحتفظ المباراة بـ **المعرف العام** له (`reportPublicId`). `PUT .../matches/{matchId}/report` مع `{ version, publicId }` يربطه او يفكه بمعرف فارغ (تحتاج المباراة نتيجة اولا، والمعرف حروف
وارقام و`-` و`_` وحتى 64). سحب النتيجة يسقط الرابط. تبحث الصفحات العامة عن كل منشور مربوط دون هوية عبر البوابة
(`GET {Tournament:ApiBaseUrl}/api/content/public/{publicId}?culture=`، والمستاجر في `X-Tenant`) وتعرض رابط **Match report** (`تقرير المباراة`) حين يكون المنشور منشورا ومساره القانوني عنوان `https://`
او مسار موقع. الفشل او الجواب البطيء (`Tournament:RequestTimeoutSeconds`) او `Tournament:ApiBaseUrl` الفارغ (الافتراضي) يترك الرابط وتبقى الصفحة تجيب. تبحث صفحة واحدة عن 60 تقريرا على الاكثر. الربط يرسل
`tournament.report-changed.v1`.

- **Create report.** في صفحة النتائج، لمباراة منتهية بلا تقرير زر **Create report**. يفتح نموذج منشور جديد في Content بالنوع `post.match-report` (من مكتبة DynamicFields الاولية؛ ويجب ان
  يملكه المستاجر) وعنوان من النتيجة مثل "Al Ahly 2-1 Masry". بعد الحفظ يعيد "Back, with this post's id" الى النتائج والمعرف معبأ، ويربطه **Link report**. يحتاج Module.Content في التطبيق نفسه.
- **مسودات تقارير تصنع لك.** في **Match reports** بصفحة Tournaments فعل الخيار واختر فئة Content (`PUT /tournaments/{id}/report-settings`، `tournament.manage`؛ والقائمة من Content). حفظ نتيجة في
  **صفحة النتائج** يصنع حينها مسودة `post.match-report` باسم من حفظ وبحقوقه ويربطها. لا شيء ينشر. معطل افتراضيا، والنتائج المدخلة بالواجهة وحدها لا تصنع تقريرا (الصفحة هي التي تفعل)، والمباراة
  ذات التقرير لا تنال ثانيا، واذا رفض Content او غاب حفظت النتيجة مع تحذير.
- **الترجمة.** لا ترجمة خاصة بالوحدة. التقرير منشور Content وContent يحفظ ترجمات لكل لغة، فاضف الترجمة الى المنشور؛ وربط المباراة بالمنشور لا باللغة. يطلب القراء بـ `?culture=` على العنوان العام للمنشور
  (لا يوجد `?lang=`). الترجمة الى لغة المنشور نفسها لا تقدم ابدا. فحص في العرض العربي في ديسمبر 2026 بـ `?culture=fr`.
- **Social.** لا تنشر الوحدة شيئا بنفسها. التقرير المنشور قصة Content فتحوله قواعد Module.Social الى **مسودة** يراجعها ويرسلها من يملك `social.publish`؛ ضع التقارير في قسم او فئة
  خاصة في Content ورشح القاعدة بها. غير منجز بالقصد: انشاء التقارير تلقائيا عند النتائج، ومسودات Social مباشرة من `tournament.result-recorded.v1`.
