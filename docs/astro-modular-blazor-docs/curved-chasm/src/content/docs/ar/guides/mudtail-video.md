---
title: مشغل الفيديو مع الإعلانات
description: "إضافة الفيديو في MudTail: مشغل لـ MP4 وHLS وDASH مع إعلانات ذاتية، ومحرر يضع الفواصل الإعلانية على الفيديو."
sidebar:
  order: 17
---

تضيف إضافة `video` (المجلد `src/MudTail/src/video/`) مكونين: `video-player` يشغل الفيديو مع **خطة الإعلانات** الخاصة
به، و`video-ad-editor` يضع الفواصل الإعلانية على الخط الزمني ويحفظ الخطة. المحرر لا يقص الفيديو ولا يعيد ترميزه.
ولا يقرر MudTail أي إعلان يعرض: إنه يشغل الخطة التي تعطى له.

## النسختان

| الاستيراد | الملف المبني (`npm run build:video`) | المحتوى |
| --- | --- | --- |
| `mudtail/video/player` | `mudtail.video.player.js` | المشغل وحده، للصفحات العامة |
| `mudtail/video` | `mudtail.video.js` | المشغل والمحرر، لصفحات الإدارة |

كلتاهما تسجل الإضافة باسم `video`، فثبت واحدة فقط في الصفحة. لا يحمل hls.js إلا لمصادر `.m3u8` (وحيث لا تتوفر Media Source
Extensions يستخدم HLS المدمج في المتصفح)، ولا يحمل dash.js إلا لمصادر `.mpd`.

## المشغل

```js
import { use, createComponent } from 'mudtail';
import video from 'mudtail/video/player';

use(video);
const player = createComponent('video-player', document.querySelector('#player'), {
  src: 'https://cdn.example.com/v/123/master.m3u8',   // MP4, .m3u8 (HLS) or .mpd (DASH)
  poster: '/v/123/poster.jpg',
  captions: [{ src: '/v/123/ar.vtt', srclang: 'ar', label: 'العربية', default: true }],
  adPlanSrc: '/api/ads/plan?video=123&section=sports',  // or adPlan: { breaks: [ … ] }
  autoplay: 'muted',
  reportUrl: '/api/ads/events', consent: { ads: false },
}, {
  ad: (e) => console.log(e.event, e.breakId, e.adId),
});
```

العناوين أمثلة فقط: لا يوفر MudTail جانبا خادميا للخطط أو التقارير.

ويمكن للترميز المعروض من الخادم أو من Razor استخدام السلوك بدلا من ذلك (يتطلب `autoInit()`):

```html
<div data-mud="video" data-src="https://cdn.example.com/v/123/master.m3u8" data-title="Match highlights"
     data-ad-plan-src="/api/ads/plan?video=123" data-autoplay="muted" data-report-url="/api/ads/events"></div>
```

وتصعد أحداثه من العنصر باسم `video:ad` و`video:ended` وغيرها.

| الخيار | المعنى |
| --- | --- |
| `src` | عنوان، أو `{ src, type }`، أو قائمة منها |
| `adPlan` و`adPlanSrc` | الخطة، أو عنوان يعيدها (204 أو 404 تعني لا إعلانات) |
| `autoplay` | `'none'` (الافتراضي)، أو `'muted'` (يبدأ عند ظهور نصفه ويتوقف عند الابتعاد)، أو `'sound'` |
| `lazy` | الافتراضي `true`: يربط المصدر عند اقتراب المشغل من الشاشة |
| `poster` و`title` و`captions` و`loop` و`startAt` و`controls` | الترجمات مسارات WebVTT |
| `reportUrl` و`videoId` و`consent` و`tracking` | التقارير ومنارات الإعلان، ولا ترسل إلا إذا كانت `consent.ads` صحيحة (ما عدا [عدّ إعلاناتنا](#عدّ-إعلاناتنا))، و`tracking: false` تعطل الاثنين |
| `policy` | لا يأخذ المشغل منه إلا `minGap` و`seek`؛ وباقي القواعد تأتي من الخطة |

**التوابع:** `play` و`pause` و`toggle` و`seek` و`mute` و`skipAd` و`playBreak({ ads })` و`setConsent` و`setSource`
و`getState` و`dispose`. **الأحداث:** `ready` و`play` و`pause` و`ended` و`error` و`ad`. **المفاتيح:** المسافة أو K،
والأسهم (5 ثوان، وتنعكس في الاتجاه من اليمين إلى اليسار)، وJ وL (10 ثوان)، وM وC وF وHome وEnd.

## خطة الإعلانات

```js
{
  type: 'mudtail-ad-plan', version: 1,
  policy: { minGap: 120, skipAfter: 5, maxNonSkippable: 30, maxPodLength: 90, seek: 'last' },
  breaks: [
    { id: 'pre', offset: 'start', ads: [
      { id: 'img1', type: 'image', src: '/ads/a.svg', alt: 'Sponsor', duration: 5, skipAfter: 3,
        clickUrl: 'https://advertiser.example/' },
    ] },
    { id: 'ovl', kind: 'overlay', offset: 25, duration: 12, place: 'bottom', size: 'banner', ads: [ … ] },
    { id: 'mid', offset: '00:45', ads: [ … ] },
    { id: 'post', offset: 'end', ads: [ … ] },
  ],
}
```

- قيمة `offset` هي `start` أو `end` أو ثوان أو `mm:ss` أو `hh:mm:ss` أو `NN%`. والبث المباشر لا يقبل إعلانا ختاميا.
- نوع الإعلان `type` هو `image` أو `gif` أو `video` أو `html` (يعرض في iframe معزول). والإعلانات المركبة فوق
  الفيديو لا تكون فيديو.
- `skipAfter: null` تجعل الإعلان غير قابل للتخطي. و`startAt` / `endAt` تحددان مدة الحملة، والإعلانات المشتركة في
  `slot` تتناوب حسب `weight`.
- قيم `policy` أعلاه هي الافتراضية، بالثواني. وتحدد `seek` (`last` أو `all` أو `none`) ما يشغل بعد القفز فوق فواصل
  وسطية.
- يتخطى الإعلان الذي يفشل أو لا يحمل في الوقت المحدد، فلا يعطل إعلان معيب الفيديو.

### إعلانات Google (IMA)

```js
{ id: 'pre', offset: 'start', ads: [
  { id: 'g', type: 'ima', tagUrl: 'https://pubads.g.doubleclick.net/gampad/ads?iu=/1234/video&output=vast&…&correlator=[CACHEBUSTING]' },
  { id: 'house', type: 'image', fallbackOnly: true, src: '/ads/house.webp', alt: 'اشترك', duration: 5 },
] }
```

يطلب الإعلان من نوع `ima` إعلاناً من Google Ad Manager، أو من أي شبكة تعطي رابط وسم VAST، ويشغّله بمكتبة IMA من Google.
أما `fallbackOnly: true` فيجعل الإعلان يُعرض فقط إذا تعذر عرض الإعلان الذي قبله.

- **الموافقة:** دون `consent.ads` لا يُحمّل شيء من Google، ويُعرض الإعلان البديل.
- **التحميل:** تأتي المكتبة من `imasdk.googleapis.com`، فقط لخطة فيها إعلان `ima` وعند اقتراب المشغّل من الشاشة. ويجب أن
  تسمح سياسة أمان المحتوى (CSP) في الصفحة بسكربتات إعلانات Google وإطاراتها وصورها ووسائطها.
- **المظهر:** ترسم IMA العد التنازلي وزر التخطي، فلا أثر لـ`skipAfter` و`clickUrl` و`label` ولا لحدود الخطة: اضبطها في
  Ad Manager.
- **الفشل:** عند عدم وجود إعلان، أو وجود مانع إعلانات، أو تأخر الرد أكثر من 8 ثوانٍ، ينتقل المشغّل إلى الإعلان البديل ثم الفيديو.
- **المعاينة:** تعرض معاينة المحرّر نصاً بديلاً ولا تطلب إعلاناً من Google أبداً.

### عدّ إعلاناتنا

تسمي خطة خادم الإعلانات إعلاناته `{slot type}:{creative}`، مثل `video:12`. ويرسل المشغّل ظهورها (`impression`) والنقر عليها
(`click`) إلى `reportUrl` حتى دون موافقة، فتتوقف الحملة عند هدفها مهما كان جواب المشاهدين. ولا يحوي هذا السطر إلا
`{ "event": "impression", "adId": "video:12" }`، ويُرسل دون ملفات تعريف ارتباط ودون عنوان الصفحة المُحيلة. أما باقي الأحداث
والإعلانات والمنارات في `tracking` فتنتظر `consent.ads`. وعند سحب الموافقة يُختصر ما لم يُرسل بعد إلى هذا العدّ وحده.

## المحرر

```js
import video from 'mudtail/video';
use(video);
const editor = createComponent('video-ad-editor', host, {
  video: '/v/123/master.m3u8', plan: savedPlan, policy: siteSettings, mediaPicker: true,
}, {
  save: ({ json }) => fetch('/api/ads/videos/123/plan', { method: 'PUT', body: json,
    headers: { 'Content-Type': 'application/json' } }),
  pickmedia: ({ requestId, accept }) => openMediaLibrary(accept).then((m) => editor.completePick(requestId, m)),
});
```

فيه خط زمني تسحب عليه الفواصل، ولوحة خصائص، وتراجع وإعادة، و**معاينة** في المشغل الحقيقي دون تتبع. ويمنع الحفظ ما
دامت قائمة المشكلات غير فارغة (نص بديل أو مصدر ناقص، أو رابط نقر غير آمن، أو تجاوز حدود عدم التخطي وطول الفاصل).
ويعيد `save` قائمة المشكلات.

## Blazor

يوجد أيضاً بناء ثالث `mudtail.video.site.js` (`mudtail/video/site`) للصفحات التي يكتبها الخادم دون Blazor ودون أنماط
MudTail: يضاف كسكربت module فيحوّل كل عنصر `data-mud="video"` في الصفحة إلى المشغّل، وخياراته من خصائص data ومن
`<script type="application/json">` بداخله، ثم يزيل `<video data-mud-fallback>` الذي كتبه الخادم للقراء دون سكربتات.

لا يوجد مكون Razor. تشحن `UI.MudTail` الإضافة (المشغّل والمحرّر، تُجلب عند أول استخدام) وبناء الموقع على
`/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.video.site.js`. حمّل الإضافة ثم أنشئ المكون:

```csharp
var mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "UI.MudTail");
await mud.InvokeVoidAsync("ensurePlugin", "video");
player = await mud.InvokeAsync<IJSObjectReference>("create", "video-player", host,
    new { src = Video.Url, autoplay = "muted" }, DotNetObjectReference.Create(this));   // OnMudEvent
```

واستدع `await player.InvokeVoidAsync("dispose")` عند مغادرة الصفحة.

## التجربة

نفذ `npm run dev` في `src/MudTail` ثم افتح `/video.html` (مع `?kind=hls` أو `dash` أو `mp4`، أو `?tab=editor`)، أو
**Components ▸ Plugins ▸ Video & ads** في العرض التوضيحي.

## الحدود

- غير مبني بعد: VMAP، والمزايدة المسبقة للفيديو (Prebid)، وإعلانات Google في البث المباشر، والصور المصغرة على الخط الزمني، وقائمة الجودة، ومكونات Razor.
- فحص في Chromium فقط. ولم يختبر على Safari ولا iOS ولا Firefox.
- جُربت إعلانات Google بوسوم Google التجريبية العامة فقط، لا بشبكة Ad Manager حقيقية.
- لم يجرب التحميل عبر `UI.MudTail` ولا بناء الموقع داخل مضيف يعمل.
- نصوص الإعلانات العربية ما زالت بحاجة إلى مراجعة محرر عربي.
- يقدم [خادم الإعلانات](/ar/ads-server/video-ads/) خطط إعلانات الفيديو؛ ولم يجرب مع شبكة Ad Manager حقيقية.
