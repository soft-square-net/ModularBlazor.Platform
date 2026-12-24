---
title: إضافة محرر النصوص المنسقة
description: "محرر MudTail المبني على ProseMirror كإضافة تحمل عند الحاجة: المستويات، وخانة الصور، والنماذج العادية، وBlazor."
sidebar:
  order: 18
---

في MudTail محرر مرئي واحد هو `MudRichText`، مبني على ProseMirror (المجلد `src/MudTail/src/richtext/`). وتغلف إضافة
`richtext` المحرر نفسه: ملف واحد يضم ProseMirror وأنماطه، ولا ينزل إلا عندما تحمله صفحة. ويكتب HTML نظيفا: وسومه
الخاصة فقط، وعناوين آمنة، دون أنماط أو أصناف.

## أيها تستخدم

| أين أنت | استخدم |
| --- | --- |
| صفحة Blazor | `MudTailRichText` (من ModularBlazor.Abstractions). لا حاجة إلى الإضافة |
| JavaScript مع مجمع، وMudTail Lite | `MudRichText` من `mudtail/lite/richtext` مع حزمة أنماط `richtext` |
| ترميز من الخادم، أو JavaScript عادية، أو تحتاج إلى الصور | إضافة `richtext` |

لا تجمع الإضافة مع `create('richText')` أو `MudTailRichText` في صفحة واحدة: سينزل ProseMirror مرتين.

## استخدام الإضافة

```js
import { use, createComponent } from 'mudtail';

const { default: richtext } = await import('mudtail/richtext');   // ProseMirror arrives here
use(richtext);
const editor = createComponent('rich-text', document.querySelector('#body'), {
  value: savedHtml, level: 'full', ariaLabel: 'Story body',
}, { change: (html) => preview(html) });
```

الملف المبني هو `dist/mudtail.richtext.js` (`npm run build:richtext`)، ويمكن لـ `loadPlugin` تحميله بعنوانه.

### داخل نموذج

يحول السلوك مربع النص إلى المحرر ويكتب HTML فيه من جديد، فيرسله النموذج العادي. ودون JavaScript يبقى مربع النص.
ويتطلب `autoInit()`.

```html
<div data-mud="richtext" data-level="full">
  <textarea name="body" aria-label="Summary"></textarea>
</div>
```

ودون مربع نص تكون HTML العنصر نفسه هي القيمة. الأحداث هي `richtext:change` و`richtext:ready` و`richtext:pickimage`،
ويحصل العنصر على المقبض باسم `el.mudRichText`. وخيارات `data-*` هي `level` و`placeholder` و`aria-label` و`dir`
و`min-height` و`max-height` و`readonly` و`images` و`image-picker`.

## المستويات

| `level` | الشريط والمفاتيح | الوسوم المكتوبة |
| --- | --- | --- |
| `basic` | غليظ ومائل وتسطير (Ctrl+U) وأسطر جديدة (Shift+Enter) | `p br strong em u` |
| `full` (الافتراضي) | وأيضا رابط (Ctrl+K) وعناوين H2 إلى H4 وقوائم واقتباس | وأيضا `a[href] h2 h3 h4 ul ol li blockquote` |
| `none` | للقراءة فقط | لا شيء |

- في `basic` تبقى العناوين والقوائم والاقتباسات والروابط الموجودة في القيمة، ويرفض أي تغيير يمسها.
- كل ما هو خارج المجموعة (span وأنماط وسكربتات) يحذف ويبقى نصه. ولا يحتفظ الرابط إلا بـ `href` آمن (`http` أو
  `https` أو `mailto` أو مسار في الموقع أو جزء من الصفحة).
- المستوى يساعد الكاتب فقط. **ومنقي الخادم هو حد الأمان.**

## الصور

معطلة افتراضيا. تضيف `images: true` العنصر `<img src alt>` (`http` أو `https` أو مسار في الموقع)، ويسأل عنه في
نموذج صغير. ومع `imagePicker: true` يطلق المحرر `pickimage` بدلا من ذلك، وتجيب مكتبة الوسائط لديك:

```js
const editor = createComponent('rich-text', host, { images: true, imagePicker: true }, {
  pickimage: ({ requestId }) => openMediaLibrary().then((m) =>
    editor.completePick(requestId, m && { url: m.url, alt: m.alt })),
});
```

منقي الخادم في Content يحذف الصور، فلا تفعل هذا إلا لقيم يخزنها ما يبقيها.

## روابط الكلمات المفتاحية

زر (Ctrl+Shift+K، في المستوى `full`) يربط الكلمات المحددة بصفحة كلمة مفتاحية. المحرر يسأل فقط: يطلق `pickkeyword`
بالكلمات المحددة، ويعرض المضيف بحث الكلمات المفتاحية، ثم يصنع `completePick` الرابط. و`null` لا يغير شيئا. وإن لم تحدد
كلمات كتب `text` رابطا.

```js
const editor = createComponent('rich-text', host, { keywordPicker: true }, {
  pickkeyword: ({ requestId, text }) => searchKeywords(text).then((k) =>
    editor.completePick(requestId, k && { url: k.url, text: k.name })),
});
```

وفي Blazor يفعل `MudTailRichText` ذلك بنفسه. يفتح النافذة التي تقدم `picker:keyword` (نافذة وحدة Keywords) والكلمات في
بحثها (`PickerParameters.Search`)، ويربط بـ `/tags/{id}` (`KeywordLinks.PathOf`). يبقى المعرف كما هو إذا تغير اسم الكلمة
المفتاحية، وتضيف Module.Site مجلد اللغة وتنتقل إلى العنوان الحالي للكلمة. ولا يظهر الزر إذا لم تقدم أي وحدة هذه النافذة
للمستخدم (وحدة Keywords غير مثبتة، أو ليس لديه `keywords.read`)، ولا دون المستوى `full`، ولا مع `KeywordLinks="false"`.

## الخيارات والتوابع والأحداث

| الخيارات | المعنى |
| --- | --- |
| `value` و`level` | HTML وما يسمح بتغييره |
| `ariaLabel` و`placeholder` و`dir` | `dir` هي `ltr` أو `rtl` أو `auto` (الافتراضي؛ كل كتلة تأخذ اتجاهها) |
| `minHeight` و`maxHeight` و`debounce` و`readOnly` | أطوال CSS، والمللي ثانية قبل `change` (الافتراضي 300) |
| `images` و`imagePicker` | خانة الصور |
| `keywordPicker` | زر رابط الكلمة المفتاحية |

- **التوابع:** `getValue` و`setValue` و`setLevel` و`setReadOnly` و`insertImage` و`completePick` و`flush` (ترسل
  التغيير المعلق فورا) و`focus` و`dispose`.
- **الأحداث:** `ready` و`change` (نص HTML) و`pickimage` و`pickkeyword`.
- **`getPlugin('richtext')`:** `create` و`sanitize(html, { images })` (تحتاج إلى DOM) و`levels` و`normalizeHref`
  و`isSafeHref` و`normalizeSrc` و`isSafeSrc`.
- **لوحة المفاتيح:** Alt+F10 ينقل إلى الشريط، وCtrl+K وCtrl+Shift+K للرابط ورابط الكلمة المفتاحية، وCtrl+Alt+2/3/4 للعناوين، وCtrl+Shift+8 و7 للقوائم. وتتبع النصوص لغة
  الصفحة (العربية والإنجليزية).

## Blazor

المكون المدمج لا يحتاج إلى شيء إضافي:

```razor
<MudTailRichText @bind-Value="post.Body" Level="@rights.RichText" AriaLabel="Body" Placeholder="Write…" />
```

قيمة `Level` هي `basic` أو `full` (الافتراضي) أو `none`، وأي قيمة أخرى تعني القراءة فقط. ودون وقت تشغيل MudTail
يعرض مربع نص فيه HTML. وليس في المكون خيار للصور. وللصور حمل ملف الإضافة بنفسك (اخدمه من `wwwroot` لديك:
`UI.MudTail` لا يشحنه)، ثم استدع `create("rich-text", …)` وعالج `pickimage` في `OnMudEvent`.

## الحدود

- لم تجرب الإضافة في تطبيق Blazor يعمل، ولا تحمل ملفها أي حزمة NuGet.
- محرر الجداول والألوان والخطوط ليست ضمن مجموعة الوسوم.

صفحة العرض هي **Components ▸ Plugins ▸ Rich text editor** (نفذ `npm run dev` في `src/MudTail`).
