---
title: MudTail في Astro
description: ثبت MudTail في موقع Astro، وحمل أنماطه ومتغيراته، وشغل سلوكيات data-mud، وأبق النسق متزامنا مع Blazor.
sidebar:
  order: 2
---

MudTail عبارة عن CSS عادية وJavaScript عادية، فلا يحتاج إلى تكامل خاص مع Astro. والوحدة `UI.MudTail`
تستخدمه أصلا بالطريقة نفسها (`modules/client/UI.MudTail/node-app`)، ويمكن لموقع Astro نسخ هذا الإعداد.

## التثبيت

MudTail حزمة محلية (`src/MudTail`، `"private": true`). أشر إليها باعتمادية `file:` وابنها مرة واحدة ليوجد
المجلد `dist/`:

```bash
npm --prefix src/MudTail run build
npm install ../../src/MudTail      # from the Astro project; adjust the relative path
```

```json title="package.json"
{
  "dependencies": {
    "mudtail": "file:../../src/MudTail"
  }
}
```

تصدر الحزمة ما يلي:

| الاستيراد | المحتوى |
| --- | --- |
| `mudtail` | وحدة ES؛ تحل `gsap` و`lucide` من اعتمادياتها. استخدمها في Astro. |
| `mudtail/mudtail.css` | أنماط المكونات ومتغيرات `--mud-palette-*`، الفاتحة والداكنة |
| `mudtail/tailwind.css` | إعداد Tailwind v4 يربط المتغيرات بالأصناف المساعدة |
| `mudtail/mudtail.lite.css` و`mudtail/lite` | بناء النواة فقط، مع إضافات تختارها. انظر [MudTail Lite](/ar/guides/mudtail-lite/) |
| `mudtail/blazor` | وحدة تشغيل بيني مستقلة لـ `IJSRuntime`. لا حاجة إليها في Astro. |
| `mudtail/video` و`mudtail/video/player` | مشغل الفيديو مع الإعلانات ومحرره: انظر [مشغل الفيديو](/ar/guides/mudtail-video/) |
| `mudtail/video/site` | المشغل للصفحات التي يكتبها الخادم، دون بيئة تشغيل MudTail |
| `mudtail/animator` و`mudtail/animator/player` | إضافة Animator Studio، والتشغيل فقط |
| `mudtail/ads` و`mudtail/ads/site` | خانات الإعلانات والموافقة: انظر [دمج خادم الإعلانات في الموقع](/ar/ads-server/site-integration/) |
| `mudtail/richtext` | إضافة محرر النصوص المنسقة: انظر [محرر النصوص](/ar/guides/mudtail-richtext/) |
| `mudtail/xr` و`mudtail/xr/player` | مشاهد ثلاثية الأبعاد وواقع افتراضي ومعزز: انظر [XR](/ar/guides/mudtail-xr/) |
| `mudtail/journal-entry-grid` | شبكة مدين ودائن: انظر [شبكة قيود اليومية](/ar/guides/mudtail-journal-grid/) |
| `mudtail/json-diagram` | JSON كشجرة ومخطط، وتصدير إلى SVG وPNG: انظر [عارض مخططات JSON](/ar/guides/mudtail-json-diagram/) |

إضافتا [التقويم](/ar/guides/mudtail-calendar/) و[تقويم المهام](/ar/guides/mudtail-task-calendar/) ليس لهما تصدير في
الحزمة بعد.

## تحميل الأنماط

استورد CSS مرة واحدة، في القالب الذي تستخدمه كل الصفحات:

```astro title="src/layouts/Site.astro"
---
import 'mudtail/mudtail.css';
const { title, lang = 'en', dir = 'ltr' } = Astro.props;
---
<html lang={lang} dir={dir}>
  <head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>{title}</title>
  </head>
  <body>
    <div class="mud-site">
      <slot />
    </div>
  </body>
</html>
```

### مع Tailwind

أضف Tailwind عبر إضافة Vite الخاصة به، ثم استورد إعداد MudTail بعد Tailwind ووجه `@source` إلى ملفات `.astro`:

```js title="astro.config.mjs"
import { defineConfig } from 'astro/config';
import tailwindcss from '@tailwindcss/vite';

export default defineConfig({
  vite: { plugins: [tailwindcss()] },
});
```

```css title="src/styles/site.css"
@import "tailwindcss";
@import "mudtail/tailwind.css";
@source "../**/*.astro";
```

يوفر الإعداد `bg-primary` و`bg-surface` و`text-ink` و`text-ink-muted` و`border-line` و`rounded-mud`، والمتغير
`dark:` مربوطا بـ `[data-theme="dark"]`، وكلها تتبع النسق الحالي.

## تشغيل السلوكيات

تجمع وسوم `<script>` في مكونات Astro وتشغل مرة واحدة لكل صفحة. شغل MudTail هناك:

```astro title="src/components/MudTail.astro"
<script>
  import { initTheme, autoInit } from 'mudtail';

  initTheme();               // applies the saved theme (palette, radius, dark mode) to <html>
  autoInit(document.body);   // every data-mud="…" and data-mud-reveal element on the page
</script>
```

ضع `<MudTail />` في القالب. والترميز هو نفسه الذي تعرضه قوالب Razor، مثل ترويسة `PublicLayout`:

```astro
<button type="button" class="mud-icon-btn mud-theme-toggle" data-mud="theme-toggle" aria-label="Dark mode">…</button>
<div class="mud-reading-progress" data-mud="reading-progress" aria-hidden="true"></div>
<nav class="mud-mega-nav" id="site-nav" data-mud="mega-nav" aria-label="Main">…</nav>
```

:::caution[سمات يملكها MudTail]
تضبط السلوكيات السمات `aria-expanded` و`aria-pressed` و`data-open` و`data-state` و`data-enhanced` و
`data-mud-revealed` بنفسها. لا تكتبها في الترميز، لا في Astro ولا في Razor.
:::

### مع انتقالات العرض

يستبدل `<ClientRouter />` في Astro محتوى الصفحة دون إعادة تحميل كاملة، لذا يجب أن تتبعه السلوكيات:

```astro
<script>
  import { initTheme, autoInit } from 'mudtail';

  let mud: { dispose(): void } | undefined;
  document.addEventListener('astro:page-load', () => {
    initTheme();
    mud = autoInit(document.body);
  });
  document.addEventListener('astro:before-swap', () => mud?.dispose());
</script>
```

## نسق واحد للتطبيقين

تحفظ `updateTheme()` النسق في `localStorage` وتطلق الحدث `mud-theme-changed`. ويقرأ Astro وعميل Blazor على
**الأصل نفسه** النسق المحفوظ ذاته، فالمستخدم الذي يختار الوضع الداكن في التطبيق يرى الموقع العام داكنا أيضا. لا
حاجة لشيء آخر.

## العربية والكتابة من اليمين إلى اليسار

يتبع MudTail السمة `dir` في `<html>`. اعرض `dir="rtl" lang="ar"` من القالب للصفحات العربية (يعطيك توجيه
الترجمة في Astro القيمة `Astro.currentLocale`). ثم استدع `setLocale('ar')` في سكربت الصفحة: الفهرس العربي مضمن
في MudTail، فتتحول نصوصه (جدول البيانات، معرض الصور، الشريط الإخباري، الحوارات) إلى العربية، ويضبط `dir` حسب
اللغة.

```astro
---
const isAr = Astro.currentLocale === 'ar';
---
<html lang={isAr ? 'ar' : 'en'} dir={isAr ? 'rtl' : 'ltr'}>
```

## تغييرات MudTail الأخيرة

منذ 20 ديسمبر، في `UI.MudTail` وحزمه (والمضيفات التي ثبتت وحدة العميل `UI.MudTail` تحتفظ بالسكربتات القديمة حتى ترفع الوحدة من جديد):

- **التقويمان وشبكة البنود.** شحن `MudTailCalendar` و`MudTailTaskCalendar` ([التقويم](/ar/guides/mudtail-calendar/)،
  [تقويم المهام](/ar/guides/mudtail-task-calendar/))، وأضافت إضافة Journal Entry Grid المكون `document-lines-grid`
  (في Blazor `MudTailLinesGrid`) لبنود الفواتير والطلبات: [بنود المستند](/ar/guides/mudtail-journal-grid/).
- **الفيديو.** إعلانات Google عبر IMA SDK، وعد إعلاناتنا بلا موافقة ([مشغل الفيديو](/ar/guides/mudtail-video/)). ويقدم خادم
  الإعلانات الخطط ([إعلانات الفيديو](/ar/ads-server/video-ads/)).
- **الإعلانات.** إعلانات الموقع ومزايد الموقع في مزاد Prebid والتحديث في إضافة الإعلانات
  ([حملات الموقع](/ar/ads-server/house-campaigns/)، [تحديث الإعلان](/ar/ads-server/ad-refresh/)). وكبر ملف Prebid من نحو 302 كيلوبايت إلى 307 مع مزايد الموقع.
- **منزلق الصفحات في Animator.** تتبع الشرائح اتجاه القراءة (مفاتيح الأسهم واللمس والأسهم تنعكس في RTL)، وتعلن الشريحة الحالية،
  وفيها زر إيقاف مؤقت وقائمة بديلة بلا JavaScript، وتحمل الصور كسولا. ويحمل إصدار المشغل (`mudtail/animator/player`) كل إضافة
  GSAP قطعة مستقلة، عند استخدام المشهد لها فقط (نحو 34 كيلوبايت مضغوطة بدل 108). **تغيير كاسر في إصدار المشغل فقط:** لم تعد
  `registerAnimatorPlugins` مصدرة منه، ومن ينادي `createPlayer()` مباشرة عليه `await api.prepare(scene)` أولا. ومن ينسخ المشغل باسم
  الملف عليه نسخ قطعه أيضا. وهناك مستند `mudtail-page-slider` (شرائح من نوع simple أو designed أو post أو query) وسلوك
  `data-mud="page-slider"` يقرأ قائمة مصيرة على الخادم؛ ويحمل Module.Site الملف المستقل `mudtail.slider.site.js` الذي يحتفظ به
  `UI.MudTail` في `js/plugins` مع قطعه. لم تجرب اللمس بالأصبع ولا قارئ الشاشة ولا الحركة المخفضة ولا صفحة بلا JavaScript؛ وليس
  هناك غلاف Blazor ولا مصير على الخادم بعد.
- **السمة الداكنة.** تضبط السمة الداكنة `color-scheme`، وكل خيار `select` و`optgroup` يستعمل لوني سطح اللوحة ونصها، فتقرأ
  عناصر التحكم الأصلية وقوائمها المفتوحة. أما القائمة الأصلية المفتوحة فلم يمكن التقاطها في لقطة شاشة.
- **رموز الأنماط.** الصورة أو الفيديو أو الصوت أو iframe عند `data-mb-width="full"` يبقى `max-inline-size: 100%`، فلا يزيد عرضه على
  الصفحة. وقيمة العرض بلا هامش فوقها وتحتها، فيحدد **Spacing** وحده الفراغ: الصفحات التي تحمل `mudtail.min.css` وتعرض عرضا تصير أكثر
  إحكاما (نزل الفراغ بين العنوان والملخص من 52 إلى 16 بكسل في العرض التجريبي).
