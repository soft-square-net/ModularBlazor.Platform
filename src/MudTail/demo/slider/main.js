// Page slider check page: the Animator's slides mode with the page-slider behaviour (RTL, accessibility, no-JS fallback,
// lazy slides). The slider markup is "server-rendered" the way a Razor page would emit it: fallbackHtml(scene) inside the host.
import '../i18n/index.js';
import '../../src/styles/mudtail.scss';
import '../styles/demo.css';
import { initTheme, use, autoInit, setDirection, getDirection } from 'mudtail';
import animator from 'mudtail/animator/player';
import { sceneFromTemplate, serializeScene, createLayer, createClip, addLayer, fallbackHtml, createSlider, createSlide, validateSlider, resolveSlides, sliderToScene } from '../../src/animator/index.js';

initTheme();
use(animator);

const AR = ['عاجل', 'أخبار', 'الشريحة', 'رياضة', 'ثقافة', 'تفاصيل'];
const IMG = (hue) => `data:image/svg+xml;utf8,${encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" width="600" height="300"><rect width="600" height="300" fill="hsl(${hue} 70% 45%)"/></svg>`)}`;

// The same slider as a mudtail-page-slider document: simple slides, a post slide and a query slide (the host supplies
// the post data, as the Content Designer would), a designed slide, all merged into one slides scene.
function buildFromDocument(arabic) {
  const doc = createSlider({ name: arabic ? 'أهم الأخبار (مستند)' : 'Top stories (document)', hold: 4, direction: arabic ? 'rtl' : 'auto' });
  doc.slides.push(
    createSlide('simple', { title: arabic ? 'مجلس المدينة يقر حديقة الواجهة البحرية' : 'Council approves the waterfront park', text: arabic ? 'تفاصيل القرار' : 'What was decided', image: { src: IMG(200), alt: '' } }),
    createSlide('post', { postId: 'p-sport' }),
    createSlide('query', { query: 'culture', limit: 2 }),
  );
  const problems = validateSlider(doc);
  const posts = {
    'p-sport': { title: arabic ? 'نورثبريدج يحسم اللقب' : 'Northbridge seal the title', text: arabic ? 'مباراة مثيرة' : 'A late thriller', image: { src: IMG(20), alt: '' } },
    __query: () => [
      { title: arabic ? 'المهرجان يعود' : 'The festival returns', image: { src: IMG(280), alt: '' } },
      { title: arabic ? 'معرض جديد' : 'A new exhibition', image: { src: IMG(140), alt: '' } },
    ],
  };
  const scene = sliderToScene(resolveSlides(doc, posts));
  scene.settings.controls = true;
  say(problems.length ? `document problems: ${problems.join('; ')}` : `document ok: ${doc.slides.length} slides -> ${scene.labels.length} after resolving`);
  return scene;
}

function build(arabic) {
  if (useDoc()) return buildFromDocument(arabic);
  const s = sceneFromTemplate('slideshow');
  s.name = arabic ? 'أهم الأخبار' : 'Top stories';
  s.settings.slideHold = 4;
  s.settings.controls = true;
  if (arabic) {
    const titles = ['مجلس المدينة يقر حديقة الواجهة البحرية الجديدة', 'نورثبريدج يحسم اللقب في مباراة مثيرة', 'المهرجان يعود بأربعين معرضًا جديدًا'];
    const kickers = ['أخبار عاجلة', 'رياضة', 'ثقافة'];
    let t = 0; let k = 0;
    for (const l of s.layers) {
      if (l.kind !== 'text') continue;
      if (l.props.fontSize > 40) { l.props.text = titles[t++ % 3]; l.props.align = 'right'; } else { l.props.text = kickers[k++ % 3]; l.props.align = 'right'; l.props.letterSpacing = 0; }
      for (const v of Object.values(l.views)) if ('x' in v) delete v.x;
      l.props.x = 1280 - l.props.x - l.props.width;
    }
    s.labels.forEach((l, i) => { l.name = [kickers[0], kickers[1], kickers[2]][i]; });
  }
  // A picture on the last slide: its image waits (no src) until the viewer is one slide away.
  const pic = addLayer(s, createLayer('image', { x: 760, y: 120, width: 420, height: 210, src: IMG(210), alt: arabic ? 'صورة توضيحية' : 'Illustration' }));
  pic.clips.push(createClip('tween', { start: 10.4, duration: 0.8, from: { opacity: 0, y: 30 }, name: 'In' }));
  return s;
}

const root = document.getElementById('root');
root.innerHTML = `
  <main style="max-inline-size:960px;margin:2rem auto;padding:0 1rem;font-family:system-ui,sans-serif">
    <h1 style="margin-block-end:.25rem" id="title">Page slider</h1>
    <p id="hint" style="margin-block-start:0;opacity:.75">Arrow keys, swipe, dots, the pause button. In right-to-left, the right arrow goes back.</p>
    <div style="display:flex;gap:.5rem;flex-wrap:wrap;margin-block:1rem">
      <button id="ltr" type="button">English / LTR</button>
      <button id="rtl" type="button">عربي / RTL</button>
      <button id="doc" type="button" aria-pressed="false">Source: scene</button>
      <button id="nojs" type="button">Show the no-JS markup</button>
    </div>
    <div id="slider-host"></div>
    <pre id="log" style="margin-block-start:1rem;padding:.75rem;background:#0f172a;color:#e2e8f0;border-radius:8px;min-block-size:5rem;font-size:.8rem;white-space:pre-wrap" aria-live="off"></pre>
    <div id="nojs-box" hidden></div>
  </main>`;

const slot = document.getElementById('slider-host');
let host = null;
const say = (m) => { log.textContent = `${m}\n${log.textContent}`.split('\n').slice(0, 12).join('\n'); };
let player = null;
let source = new URLSearchParams(location.search).get('source') || 'scene'; // scene | document | list
const useDoc = () => source === 'document';
let lastArabic = false;

function mount(arabic) {
  lastArabic = arabic;
  player?.dispose();
  setDirection(arabic ? 'rtl' : 'ltr');
  document.documentElement.lang = arabic ? 'ar' : 'en';
  if (source === 'list') return mountList(arabic);
  const scene = build(arabic);
  // A fresh host each time: what a server sends is the fallback list plus the scene JSON; the behaviour upgrades it.
  host = document.createElement('div');
  host.dataset.mud = 'animator-scene';
  host.dataset.controls = 'true';
  host.innerHTML = `${fallbackHtml(scene, { label: scene.name, lang: arabic ? 'ar' : 'en' })}<script type="application/json">${serializeScene(scene).replace(/</g, '\\u003c')}<\/script>`;
  document.getElementById('nojs-box').innerHTML = fallbackHtml(scene, { label: scene.name, lang: arabic ? 'ar' : 'en' });
  document.getElementById('title').textContent = arabic ? 'شريط الصفحة' : 'Page slider';
  slot.replaceChildren(host);
  autoInit(slot);
  host.addEventListener('animator:slide', (e) => say(`slide ${e.detail.index + 1}/${e.detail.count} ${e.detail.label}`));
  player = host.mudAnimator;
  window.sliderHandle = player;
  say(`${arabic ? 'RTL' : 'LTR'} ready, dir=${getDirection()}`);
}

// What the Widgets module emits: finished HTML, no script, no inline JSON. The page-slider behaviour does the rest.
function mountList(arabic) {
  const items = arabic
    ? [['مجلس المدينة يقر حديقة الواجهة البحرية', 'تفاصيل القرار', 200, '/ar/news/park', 'اقرأ المزيد'], ['نورثبريدج يحسم اللقب', 'مباراة مثيرة', 20, '/ar/news/title', 'اقرأ المزيد'], ['المهرجان يعود', '', 280, '/ar/news/festival', 'اقرأ المزيد']]
    : [['Council approves the waterfront park', 'What was decided', 200, '/en/news/park', 'Read more'], ['Northbridge seal the title', 'A late thriller', 20, '/en/news/title', 'Read more'], ['The festival returns', '', 280, '/en/news/festival', 'Read more']];
  const li = items.map(([t, p, hue, href, more]) => `<li><h3>${t}</h3>${p ? `<p>${p}</p>` : ''}<p><a href="${href}">${more}</a></p><img src="${IMG(hue)}" alt="" loading="lazy"></li>`).join('');
  host = document.createElement('section');
  host.className = 'mud-widget mud-widget-slider';
  host.dataset.widget = 'slider';
  host.dataset.mud = 'page-slider';
  host.dataset.hold = '4';
  host.innerHTML = `<ol class="mud-anim-fallback" aria-label="${arabic ? 'آخر الأخبار' : 'Latest news'}">${li}</ol>`;
  document.getElementById('nojs-box').innerHTML = host.innerHTML;
  document.getElementById('title').textContent = arabic ? 'شريط الصفحة' : 'Page slider';
  slot.replaceChildren(host);
  autoInit(slot);
  host.addEventListener('animator:slide', (e) => say(`slide ${e.detail.index + 1}/${e.detail.count} ${e.detail.label}`));
  player = host.mudAnimator;
  window.sliderHandle = player;
  say(`list ready (${arabic ? 'RTL' : 'LTR'}): ${player ? 'player started' : 'NO player'}`);
}

document.getElementById('ltr').onclick = () => mount(false);
document.getElementById('rtl').onclick = () => mount(true);
const docBtn = document.getElementById('doc');
const ORDER = ['scene', 'document', 'list'];
const syncDoc = () => { docBtn.textContent = `Source: ${source}`; docBtn.setAttribute('aria-pressed', String(source !== 'scene')); };
docBtn.onclick = () => { source = ORDER[(ORDER.indexOf(source) + 1) % ORDER.length]; syncDoc(); mount(lastArabic); };
syncDoc();
document.getElementById('nojs').onclick = () => { const b = document.getElementById('nojs-box'); b.hidden = !b.hidden; };
mount(new URLSearchParams(location.search).get('dir') === 'rtl');
