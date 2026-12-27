---
title: عارض مخططات JSON
description: "اعرض JSON كشجرة قابلة للبحث وكمخطط تفاعلي بخطوط منحنية وتكبير وتحريك وخريطة مصغرة، مع تصدير إلى SVG أو PNG. إضافة في MudTail."
sidebar:
  order: 24
---

إضافة `json-diagram` (المجلد `src/MudTail/src/json-diagram/`) تأخذ JSON نصاً أو قيمة وتعرضه بطريقتين: **شجرة**
قابلة للطي، و**مخطط** من بطاقات تربطها خطوط منحنية. وتتشاركان التحديد والبحث. البحث يوحّد الإملاء العربي
(التشكيل والتطويل وصور الألف والأرقام العربية الهندية). النصوص بالعربية والإنجليزية، وكل العارض يعمل من اليمين إلى
اليسار. لا تعتمد الإضافة على مكتبات وقت التشغيل ولا تستورد Monaco.

:::note
الإضافة بجافاسكربت فقط. لا يوجد لها مكون Blazor بعد.
:::

## JavaScript

```js
import { use, createComponent } from 'mudtail';
import jsonDiagram from 'mudtail/json-diagram';   // أو loadPlugin('./mudtail.json-diagram.js')

use(jsonDiagram);
const viewer = createComponent('json-diagram', host, { text: '{"name":"أحمد","tags":[1,2]}', view: 'graph' },
  (name, payload) => console.log(name, payload));

viewer.search('احمد');          // يجد "أحمد"
viewer.select('$.tags[1]');
await viewer.saveAs('png');     // ينزّل diagram.png
```

| الخيار | المعنى |
| --- | --- |
| `text` و`data` | المستند نص JSON أو قيمة |
| `view` | `'tree'` (الافتراضي) أو `'graph'` |
| `expandDepth` | عدد المستويات المفتوحة أولاً (2) |
| `maxBytes` و`maxDepth` و`maxNodes` | الحدود: 5 ميغابايت، 200 مستوى، 200 000 عقدة |
| `maxRows` و`maxGraphNodes` | عدد الأعضاء التي تسردها بطاقة المخطط قبل «N أخرى» (40)، وحد البطاقات (20 000) |
| `repair` | `true`: يُعاد تحليل النص غير الصالح بعد إصلاح الأخطاء المعتادة (انظر أدناه) |
| `fileName` و`direction` و`height` و`label` | اسم الصور المحفوظة، و`'rtl'`/`'ltr'`، والحجم، والاسم المتاح لقارئات الشاشة |

- **الدوال:** `setData` و`setView` و`getView` و`fit` و`zoom(factor)` و`expandAll` و`collapseAll` و`expandToDepth`
  و`expandTo(path)` و`select(path)` و`search(text)` و`nextMatch` و`previousMatch` و`getPath` و`copyPath` و`copySubtree`
  و`getSubtree(path)` و`getStats` و`locate(path)` و`getText` و`exportSvg()` و`exportPng(scale)` و`saveAs('svg' | 'png')`
  و`dispose`.
- **الأحداث:** `ready` و`select` و`toggle` و`search` و`view` و`copy` و`export` و`repair` و`error` و`limit`.
- المسارات بنمط JSONPath (`$.items[3].name`) وتُقرأ دائماً من اليسار إلى اليمين، حتى بجانب النص العربي.
- المستندات الكبيرة: ترسم الشجرة الصفوف الظاهرة فقط، ويرسم المخطط البطاقات داخل العرض فقط ويتوقف عند حد البطاقات
  برسالة (حدث `limit`) لتستعمل الشجرة أو البحث.
- JSON غير صالح أو كبير جداً يُطلق `error` أو `limit` ويعرض رسالة و**يُبقي آخر مستند سليم**.

## التصدير

`exportSvg()` يعيد SVG مستقلاً لكل البطاقات المفتوحة (لا الظاهرة فقط). الألوان تتبع السمة الحالية، والنص يبقى قابلاً
للتحديد، ويُعكس في اتجاه اليمين إلى اليسار. و`exportPng(scale)` يعيد Blob؛ والصورة التي تتجاوز 16 384 بكسلاً في أحد
الجانبين أو 100 مليون بكسل تُرفض برسالة وحدث `limit` (`limit: 'export'`). الخطوط غير مضمّنة، فقد يستعمل PNG خط النظام.

## بجانب محرر

`locate(path)` يعطي موضع العقدة في النص الأصلي ليحددها المضيف في محرره:

```js
const range = viewer.locate('$.tags[1]');   // { start, end, line, column, endLine, endColumn } أو null
```

يعيد `null` إذا مُرّرت البيانات قيمةً لا نصاً. والعرض التجريبي (`demo/json-diagram.html`) عرض مقسوم: محرر `MudMonaco`
يغذي العارض بعد مهلة قصيرة، وتحديد عقدة يحدد نصها في المحرر.

و`repairJson(text)` (مُصدَّرة أيضاً) تصلح التعليقات والفواصل الزائدة والاقتباس المفرد أو المنحني والمفاتيح بلا اقتباس
و`True`/`None`/`undefined` و`+1` و`.5` وعلامة BOM ومفتاحاً بلا قيمة وقوساً ناقصاً في النهاية. هي تعيد كتابة النص فقط،
ثم يُحلَّل الناتج كالمعتاد. ولا تستطيع تخمين فاصلة ناقصة أو قيمة خاطئة، فراجع ما أنتجته.

## الحدود

- يجري التحليل على الخيط الرئيسي.
- تغيير النص يعيد بناء العرض (تُفقد حالة الطي والتكبير).
- البحث يبرز الصف لا الحروف. وأسباب أخطاء المحلل بالإنجليزية.
- قرص اللمس مكتوب لكنه لم يُجرَّب على شاشة لمس حقيقية. وقارئات الشاشة وFirefox وSafari لم تُفحص. المخطط صورة
  واحدة للتقنيات المساعدة، والشجرة هي مخططه النصي.
