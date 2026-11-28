// News home page: a modern front page in the MiniMax-style system (white canvas, pill controls, gradient
// product cards, DM Sans), built only from MudTail's markup and behaviours. All content is placeholder text.
import '../../src/styles/mudtail.scss';
import './news.css';
import { initTheme, autoInit, setLocale, getIconSvg, use } from 'mudtail';
import { art } from '../site/data.js';

const SITE = 'صحيفة تجريبية';

const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

const ICON = {
  menu: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><path d="M4 6h16M4 12h16M4 18h16"/></svg>',
  search: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><circle cx="11" cy="11" r="7"/><path d="m20 20-3.5-3.5"/></svg>',
  moon: '<svg class="mud-icon-moon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M21 12.8A9 9 0 1 1 11.2 3a7 7 0 0 0 9.8 9.8z"/></svg>',
  sun: '<svg class="mud-icon-sun" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4"/></svg>',
};

// Placeholder content. Headlines are generic; swap in real copy from the CMS.
const SECTIONS = [
  { key: 'politics', label: 'سياسة', color: '#E8553D' },
  { key: 'economy', label: 'اقتصاد', color: '#1F6FEB' },
  { key: 'sport', label: 'رياضة', color: '#16A34A' },
  { key: 'culture', label: 'ثقافة', color: '#6B3FD1' },
];

const NAV = ['الرئيسية', 'محليات', 'سياسة', 'اقتصاد', 'رياضة', 'ثقافة', 'فن', 'تكنولوجيا', 'رأي'];

const STORIES = [
  { kicker: 'سياسة', title: 'عنوان تجريبي للخبر الرئيسي في الصفحة', excerpt: 'مقدمة قصيرة تشرح الخبر في جملتين. هذا نص تجريبي لتوضيح شكل البطاقة.', author: 'محرر تجريبي', time: 'منذ ساعة', read: '٤ دقائق' },
  { kicker: 'اقتصاد', title: 'عنوان تجريبي لخبر اقتصادي ثانٍ', author: 'محرر تجريبي', time: 'منذ ساعتين', read: '٣ دقائق' },
  { kicker: 'رياضة', title: 'عنوان تجريبي لخبر رياضي', author: 'محرر تجريبي', time: 'منذ ٣ ساعات', read: '٢ دقيقة' },
  { kicker: 'ثقافة', title: 'عنوان تجريبي لخبر ثقافي', author: 'محرر تجريبي', time: 'منذ ٤ ساعات', read: '٥ دقائق' },
];

const LATEST = Array.from({ length: 6 }, (_, i) => ({
  kicker: SECTIONS[i % SECTIONS.length].label,
  title: `عنوان تجريبي لخبر متابعة رقم ${i + 1}`,
  excerpt: 'جملة تمهيدية قصيرة للخبر، تُملأ من نظام المحتوى لاحقًا.',
  author: 'محرر تجريبي',
  time: `منذ ${i + 1} ساعات`,
  read: '٣ دقائق',
}));

const MOST_READ = ['عنوان تجريبي للأكثر قراءة الأول', 'عنوان تجريبي للأكثر قراءة الثاني', 'عنوان تجريبي للأكثر قراءة الثالث', 'عنوان تجريبي للأكثر قراءة الرابع', 'عنوان تجريبي للأكثر قراءة الخامس'];

const TICKER = ['عنوان تجريبي لشريط الأخبار العاجلة الأول', 'عنوان تجريبي لشريط الأخبار العاجلة الثاني', 'عنوان تجريبي لشريط الأخبار العاجلة الثالث'];

// Card markup matches what a Razor page would emit for MudTail's article component.
function articleCard(a, i, variant = '') {
  return `
  <article class="mud-article ${variant}">
    <a class="mud-article__media" href="#" tabindex="-1" aria-hidden="true">
      <img src="${art(i + 1, 800, 500)}" alt="" loading="lazy" />
    </a>
    <div class="mud-article__body">
      <a class="mud-kicker" href="#">${esc(a.kicker)}</a>
      <h3 class="mud-article__title"><a href="#">${esc(a.title)}</a></h3>
      ${a.excerpt && !variant.includes('row') ? `<p class="mud-article__excerpt">${esc(a.excerpt)}</p>` : ''}
      <div class="mud-meta"><span>${esc(a.author)}</span><time>${esc(a.time)}</time>${a.read ? `<span>${esc(a.read)}</span>` : ''}</div>
    </div>
  </article>`;
}

// A colour-coded section tile: the product-card idea, one identity colour per section.
function sectionTile(s, i) {
  return `
  <a class="nh-tile" href="#" style="--tile: ${s.color}">
    <span class="nh-tile__label">${esc(s.label)}</span>
    <span class="nh-tile__arrow" aria-hidden="true">←</span>
    <img src="${art(i + 40, 600, 400)}" alt="" loading="lazy" />
  </a>`;
}

function page() {
  const today = new Date().toLocaleDateString('ar-EG', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
  return `
  <div class="mud-site nh">
    <a class="mud-skip-link" href="#main">تخطَّ إلى المحتوى</a>
    <div class="mud-reading-progress" data-mud="reading-progress" aria-hidden="true"></div>

    <header class="mud-site-header">
      <div class="mud-topbar mud-container">
        <span>${esc(today)}</span>
        <nav aria-label="روابط سريعة"><a href="#">تسجيل الدخول</a><a href="./">لوحة العرض</a></nav>
      </div>
      <div class="mud-masthead mud-container">
        <button type="button" class="mud-icon-btn mud-nav-toggle" data-mud-nav-toggle aria-controls="site-nav" aria-label="القائمة">${ICON.menu}</button>
        <a class="mud-logo" href="#">${esc(SITE)}</a>
        <div class="mud-masthead__actions">
          <button type="button" class="mud-icon-btn" aria-label="بحث">${ICON.search}</button>
          <button type="button" class="mud-icon-btn mud-theme-toggle" data-mud="theme-toggle" aria-label="الوضع الداكن">${ICON.moon}${ICON.sun}</button>
        </div>
      </div>
      <nav class="mud-mega-nav" id="site-nav" aria-label="الأقسام">
        <ul class="mud-mega-nav__list mud-container">
          ${NAV.map((n) => `<li class="mud-mega-nav__item"><a class="mud-mega-nav__link" href="#">${esc(n)}</a></li>`).join('')}
        </ul>
      </nav>
    </header>

    <div class="mud-ticker" data-mud="ticker" data-speed="60" aria-label="أخبار عاجلة">
      <span class="mud-ticker__label">عاجل</span>
      <div class="mud-ticker__viewport">
        <ul class="mud-ticker__track">${TICKER.map((h) => `<li><a href="#">${esc(h)}</a></li>`).join('')}</ul>
      </div>
      <button type="button" class="mud-ticker__toggle" aria-label="إيقاف الشريط"></button>
    </div>

    <main id="main" class="mud-site-main mud-container">
      <section class="mud-hero-grid nh-hero" aria-label="أهم الأخبار" data-mud-reveal data-mud-reveal-stagger="0.08">
        ${articleCard(STORIES[0], 0, 'mud-article--overlay mud-article--lead')}
        ${STORIES.slice(1).map((a, i) => articleCard(a, i + 1)).join('')}
      </section>

      <section class="mud-section" aria-labelledby="sections-title">
        <div class="mud-section__header"><h2 class="mud-section__title" id="sections-title">الأقسام</h2></div>
        <div class="nh-tiles" data-mud-reveal data-mud-reveal-stagger="0.06">
          ${SECTIONS.map(sectionTile).join('')}
        </div>
      </section>

      <div class="mud-split mud-section" id="latest">
        <section>
          <div class="mud-section__header"><h2 class="mud-section__title">آخر الأخبار</h2><a class="mud-section__more" href="#">كل الأخبار</a></div>
          <div class="mud-card-grid" data-mud-reveal data-mud-reveal-stagger="0.06">
            ${LATEST.map((a, i) => articleCard(a, i + 5)).join('')}
          </div>
        </section>
        <aside>
          <div class="mud-section__header"><h2 class="mud-section__title">الأكثر قراءة</h2></div>
          <ol class="mud-article-list" data-mud-reveal="slide-end">
            ${MOST_READ.map((t) => `<li><article class="mud-article"><div class="mud-article__body"><h3 class="mud-article__title"><a href="#">${esc(t)}</a></h3></div></article></li>`).join('')}
          </ol>
          <div class="nh-newsletter">
            <h2 class="nh-newsletter__title">النشرة البريدية</h2>
            <p>ملخص يومي للأخبار المهمة، يُرسل إلى بريدك.</p>
            <form class="nh-newsletter__form" onsubmit="return false">
              <label class="mud-sr-only" for="nl-email">البريد الإلكتروني</label>
              <input id="nl-email" type="email" placeholder="بريدك الإلكتروني" />
              <button type="submit" class="nh-btn nh-btn--primary">اشترك</button>
            </form>
          </div>
        </aside>
      </div>
    </main>

    <footer class="mud-site-footer">
      <div class="mud-container mud-site-footer__columns">
        <div><a class="mud-logo" href="#">${esc(SITE)}</a><p>أخبار مستقلة، محلية ودولية.</p></div>
        <div><h2>الأقسام</h2><ul>${NAV.slice(1).map((n) => `<li><a href="#">${esc(n)}</a></li>`).join('')}</ul></div>
        <div><h2>عن الصحيفة</h2><ul><li><a href="#">من نحن</a></li><li><a href="#">اتصل بنا</a></li><li><a href="#">الوظائف</a></li></ul></div>
        <div><h2>تابعنا</h2><ul><li><a href="#">النشرة البريدية</a></li><li><a href="#">البودكاست</a></li><li><a href="#">RSS</a></li></ul></div>
      </div>
      <div class="mud-container mud-site-footer__bottom"><span>© ${new Date().getFullYear()} ${esc(SITE)} (محتوى تجريبي)</span><span>مبني بـ MudTail</span></div>
    </footer>
  </div>`;
}

initTheme();
setLocale('ar', { persist: false }); // sets lang="ar" and dir="rtl" and the Arabic fonts
document.getElementById('root').innerHTML = page();
autoInit(document.body);
