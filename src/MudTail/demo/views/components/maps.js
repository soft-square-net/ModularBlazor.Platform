// Components ▸ Plugins ▸ Maps: three map plugins with the same options and events (Google Maps, HERE WeGo, OpenStreetMap).
import { use, hasPlugin, createComponent, t } from 'mudtail';
import googleMaps from '../../plugins/google-maps.plugin.js';
import hereWeGo from '../../plugins/here-wego.plugin.js';
import osmMap from '../../plugins/osm-map.plugin.js';
import { componentPage, esc } from './page.js';

const CITIES = [
  { label: 'القاهرة', lng: 31.2357, lat: 30.0444, zoom: 10 },
  { label: 'الرياض', lng: 46.6753, lat: 24.7136, zoom: 9 },
  { label: 'دبي', lng: 55.2708, lat: 25.2048, zoom: 10 },
];

const ensure = (name, plugin) => { if (!hasPlugin(name)) use(plugin); };

/** A status line for a map's events (role=status, so screen readers hear them). */
function statusLine() {
  const p = document.createElement('p');
  p.className = 'cp-tree-log';
  p.setAttribute('role', 'status');
  p.textContent = t('demo.maps.waiting', {}, 'Events appear here.');
  return p;
}

/** A key field for the provider that needs one. The key is kept in this field only: nothing is stored or sent elsewhere. */
function keyField(label) {
  const wrap = document.createElement('label');
  wrap.className = 'cp-row';
  wrap.style.alignItems = 'center';
  wrap.innerHTML = `<span>${esc(label)}</span>`;
  const input = document.createElement('input');
  input.type = 'password';
  input.autocomplete = 'off';
  input.spellcheck = false;
  input.size = 40;
  input.placeholder = 'API key';
  wrap.appendChild(input);
  return { wrap, input };
}

/** Mounts one map per city with a key from the field; shows a hint until a key is typed. */
function mountProvider(el, { name, plugin, type, keyLabel, hint, needsKey = true }) {
  ensure(name, plugin);
  const status = statusLine();
  const stage = document.createElement('div');
  stage.className = 'cp-row';
  stage.style.alignItems = 'flex-start';
  let handles = [];

  const build = (apiKey) => {
    for (const h of handles) h.dispose();
    handles = [];
    stage.replaceChildren();
    if (needsKey && !apiKey) {
      status.textContent = hint;
      return;
    }
    for (const city of CITIES) {
      const host = document.createElement('div');
      host.style.inlineSize = 'min(100%, 22rem)';
      stage.appendChild(host);
      handles.push(createComponent(type, host, {
        ...(needsKey ? { apiKey } : {}),
        center: [city.lng, city.lat],
        zoom: city.zoom,
        label: city.label,
        markers: [{ lng: city.lng, lat: city.lat, label: city.label }],
        height: '16rem',
        style: 'auto',
        language: 'ar',
      }, {
        ready: () => { status.textContent = t('demo.maps.ready', { label: city.label }, 'Ready: {label}'); },
        click: ({ lng, lat }) => { status.textContent = `${city.label}: ${lng.toFixed(4)}, ${lat.toFixed(4)}`; },
        error: ({ message }) => { status.textContent = `${city.label}: ${message}`; },
      }));
    }
  };

  if (needsKey) {
    const { wrap, input } = keyField(keyLabel);
    const apply = document.createElement('button');
    apply.type = 'button';
    apply.className = 'btn btn-outlined';
    apply.textContent = t('demo.maps.showMaps', {}, 'Show maps');
    apply.addEventListener('click', () => build(input.value.trim()));
    wrap.appendChild(apply);
    el.append(wrap, stage, status);
  } else {
    el.append(stage, status);
    build(null);
  }
  return () => { for (const h of handles) h.dispose(); };
}

const mountGoogle = (el) => mountProvider(el, {
  name: 'google-maps', plugin: googleMaps, type: 'google-map',
  keyLabel: 'Google Maps API key',
  hint: t('demo.maps.googleHint', {}, 'Type a Maps JavaScript API key from your Google Cloud project, then choose Show maps.'),
});

const mountHere = (el) => mountProvider(el, {
  name: 'here-wego', plugin: hereWeGo, type: 'here-map',
  keyLabel: 'HERE API key',
  hint: t('demo.maps.hereHint', {}, 'Type a HERE API key from the HERE developer portal, then choose Show maps.'),
});

const mountOsm = (el) => mountProvider(el, {
  name: 'osm-map', plugin: osmMap, type: 'osm-map',
  needsKey: false,
});

export const MAPS_PAGE = {
  id: 'maps', label: 'Maps', icon: 'globe',
  render: () => componentPage({
    title: 'Maps', trail: ['Components', 'Plugins'], kinds: ['Plugin', 'JS', 'Blazor'],
    lead: 'Three map plugins with the same options and events: <code>google-maps</code> (Google Maps JavaScript API), <code>here-wego</code> (HERE Maps JavaScript API 3.1) and <code>osm-map</code> (MapLibre GL JS with OpenStreetMap-based tiles from OpenFreeMap, no key). Each plugin lives in <code>demo/plugins/</code>. Keys are typed into the field on this page and are not stored; Google and HERE bill map loads on the account that owns the key.',
    examples: [
      {
        title: 'Google Maps',
        description: 'Maps JavaScript API. Markers, click events, and a dark style when MudTail\'s theme is dark. Labels follow <code>language: \'ar\'</code>.',
        code: `
          import { use, createComponent } from 'mudtail';
          import googleMaps from './plugins/google-maps.plugin.js';

          use(googleMaps);
          const map = createComponent('google-map', host, {
            apiKey: GOOGLE_MAPS_KEY,        // from your server or build, never in the page source
            center: [31.2357, 30.0444], zoom: 10,
            markers: [{ lng: 31.2357, lat: 30.0444, label: 'القاهرة' }],
            language: 'ar',
          }, { ready: () => …, click: ({ lng, lat }) => …, error: ({ message }) => … });
          map.dispose();`,
        mount: mountGoogle,
      },
      {
        title: 'HERE WeGo',
        description: 'HERE Maps JavaScript API 3.1. Same options and events; the dark look is a CSS filter in this prototype.',
        code: `
          import { use, createComponent } from 'mudtail';
          import hereWeGo from './plugins/here-wego.plugin.js';

          use(hereWeGo);
          const map = createComponent('here-map', host, { apiKey: HERE_API_KEY, center: [46.6753, 24.7136], zoom: 9, language: 'ar' }, { ready: () => … });`,
        mount: mountHere,
      },
      {
        title: 'OpenStreetMap',
        description: 'MapLibre GL JS with OpenFreeMap tiles (OpenStreetMap data). Free and keyless; the light and dark styles follow MudTail\'s theme.',
        code: `
          import { use, createComponent } from 'mudtail';
          import osmMap from './plugins/osm-map.plugin.js';

          use(osmMap);
          const map = createComponent('osm-map', host, { center: [55.2708, 25.2048], zoom: 10, markers: [{ lng: 55.2708, lat: 25.2048, label: 'دبي' }] });`,
        mount: mountOsm,
      },
    ],
    api: [
      { title: 'Options (all three)', rows: [
        ['apiKey', 'Google Maps and HERE only. Required there; the map shows an error without it.'],
        ['center, zoom', '<code>[lng, lat]</code> and the zoom level.'],
        ['markers', '<code>[{ lng, lat, label }]</code>: markers with a text list for screen readers.'],
        ['style', '<code>\'auto\'</code> follows MudTail\'s theme; <code>\'light\'</code> or <code>\'dark\'</code> force one.'],
        ['language', 'Labels, e.g. <code>\'ar\'</code>. Google and HERE support it; OpenStreetMap labels depend on the data (see the notes).'],
        ['label, height', 'The accessible name of the map; a CSS length for its height.'],
      ] },
      { title: 'Events and handle', rows: [
        ['ready', 'Once the map is shown (HERE: once created; tiles may still load).'],
        ['click { lng, lat }', 'A tap or click on the map.'],
        ['error { message }', 'No key, a failed script, or invalid coordinates.'],
        ['setCenter(lng, lat, zoom), addMarker(m), setStyle(name), dispose()', 'Move the view, add a marker, change the style, remove the map.'],
      ] },
      { title: 'Plugins', rows: [
        ['use(googleMaps) / use(hereWeGo) / use(osmMap)', 'Install the provider you need; each has its own component name.'],
        ['getPlugin(\'google-maps\').scriptUrl(key)', 'The Maps script URL for a key (never log the key).'],
        ['getPlugin(\'here-wego\').scriptUrls()', 'The HERE scripts loaded in order.'],
        ['getPlugin(\'osm-map\').styleUrl(name)', 'The OpenFreeMap style document for \'positron\' or \'dark\'.'],
      ] },
    ],
  }),
};
