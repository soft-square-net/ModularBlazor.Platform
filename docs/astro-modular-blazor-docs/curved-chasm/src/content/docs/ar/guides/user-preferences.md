---
title: تفضيلات المستخدم
description: تحفظ IUserPreferences إعدادات كل مستخدم الخاصة (وضع نموذج، عرض لوحة، ترتيب قائمة) على الخادم لكل مستأجر، فتتبعه إلى كل جهاز.
sidebar:
  order: 13
---

بعض الاختيارات تخص الشخص لا المستأجر: وضع النموذج الذي اختاره المحرر آخر مرة لحقل ما، والعرض الذي يفضله للوحة،
وطريقة ترتيبه لقائمة. تحفظها `IUserPreferences` على الخادم، فتتبع المستخدم من حاسوب المكتب إلى حاسوبه المحمول أو هاتفه.

```csharp
@inject IUserPreferences Preferences

var mode = await Preferences.GetAsync<string>(UserPreferenceKeys.DynamicFields, UserPreferenceKeys.FormMode(field.Key))
           ?? field.DefaultMode;
...
await Preferences.SetAsync(UserPreferenceKeys.DynamicFields, UserPreferenceKeys.FormMode(field.Key), "compact");
```

التفضيل قيمة JSON يحددها **اسم وحدة** و**مفتاح**. وتكتب الوثائق الزوج بالشكل `{module}:{key}`، مثل
`dynamicfields:form-mode:article.body`.

| | القاعدة |
|---|---|
| الوحدة | حروف لاتينية صغيرة وأرقام و`.` و`-`؛ 64 حرفا على الأكثر (`dynamicfields`، `module.storage`) |
| المفتاح | حروف وأرقام و`.` و`_` و`:` و`/` و`-`؛ يبدأ بحرف أو رقم؛ 200 حرف على الأكثر |
| القيمة | أي JSON، بحد أقصى **16 كيلوبايت** |
| العدد | **500** قيمة على الأكثر لكل مستخدم في كل مستأجر |

تجمع `UserPreferenceLimits` هذه القواعد؛ يتحقق منها العميل قبل إرسال أي شيء، ثم يتحقق منها الخادم مرة أخرى.

## الواجهة

| العضو | ما يفعله |
|---|---|
| `GetAsync(module, key)` | القيمة بوصفها `JsonElement`، أو null إن لم تُضبط. وتقرؤها `GetAsync<T>` بنوعك أنت (تسمية JSON للويب)؛ والقيمة ذات الشكل المختلف تُقرأ كأنها غير مضبوطة. |
| `GetAllAsync(module)` | كل قيم الوحدة، حسب المفتاح. |
| `SetAsync(module, key, value)` | تضبطها؛ وتحذفها `null` (أو `RemoveAsync`). تظهر القيمة الجديدة فورا ويُطلق `Changed`، وتكتمل المهمة حين يحفظها الخادم. |
| `TrySetAsync(module, key, value)` | مثل `SetAsync`، لكنها تعيد `PreferenceWriteResult` بدل رمي استثناء (منذ preview.39). |
| `Changed` | تغيرت قيمة في هذه الجلسة (`Key` يكون null حين يعاد تحميل وحدة كاملة، بعد دخول مستخدم آخر أو تغيير من جهاز آخر). |

ترمي `SetAsync` الاستثناء `UserPreferenceException` حين يرفض الخادم القيمة (`Status` 409: قيم كثيرة؛ 403: أثناء التصرف
باسم عضو آخر؛ 413: قيمة كبيرة) أو حين يتعذر الوصول إليه. وتبقى القيمة مضبوطة طوال الجلسة في الحالتين، فلا يرتد وضع
النموذج. التقط الاستثناء إن أردت إخبار المستخدم؛ ويمكن لمعظم المستدعين تجاهله.

### معرفة هل حفظت القيمة

استعمل `TrySetAsync` (أو `TrySetAsync<T>`) حين كانت الواجهة ستقول «تم الحفظ»، مثلا أثناء
[التصرف باسم عضو آخر](/ar/backend/impersonation/):

```csharp
var result = await Preferences.TrySetAsync(UserPreferenceKeys.DynamicFields, UserPreferenceKeys.FormMode(field.Key), "compact");
if (result.Refused) { /* do not say "saved"; result.Status says why */ }
```

| `Status` | المعنى |
|---|---|
| `Saved` | حفظها الخادم (`Persisted` صحيحة) |
| `MemoryOnly` | لم يسجل الدخول، أو لا وحدة تفضيلات على الخادم: تبقى لهذه الجلسة فقط. وليس هذا رفضا |
| `ActingAsAnotherMember` | 403 |
| `TooMany` | 409 |
| `TooLarge` | 413 |
| `NotKept` | تعذر الوصول إلى الخادم، أو أجاب بخطأ آخر |

في تطبيق المضيف، القيمة التي **يرفضها** الخادم تسحب من نسخة الذاكرة (ما لم يضبط المفتاح شيء آخر في الأثناء) ويطلق
`Changed` بالقيمة القائمة. أما إن تعذر الوصول إلى الخادم فتبقى القيمة مضبوطة. ولم يتغير سلوك `SetAsync`. وما زال اسم
الوحدة أو المفتاح أو القيمة غير الصالحة يرمي `ArgumentException`. وتحصل التطبيقات الأخرى لـ`IUserPreferences` على
`TrySetAsync` افتراضية تشغل `SetAsync` وتحول الاستثناء إلى نتيجة.

## قواعد للوحدات

- **التفضيل راحة لا حق.** يجب أن تعمل الواجهة دون أي تفضيل، ولا يجوز الاعتماد على تفضيل في منح صلاحية.
- استعمل اسم وحدتك اسمًا للوحدة (`dynamicfields`، `module.storage`). وانشر مفاتيحك ثوابت، مثل
  `UserPreferenceKeys.FormMode`، لتتفق عليها الوحدات الأخرى والوثائق.
- اجعل القيم صغيرة: اسم وضع، أو عرض، أو بضعة معرفات. لا مستندات ولا ذاكرات مؤقتة.
- احفظ ما اختاره المستخدم، لا ما حسبته منه.

## كيف تُحفظ

تحفظ الوحدة الأساسية **preferences** في WebApi (`api/preferences`) القيم في جدول واحد لكل مستأجر
(`preferences.user_preferences`)، مفتاحه مُصدر الرمز ومعرّف صاحبه (بتجزئة SHA-256) واسم الوحدة والمفتاح.

| المسار | الجواب |
|---|---|
| `GET /api/preferences/{module}` | `{ module, values: { key: value } }` |
| `GET /api/preferences/{module}/{key}` | القيمة؛ 404 إن لم تُضبط |
| `PUT /api/preferences/{module}/{key}` | الجسم = قيمة JSON؛ 204، أو 400 أو 409 أو 413 بوصفها مشكلات |
| `DELETE /api/preferences/{module}/{key}` | 204 |

لا يأخذ أي مسار مستخدما: المالك هو المستدعي دائما، ولا يوجد مسار للمشرف، لذلك **لا يستطيع أحد قراءة قيم مستخدم آخر**.
وأثناء التصرف باسم عضو آخر، تعرض القراءة قيم ذلك العضو وتُرفض الكتابة (403): لا يجوز لمن يتصرف باسم غيره أن يغير
إعداداته.

يجلب تطبيق مضيف Blazor قيم الوحدة مرة واحدة، عند أول استعمال، ويقدمها من الذاكرة. ويجلبها مجددا بعد خمس دقائق (ربما
غيرها جهاز آخر) وكلما تغير المستخدم أو المستأجر. وعند الخروج، أو حين لا تحوي WebApi وحدة التفضيلات، تبقى القيم في
الذاكرة طوال الجلسة فقط.

## الاختبار

تطبق `InMemoryUserPreferences` الحدود نفسها دون خادم:

```csharp
var preferences = new InMemoryUserPreferences();
services.AddSingleton<IUserPreferences>(preferences);
```
