---
title: واجهة RESO Web API في Real Estate
description: "مجموعة فرعية للقراءة فقط من RESO Web API (OData v4) تحت /api/realestate/reso: الموارد وخيارات الاستعلام والحدود والدفعات وتسجيل دخول الشريك."
sidebar:
  label: واجهة RESO
  order: 6
---

تتيح **مجموعة فرعية للقراءة فقط** من RESO Web API (OData v4) لبوابة او نظام اخر سحب العقارات في السوق باسماء Data Dictionary. هي **متوافقة مع** RESO
(Data Dictionary 2.1 في الحقول المذكورة) و**غير معتمدة**، و**لم تجرب بادوات اختبار RESO ولا مع شريك حقيقي**. واستعلامات Member وOffice وOpenHouse لم تشغل الا
على مستودعات بديلة.

| العنوان (تحت `/api/realestate/reso`) | ما هو |
| --- | --- |
| `/` و`/$metadata` | وثيقة الخدمة وCSDL (`Property` بالمفتاح `ListingKey` و`Media`) |
| `/Property` و`/Property('{ListingKey}')` | عقارات السوق؛ حجم الصفحة 100 افتراضيا (مع `@odata.nextLink`) و200 اقصى؛ 404 للمسودة والمباع والمجهول |
| `/Lookup` | التعدادات الثابتة (`StandardStatus` و`X_Purpose` و`LivingAreaUnits` و`MediaCategory`)؛ `$filter=LookupName eq '...'` و`$top` و`$skip` و`$count` فقط |
| `/Member` و`/Office` (و`Member('key')` و`Office('key')`) | الوكلاء الموافقون على الظهور فقط، بالاسم والوكالة؛ `$top` و`$skip` و`$count` فقط |
| `/OpenHouse` (وبالمفتاح) | زيارات مفتوحة لم تنته لعقارات السوق؛ التوقيت UTC |
| `POST /$batch` | حتى 10 طلبات GET في استدعاء واحد بتنسيق OData JSON batch |

**حقول Property:** `ListingKey` و`StandardStatus` (Active وComing Soon) و`ListPrice` و`OriginalListPrice` و`PropertyType` و`PropertySubType` و`BedroomsTotal` و
`BathroomsTotalInteger` و`LivingArea` (مع `LivingAreaUnits` = Square Meters) و`YearBuilt` و`Furnished` و`Country` و`StateOrProvince` و`City` و`UnparsedAddress` و
`Latitude` و`Longitude` و`PublicRemarks` و`OnMarketDate` و`ModificationTimestamp`، اضافة الى `X_Purpose` و`X_Currency` الخاصين بالوحدة، و`ListAgentKey` و`ListOfficeKey`
اللذين يملآن ما دام الوكيل مدرجا فقط. لا يبلغ المالك ولا بيانات اتصال الوكيل ولا الاستفسارات ولا تاريخ السعر ولا الوحدات.

## خيارات الاستعلام

- `$filter` بـ `eq ne gt ge lt le` و`and or not` والاقواس و`contains startswith endswith` و`null`؛ حتى 2000 حرف و200 رمز و20 عمقا. يحلل الى تعبير على
  الحقول المسرودة وقيم المستدعي معاملات قاعدة بيانات.
- `$orderby` (حتى 5 اجزاء، تنتهي بالمعرف فلا تكرر صفحة صفا)، و`$select` (المفتاح موجود دائما)، و`$top` (من 0 الى 200)، و`$skip` (حتى 100000)،
  و`$count=true`، و`$expand=Media` (صور ومخططات وكتيبات وجولات بالعنوان العام فقط).
- كل ما سوى ذلك (حقل مجهول او `$search` او `$apply` او دالة غير مسرودة او قيمة سيئة) يعطي 400 بجسم خطا OData.
- يمكن ترشيح `ListAgentKey` و`ListOfficeKey` بـ `eq` او `ne` ومفتاح بين علامتي اقتباس (حتى 5 في المرشح). مفتاح لم يدرجه احد لا يطابق عقارا.
- يعمل النسخ المتماثل بـ `$filter=ModificationTimestamp gt ...&$orderby=ModificationTimestamp` على SQL Server وPostgreSQL وOracle. لا يستطيع SQLite الترتيب بتاريخ
  بازاحة فلا يصلح لذلك (الاختبارات وحدها تعمل عليه).
- الدفعة: GET فقط، وعناوين نسبية لجذر الخدمة فقط، ولا دفعة داخل دفعة، وجسم 64 كيلوبايت على الاكثر، وكل طلب يحسب من الحصة. تنسيق multipart غير مدعوم.

`MemberKey` مفتاح قائم بذاته وليس معرف المستخدم. و`OfficeKey` معرف وحدة Organization (32 رقما). الهاتف والبريد وكل ما عن الشخص ليس في المغذي. لم يقس العد مع
`$filter` على مستاجرين كبار جدا.

## حد المعدل وتسجيل دخول الشريك

يحق لكل عنوان عميل `RealEstate:ResoRequestsPerMinute` طلبا في الدقيقة (الافتراضي 120، والصفر يعطل الحد)؛ وبعده الجواب 429 مع `Retry-After`. النافذة دقيقة ثابتة
في ذاكرة العملية، فمع عدة نسخ تحسب كل نسخة وحدها، ووراء بوابة يجب ان يقرا المضيف عنوان العميل المعاد توجيهه.

المغذي مجهول افتراضيا. المستاجر الذي يريد ان يعرف من يقرؤه يضبط `RealEstate:ResoRequireSignIn` على `true`. حينها يحتاج كل مسار RESO مستدعيا مسجلا يملك
`realestate.reso`: المجهول 401 مع `WWW-Authenticate: Bearer`، ومن لا يملك الحق 403، وتحسب الحصة لكل مستدعي. لادخال شريك:

1. سجل عميل خدمة للشريك في خدمة الهوية بسر خاص به يسلم سرا ولا يخزن في مستودع ولا في اعداد وحدة.
2. امنح معرف العميل `realestate.reso` على مستوى المستاجر (`POST /api/identity/grants`، و`userId` = معرف العميل).
3. يطلب الشريك رمزا من نقطة الرموز (`grant_type=client_credentials`، النطاق `api`) ويرسله Bearer. رمز client-credentials بلا مطالبة مستاجر، فيسمي الشريك المستاجر بـ
   `X-Tenant` او بمضيف المستاجر.

سحب المنحة ينهي الوصول سريعا (الحقوق تخزن مؤقتا لفترة قصيرة). اختبر هذا المسار برموز موقعة حقيقية عبر الاعداد نفسه مع فحص حقوق بديل، و**لم يشغل** على مضيف حي مع
خدمة الهوية الحقيقية.
