---
title: العرض ثلاثي الأبعاد والواقع الافتراضي والمعزز (XR)
description: "إضافة XR في MudTail: مشغل مشاهد، ومصمم، ومخططات طوابق، واستيراد DXF وPDF وRoomPlan، وغرف من صور 360 درجة، وقياس بالواقع المعزز."
sidebar:
  order: 19
---

في إضافة `xr` (المجلد `src/MudTail/src/xr/`) مكونان: `xr-player` يعرض مشهدا، و`xr-designer` يصنع المشاهد ويصدرها
صفحة HTML واحدة. وتستخدم Three.js مجزأة في ملفات تحمل عندما يقترب المشغل من الشاشة.

:::caution[لم تختبر على أجهزة حقيقية]
لم تعمل WebXR (جلسات الواقع الافتراضي، ووحدات التحكم، والانتقال، ووضع الأشياء والقياس بالواقع المعزز) **على نظارة
أو هاتف قط**؛ واختبرت مسارات الواقع المعزز بجلسة بديلة. ولم يختبر كذلك اللمس على أجهزة حقيقية، ولا أذرع الألعاب،
ولا Safari وFirefox، ولم تحمل الإضافة من تطبيق Blazor. انظر [ما لم يختبر](#ما-لم-يختبر).
:::

## المشغل والمصمم

| الاستيراد | الملف المبني (`npm run build:xr`) | المحتوى |
| --- | --- | --- |
| `mudtail/xr/player` | `mudtail.xr.player.js` | المشغل وحده، للصفحات العامة |
| `mudtail/xr` | `mudtail.xr.js` | المشغل والمصمم |

و`mudtail.xr.embed.js` هو المشغل المستقل الذي يكتبه **Export player** داخل صفحته. ثبت نسخة واحدة في الصفحة.

```js
import { use, createComponent } from 'mudtail';
import xr from 'mudtail/xr';

use(xr);
createComponent('xr-player', host, { sceneSrc: '/scenes/hall.json' });
const designer = createComponent('xr-designer', other, {}, { save: ({ json }) => store(json) });
```

ويعمل الترميز أيضا مع `autoInit()`: `<div data-mud="xr" data-scene-src="/scenes/hall.json"></div>`.

يعرض المشغل نماذج glTF/GLB وOBJ وSTL، والصور، وبانوراما 360 درجة، والنص، ولوحات HTML منقاة، ونقاط التفاعل،
والروابط بين المشاهد، مع أوضاع الدوران حول المشهد والمشي والطيران والنظر.

- **خيارات المشغل:** `scene` أو `sceneSrc`، و`sceneId`، و`controls` و`xr` و`openLinks` و`lazy` (كلها `true`).
- **توابع المشغل:** `gotoScene` و`setMode` و`resetView` و`setLevel` و`activate` و`load` و`getScene` و`enterVR`
  و`enterAR` و`exitXR` و`dispose`. **الأحداث:** `ready` و`scenechange` و`activate` و`link` و`xr` و`error`.
- **خيارات المصمم:** `scene` أو `sceneSrc`، و`sceneId` و`mediaPicker` و`download` (الافتراضي `true`)،
  و`embedScript` أو `embedUrl`.
- **توابع المصمم:** `getScene` و`getSceneJson` و`setScene` و`save` و`exportEmbed` و`importFiles` و`addNode`
  و`floorPlan` و`preview` و`undo` و`redo` و`isDirty` و`completePick`. **الأحداث:** `ready` و`change` و`save`
  و`export` و`pickmedia` و`error`.

## مستند المشهد

مستند JSON واحد (`"type": "mudtail-xr-scene"` و`"version": 1`): أصول، ومشاهد لكل منها بيئة وكاميرا وعناصر. الوحدات
بالمتر، والمحور `y` إلى الأعلى. وتوجد `normalizeScene` و`validateScene` في `getPlugin('xr')`. والصيغة الكاملة في
`src/MudTail/docs/xr-scene-format.md`.

```json
{
  "type": "mudtail-xr-scene", "version": 1, "title": "Gallery", "start": "hall",
  "assets": [{ "id": "statue", "kind": "model", "format": "glb", "name": "statue.glb", "src": "/files/statue.glb" }],
  "scenes": [{
    "id": "hall", "title": "Hall",
    "environment": { "background": "#1d2b45", "ground": { "size": 30 } },
    "camera": { "mode": "orbit", "position": [4, 2, 6], "target": [0, 1, 0] },
    "nodes": [{ "id": "n1", "type": "model", "src": "asset:statue", "fit": 2, "position": [0, 0, 0] }]
  }]
}
```

## مخططات الطوابق

يرسم زر **Floor plan** في المصمم مبنى: تتبع صورة أو صفحة PDF (نقرتان على طول معروف تضبطان المقياس)، وارسم
الجدران، وأضف الأبواب والنوافذ، وسم الغرف، واجمعها في شقق، ورص الطوابق. ويتبع العرض ثلاثي الأبعاد كل تغيير. وتضع
أداة **Furniture** قطعا من فهرس مدمج. ومفاتيح الأدوات V (التحديد) وW (الجدار) وD (الباب) وN (النافذة) وF (الأثاث)
وK (المقياس).

## الاستيراد

| المصدر | الطريقة | ملاحظات |
| --- | --- | --- |
| DXF | **Open drawing**، ثم عين كل طبقة: جدران أو أبواب أو نوافذ أو رسم فقط أو إخفاء | DXF النصي فقط. يرفض DWG وDXF الثنائي؛ احفظ بصيغة DXF |
| PDF متجهي | افتح الصفحة ثم **Find walls in this PDF** | يستخدم طبقات الرسم إن وجدت، وإلا سمك الخطوط ولونها، ويقرأ المقياس المكتوب وإلا 1:100. الصفحات الممسوحة لا خطوط فيها: تتبعها |
| RoomPlan | **Open drawing** مع `CapturedRoom` محفوظ بصيغة JSON | Apple لا توثق تخطيط الملف؛ انظر أدناه |

راجع الجدران والمقياس قبل الاستيراد. وفي `demo/xr/flat.dxf` ملف للتجربة.

## غرفة من صورة 360 درجة

يفتح **Room from 360° photo** صورة متساوية المستطيلات (2:1). انقر الزوايا حيث تلتقي الجدران بالأرض، وزاوية في السقف
إن أردت الارتفاع، وزاويتين متقابلتين لكل باب أو نافذة. تستنتج المقاسات من ارتفاع الكاميرا، فأدخله كما قسته، وأبق
الكاميرا مستوية. إنها تقديرات وليست مسحا هندسيا.

تستخدم الصورة للتتبع فقط ولا تحفظ، إلا إذا فعلت **Keep the photo on the walls** (معطل افتراضيا)، وعندها تحفظ
أجزاء الصورة تلك داخل المشهد وفي المشغلات المصدرة.

## الواقع المعزز على الهاتف

على هاتف يدعم WebXR (أندرويد، Chrome مع ARCore) يبني **Measure with AR** غرفة من زوايا تنقرها، ويضع **See it in my
room** قطعة أثاث على الأرض الحقيقية. ولا يعرض أي منهما على iOS. وكلاهما يتطلب HTTPS أو `localhost`؛ وللوصول إلى خادم
التطوير عبر USB استخدم إعادة توجيه المنافذ في Chrome.

## الحدود

- لا يدعم Draco ولا KTX2 (ويعمل Meshopt). لا سلالم ولا جدران منحنية، ولا توقف الجدران المشي.
- ترسم لوحات HTML على نسيج: ليست تفاعلية، وقد يعرض Safari النص فقط.
- يحفظ المصمم الملفات المستوردة كعناوين `data:`، فقد يكبر المشهد المحفوظ.
- تحتاج الملفات من أصل آخر إلى ترويسات CORS.
- `UI.MudTail` لا يشحن هذه الملفات: يخدم مضيف Blazor الملفات المبنية و`chunks/` بنفسه، ثم يستخدم `loadPlugin`
  و`create("xr-player", …)`.

## ما لم يختبر

| المجال | الحالة |
| --- | --- |
| نظارات الواقع الافتراضي وهواتف الواقع المعزز | لم تجرب قط. اختبر منطق الواقع المعزز بجلسة بديلة فقط |
| دقة القياس بالواقع المعزز | غير متحقق منها |
| DXF | رسومات كتبت للاختبارات فقط، لا ملف مهندس حقيقي؛ توقع الحاجة إلى ضبط |
| جدران PDF | ورقة مولدة فقط؛ وتخمين الملفات بلا طبقات قاعدة تقريبية |
| RoomPlan | ملف كتبناه نحن فقط؛ توقع إصلاحات على تصدير حقيقي |
| صورة 360 درجة، والصورة على الجدران | صورة اختبار مرسومة فقط، لا صورة حقيقية |
| اللمس وأذرع الألعاب وSafari وFirefox | لم تختبر |

للتجربة نفذ `npm run dev` في `src/MudTail` ثم افتح `/xr.html` (أو `?tab=designer`)، أو **Components ▸ Plugins ▸
3D & XR**.
