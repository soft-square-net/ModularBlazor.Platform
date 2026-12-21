// MudTail Video demo: the player with a sample ad plan (pre-roll pod, two mid-rolls, an overlay, a post-roll), and
// the ad-break editor, created the way a Blazor page would (createComponent / create()).
//   ?src=<video url> plays another video;  ?tab=editor opens the editor;  ?ads=google plays Google's sample ads (IMA).
import '../i18n/index.js'; // first: sets the language (and direction) before anything renders
import '../../src/styles/mudtail.scss';
import '../styles/demo.css';
import { initTheme, use, createComponent } from 'mudtail';
import video from 'mudtail/video';
import { languageButton } from '../i18n/index.js';
import { SOURCES, AD_VIDEO, adImage, samplePlan, googlePlan } from './sample.js';

initTheme();
use(video);

const params = new URLSearchParams(location.search);
const SRC = params.get('src') || SOURCES[params.get('kind') ?? 'hls'] || SOURCES.hls;
const POSTER = undefined;
const img = adImage;
const GOOGLE = params.get('ads') === 'google';
const plan = GOOGLE ? googlePlan() : samplePlan();

const root = document.getElementById('root');
root.innerHTML = `
  <header class="flex items-center gap-3 px-4 py-3 border-b" style="border-color:var(--mud-palette-lines-default);background:var(--mud-palette-surface)">
    <strong class="text-lg" data-i18n>MudTail Video</strong>
    <nav class="flex gap-2" role="tablist">
      <button type="button" role="tab" data-tab="player" class="mud-vedit__btn" data-i18n>Player</button>
      <button type="button" role="tab" data-tab="editor" class="mud-vedit__btn" data-i18n>Ad-break editor</button>
    </nav>
    <span class="flex-1"></span>
    <span data-lang></span>
  </header>
  <main data-pane="player" class="mx-auto p-4" style="max-width:960px">
    <div data-host="player"></div>
    <p class="mt-3 text-sm" style="color:var(--mud-palette-text-secondary)" data-i18n>${GOOGLE ? 'Google\'s public test ads, played by its IMA SDK: a skippable ad first, and at 0:20 a tag with no ad, so our own ad stands in. Events are logged below.' : 'A pre-roll pod (skippable after 3 s, then a non-skippable ad), an overlay at 0:25, a video ad at 0:45, an HTML card halfway and a post-roll. Events are logged below; nothing is sent anywhere (no reportUrl, no consent).'}</p>
    <div class="flex gap-2 my-2">
      <button type="button" class="mud-vedit__btn" data-act="break" data-i18n>Play a break now (live "Go to break")</button>
      <button type="button" class="mud-vedit__btn" data-act="clear" data-i18n>Clear log</button>
      <span class="flex-1"></span>
      <a class="mud-vedit__btn" href="?kind=hls">HLS</a><a class="mud-vedit__btn" href="?kind=dash">DASH</a><a class="mud-vedit__btn" href="?kind=mp4">MP4 (10 s)</a><a class="mud-vedit__btn" href="?ads=google">Google ads</a>
    </div>
    <ol data-log class="text-xs font-mono" style="max-height:220px;overflow:auto;color:var(--mud-palette-text-secondary)"></ol>
  </main>
  <main data-pane="editor" hidden style="height:calc(100vh - 58px)"><div data-host="editor" style="height:100%"></div></main>`;
root.querySelector('[data-lang]').append(languageButton('mud-vedit__btn'));

const log = root.querySelector('[data-log]');
const write = (name, payload) => {
  const li = document.createElement('li');
  li.textContent = `${new Date().toLocaleTimeString()}  ${name}  ${JSON.stringify(payload)}`;
  log.prepend(li);
};

const player = createComponent('video-player', root.querySelector('[data-host="player"]'), {
  src: SRC, poster: POSTER, title: 'Sample stream', adPlan: plan, autoplay: 'none', consent: { ads: GOOGLE && !params.has('noconsent') },
}, { ad: (p) => write('ad', p), ready: (p) => write('ready', p), play: (p) => write('play', p), pause: (p) => write('pause', p), ended: (p) => write('ended', p), error: (p) => write('error', p) });

let editor = null;
function showTab(tab) {
  for (const b of root.querySelectorAll('[data-tab]')) b.setAttribute('aria-selected', String(b.dataset.tab === tab));
  for (const p of root.querySelectorAll('[data-pane]')) p.hidden = p.dataset.pane !== tab;
  if (tab === 'editor') {
    player.pause();
    editor ??= createComponent('video-ad-editor', root.querySelector('[data-host="editor"]'), {
      video: SRC, poster: POSTER, plan, title: 'Sample stream', mediaPicker: true,
    }, {
      save: ({ json }) => { console.info('[demo] save: a Blazor page would POST this plan to the Ads Server\n', json); alert('Saved. The plan JSON is in the console.'); },
      // A Blazor page opens the Media library here and answers with completePick(requestId, media).
      pickmedia: ({ requestId, accept }) => {
        const url = prompt(`Media library stand-in (${accept}): paste a URL`, accept.startsWith('video') ? AD_VIDEO : img('sponsor-two.svg'));
        editor.completePick(requestId, url ? { url, alt: 'Picked from the library' } : null);
      },
      error: ({ message }) => console.warn('[demo] editor:', message),
    });
  }
  const q = new URLSearchParams(location.search); if (tab === 'editor') q.set('tab', 'editor'); else q.delete('tab');
  history.replaceState(null, '', `${location.pathname}${q.size ? `?${q}` : ''}`);
}
root.addEventListener('click', (e) => {
  const tab = e.target.closest('[data-tab]')?.dataset.tab;
  if (tab) showTab(tab);
  const act = e.target.closest('[data-act]')?.dataset.act;
  if (act === 'clear') log.replaceChildren();
  if (act === 'break') player.playBreak({ id: `live-${Date.now()}`, ads: [{ id: 'live1', type: 'image', src: img('sponsor-two.svg'), alt: 'Live break ad', duration: 4, skipAfter: null }] });
});
showTab(params.get('tab') === 'editor' ? 'editor' : 'player');

window.mudVideo = { player, get editor() { return editor; } };
