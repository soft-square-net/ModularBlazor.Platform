---
title: اعداد Social
description: "تثبيت وحدة Social واعداداتها وبوابة الكيان القانوني التي تحرس الربط، وربط كل شبكة، وتطبيقك الخاص، وحدود ما اختبر."
sidebar:
  label: الاعداد
---

:::caution[لم تختبر على شبكات حقيقية]
لم يجرب اي شيء هنا مع بوت Telegram حقيقي ولا تطبيق Meta ولا مشروع Google ولا حساب شبكة اخرى. كل قيمة تذكر هنا من نقطة نهاية
او نطاق او حد لشبكة هي من التوثيق وغير مؤكدة.
:::

## التثبيت

1. ضغط ناتج بناء `WebApi.Modules.Social.Web` ورفعه في **Host Modules** ثم تفعيله. تعمل ترحيلات المستاجر لكل مستاجر
   (مولدة لـ PostgreSQL وSQL Server وMySQL وOracle ولم يشغل منها شيء على قاعدة بيانات حقيقية).
2. في **Client Modules** ارفع عميل الواجهة `soft.square.net.WebApi.Modules.Social.Client.dll` اولا ثم
   `soft.square.net.Module.Social.dll`.
3. اضبط `Social:SiteBaseUrl` واعدادات الشبكات التي تستخدمها (ادناه). ضع معرفات التطبيقات واسرارها الحقيقية في اعدادات
   المضيف فقط، ولا تضعها في مستودع ابدا.
4. اكمل الكيان القانوني للمنظمة المالكة في [Organization](/ar/modules/organization/) (ادناه).
5. امنح [الصلاحيات](/ar/modules/social/permissions/).

مجلد `playground/` في المستودع تطبيق Aspire يشغل الوحدة مع المنصة. لم يستخدم لكتابة هذه الصفحات.

## الاعدادات

القسم `Social` في صفحة Host Modules. قيم Meta وGoogle وX وLinkedIn وTikTok في البيان فارغة وهي للتمثيل فقط.

| المفتاح | الافتراضي | المعنى |
| --- | --- | --- |
| `Social:SiteBaseUrl` | فارغ | العنوان العام للموقع. يضاف اليه مسار القصة. **مطلوب للنشر** |
| `Social:ApiBaseUrl` | `http://localhost:5080` | البوابة التي تقرا منها واجهة Content العامة |
| `Social:Telegram:ApiBaseUrl` | `https://api.telegram.org` | عنوان واجهة البوت |
| `Social:Facebook:AppId` و`AppSecret` و`RedirectUri` | فارغ | تطبيق Meta للمنصة. `RedirectUri` هو صفحة العميل `/social/oauth/facebook`. فارغ: لا يمكن ربط Facebook |
| `Social:Facebook:PostMode` | `link` | `link` (الصورة من وسوم Open Graph للصفحة) او `photo` |
| `Social:Facebook:Scopes` | `pages_show_list,pages_read_engagement,pages_manage_posts` | نطاقات OAuth |
| `Social:YouTube:ClientId` و`ClientSecret` و`RedirectUri` | فارغ | عميل Google OAuth للمنصة |
| `Social:YouTube:ApiProjectAudited` | `false` | اجعله `true` فقط بعد ان تؤكد Google التدقيق. وهو `false` تحذر الصفحات من ان الرفع يبقى خاصا |
| `Social:YouTube:SourceHosts` | فارغ | المضيفات التي يقرا منها ملف الفيديو. فارغ: مضيفا `SiteBaseUrl` و`ApiBaseUrl` |
| `Social:X:ClientId` و`ClientSecret` و`RedirectUri` | فارغ | تطبيق X للمنصة |
| `Social:X:MonthlySpendCapUsd` | `0` | `0` تعني ان النشر والقراءة **محجوبان** وليس بلا حد. و`CostPerPostUsd` `0.01` و`CostPerReadUsd` `0.005` قيم للتمثيل: ضعها من قائمة اسعار X. العد تقدير وليس فاتورة X |
| `Social:Instagram:RedirectUri` | فارغ | صفحة العميل `/social/oauth/instagram` (تطبيق Meta نفسه لـ Facebook) |
| `Social:Instagram:AppReviewed` | `false` | الى ان تصبح `true` تقول صفحة الحسابات ان من لهم دور في تطبيق Meta فقط يستطيعون الربط والنشر |
| `Social:Instagram:ImageHosts` | فارغ | المضيفات التي قد تاتي منها الصورة (تجلبها Meta). فارغ: مضيفا الموقع والواجهة |
| `Social:LinkedIn:ClientId` و`ClientSecret` و`RedirectUri` | فارغ | تطبيق LinkedIn للمنصة؛ و`CommunityManagementApproved` `false` يظهر تحذيرا |
| `Social:TikTok:ClientId` و`ClientSecret` و`RedirectUri` | فارغ | تطبيق TikTok للمنصة؛ و`Audited` `false` يرسل كل منشور خاصا |
| `Social:OwnApps:Enabled` | `true` | يسمح للمستاجرين بتسجيل تطبيقهم الخاص |
| `Social:LegalEntity:Source` | `organization` | `organization` او `stub` للاختبار والتطوير (`StubComplete` `true`) |
| `Social:Utm:Enabled` و`Medium` و`Campaign` | `true` و`social` و`newsroom` | وسوم UTM على رابط القصة؛ `utm_source` هو الشبكة. الوسم الموجود في الرابط يبقى |
| `Social:Approval:Definition` | `social-post-approval` | تعريف سير عمل Elsa الذي يسال المعتمدين |
| `Social:Scheduler:Enabled` و`PollSeconds` و`LeaseSeconds` و`BatchSize` | `true` و`30` و`120` و`10` | هل ترسل هذه النسخة المنشورات المجدولة؛ فترة الاستطلاع؛ العقد؛ منشورات لكل مستاجر في الدورة |
| `Social:Scheduler:MaxAttempts` و`RetryMinutes` | `3` و`5` | محاولات المنشور المجدول، والانتظار قبل التالية (مضروبا في رقم المحاولة) |
| `Social:Stats:PollSeconds` و`MaxAgeDays` و`CommentRetentionDays` | `60` و`90` و`180` | فترة استطلاع الارقام، ومدة قراءة المنشور، ومدة حفظ التعليقات (`0` يحفظها دائما) |
| `Social:Stats:PublishSnapshots` | `false` | اعلان كل قراءة كحدث `social.metrics-snapshot.v1` (مجاميع فقط) |
| `Social:Legal:BaseUrl` و`ProcessorEnabled` و`ProcessorSeconds` و`ProcessorBatch` و`WebhookToleranceSeconds` | انظر [الصفحات القانونية](/ar/modules/social/legal/) | العنوان العام للصفحات القانونية، ومعالج الحذف، وتسامح وقت TikTok (`300`) |
| `Social:MaxPageSize` | `100` | اكبر صفحة في القوائم |

## بوابة الكيان القانوني

ربط الحساب مشروط بالكيان القانوني للمستاجر لان مراجعة تطبيق Meta تحتاجه. تقراه Social من Module.Organization عبر عقده
المنشور، باسم المستدعي ومع المستاجر.

- قناة **Telegram** لا تحتاج حقلا ناقصا: الاسم القانوني واسم العرض ورقم التسجيل ورمز البلد والعنوان والنطاقات والشخص
  المسؤول وبريد التواصل. عناوين صفحات الخصوصية والشروط وحذف البيانات غير مطلوبة لان الوحدة تستضيفها بنفسها.
- **Facebook** (الربط وبدء OAuth والاتمام) يحتاج ايضا **موقعا**: رئيس وحدة التطوير في المنظمة المالكة، يقرا من Organization
  ولا يكتب في Social ابدا.
- بلا سجل، او Organization غير مثبتة: كل شيء ناقص. وOrganization لا تجيب: تبقى البوابة مغلقة بحقل ناقص واحد هو `Organization`.
- **التطبيق الخاص** للمستاجر لا تنطبق عليه بوابة الموقع وصندوق البريد لتطبيقات المنصة، بل الفحص العادي للبيانات القانونية فقط.

صندوق البريد الذي يكتب اليه مراجعو Meta وGoogle يضبط في صفحة **الاعدادات** في هذه الوحدة (بريد مفحوص، ويسجل كـ
`settings.changed`)، وهو مطلوب قبل ان يبدأ تسجيل الدخول الى Facebook. حدث المضيف قبل وحدة Organization كما مع اي وحدة تقرا منها.

## ربط شبكة

كل مسارات `POST` تحتاج `social.accounts.manage` وتبدأ من صفحة **الحسابات**.

| الشبكة | المسارات | ما يخزن |
| --- | --- | --- |
| Telegram | `POST /accounts/telegram` (رمز البوت ومعرف القناة) | الرمز في الخزنة. يجب ان يكون البوت مشرفا يحق له النشر |
| Facebook | `/accounts/facebook/start` و`/complete` و`/page` | رمز صفحة. OAuth مع state وPKCE؛ ومن له صفحات عدة يختار واحدة |
| Instagram | `/accounts/instagram/start` و`/complete` و`/select` | رمز الصفحة المرتبطة؛ والهدف حساب Instagram |
| YouTube | `/accounts/youtube/start` و`/complete` | رمز التحديث للقناة |
| X | `/accounts/x/start` و`/complete` | رمز التحديث. يبدله X في كل استعمال ويموت القديم، فكل استدعاء يعمل تحت عقد على صف الحساب ويحفظ الرمز الجديد |
| LinkedIn | `/accounts/linkedin/start` و`/complete` و`/select` | رمز تحديث العضو؛ والهدف صفحة يديرها العضو |
| TikTok | `/accounts/tiktok/start` و`/complete` | رمز التحديث |

الرموز تعيش في الخزنة فقط ولا تعاد ولا تسجل. و`start?ownApp=true` يربط عبر تطبيق المستاجر الخاص.

### تطبيقك الخاص

يسجل المستاجر معرف عميل وسرا خاصين به لـ YouTube او X او LinkedIn او TikTok (`PUT /apps/{network}`؛ السر للكتابة فقط: لا يعاد
ولا يسجل ولا يدقق). و`GET /apps` يظهر معرف العميل فقط. يتذكر الحساب انه ربط عبر ذلك التطبيق، وكل استدعاء لاحق له يستخدم
تطبيق المستاجر. لا يغير معرف العميل ولا يحذف التطبيق ما دامت حسابات مربوطة به. المستاجر مسؤول عن مراجعة تطبيقه وشروط
الشبكة، ويضيف صفحات الرجوع لهذه المنصة كعناوين اعادة توجيه. Facebook وInstagram غير موصولين بهذه الميزة.

## ما يبقى غير مؤكد

- نقاط نهاية كل شبكة ونطاقاتها وحدودها وتكاليف حصصها وقواعد مراجعتها (يسردها README لكل شبكة).
- ان YouTube يبقي رفع المشروع غير المدقق خاصا، وماذا يعلن عندئذ.
- قاعدة عد X بـ 280 وحدة، وسعر X وما يحاسب عليه عند استدعاء فاشل.
- نقطة سحب LinkedIn (معروفة من جواب مجتمع) وهل يعطي التطبيق رمز تحديث.
- قواعد بيانات حقيقية للترحيلات، وناقل احداث حقيقي يوصل الى المعالج، ونسختان على قاعدة واحدة.
- المنشور الذي تركه انهيار في حالة `Posting` لا يعاد تلقائيا: يتحقق شخص من الشبكة اولا.
- التعليقات بيانات شخصية لاطراف ثالثة. هل حفظها قانوني للمشغل يحتاج قرارا من الجهة القانونية لدى المشغل.
