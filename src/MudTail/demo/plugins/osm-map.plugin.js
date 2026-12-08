// OpenStreetMap map: a MudTail plugin that shows an interactive map with MapLibre GL JS and OpenStreetMap-based
// vector tiles from OpenFreeMap (free, no API key). Prototype: see the notes in the README of the branch.
//
// It imports nothing: MudTail hands it the API (ctx.mudtail) and GSAP (ctx.gsap), so the same file works when a bundler
// imports it (use(osmMap)) and when a page or Blazor loads it at runtime (loadPlugin('./osm-map.plugin.js')).
// MapLibre itself is loaded the first time a map is created, from jsDelivr, so pages without a map never download it.
//
//   Component (vanilla JS):  createComponent('osm-map', host, { center: [31.2357, 30.0444], zoom: 11, markers: [...] }, onEvent)
//   Component (Blazor):      mud.InvokeAsync<IJSObjectReference>("create", "osm-map", host, options, dotNetRef)
//   API:                     getPlugin('osm-map').styleUrl('dark')
//   Handle:                  setCenter(lng, lat, zoom), addMarker({ lng, lat, label }), setStyle('positron' | 'dark' | 'auto'), dispose()
//   Events:                  ready, click { lng, lat }, error { message }
//
// Options: center [lng, lat], zoom, markers [{ lng, lat, label }], style ('auto' follows MudTail's theme), label (the
// accessible name of the map), height (CSS length, default 22rem).

/** MapLibre GL JS release loaded from jsDelivr (ES module build). Pinned: change it on purpose, after checking the changelog. */
export const MAPLIBRE_VERSION = '6.21.0';
const MAPLIBRE_MODULE = `https://cdn.jsdelivr.net/npm/maplibre-gl@${MAPLIBRE_VERSION}/+esm`;
const MAPLIBRE_CSS = `https://cdn.jsdelivr.net/npm/maplibre-gl@${MAPLIBRE_VERSION}/dist/maplibre-gl.css`;

/** OpenFreeMap style documents (OpenMapTiles schema, OpenStreetMap data). Light and dark, both free, no key. */
export const STYLES = {
  positron: 'https://tiles.openfreemap.org/styles/positron',
  dark: 'https://tiles.openfreemap.org/styles/dark',
};

let maplibre = null; // the loaded module (or a pending promise), shared by every map on the page
function loadMapLibre(moduleUrl) {
  if (!maplibre) {
    maplibre = import(/* @vite-ignore */ moduleUrl).catch((error) => {
      maplibre = null; // allow a retry on the next map
      throw error;
    });
  }
  return maplibre;
}

let cssInjected = false;
function ensureMapLibreCss() {
  if (cssInjected || typeof document === 'undefined') return;
  if (document.querySelector('link[data-mud-plugin="osm-map"]')) { cssInjected = true; return; }
  const link = document.createElement('link');
  link.rel = 'stylesheet';
  link.href = MAPLIBRE_CSS;
  link.dataset.mudPlugin = 'osm-map';
  document.head.appendChild(link);
  cssInjected = true;
}

const isDarkTheme = () => typeof document !== 'undefined' && document.documentElement.getAttribute('data-theme') === 'dark';

/** Check a lng/lat pair; throws on values a map cannot show. */
function lngLat(lng, lat) {
  const x = Number(lng);
  const y = Number(lat);
  if (!Number.isFinite(x) || !Number.isFinite(y) || Math.abs(y) > 90 || Math.abs(x) > 180) {
    throw new Error(`osm-map: "${lng}, ${lat}" is not a longitude and latitude`);
  }
  return [x, y];
}

const STYLES_CSS = `
.mud-map { position: relative; display: flex; flex-direction: column; gap: .5rem; min-inline-size: 0; }
.mud-map__canvas { position: relative; inline-size: 100%; block-size: var(--mud-map-height, 22rem); border-radius: var(--mud-default-borderradius);
  overflow: hidden; border: 1px solid var(--mud-map-border); background: var(--mud-map-surface); }
.mud-map__status { font-size: .875rem; color: var(--mud-map-caption-fg); }
.mud-map__list { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
.mud-map[data-state="error"] .mud-map__canvas { display: grid; place-items: center; }
`;

export default {
  name: 'osm-map',
  version: '1.0.0',
  description: 'Interactive map on OpenStreetMap data (MapLibre GL JS, OpenFreeMap tiles): a component with markers and events.',
  requires: { mudtail: '^0.1.0' },

  tokens: {
    'map-border': { light: '#d1d5db', dark: '#374151' },
    'map-surface': { light: '#f3f4f6', dark: '#111827' },
    'map-caption-fg': { light: '#4b5563', dark: '#9ca3af' },
  },
  styles: STYLES_CSS,
  messages: {
    ar: {
      'osm-map.loading': 'جارٍ تحميل الخريطة…',
      'osm-map.error': 'تعذّر تحميل الخريطة.',
      'osm-map.markers': 'العلامات على الخريطة',
    },
  },

  setup(ctx) {
    const { mudtail } = ctx;

    /** The style URL for 'positron' | 'dark' (a full URL is returned unchanged). */
    const styleUrl = (name) => (String(name).startsWith('http') ? name : (STYLES[name] ?? STYLES.positron));

    ctx.component('osm-map', (host, opts, emit) => {
      const label = opts.label ?? ctx.t('osm-map.label', {}, 'Map');
      const root = document.createElement('div');
      root.className = 'mud-map';
      root.setAttribute('role', 'region');
      root.setAttribute('aria-label', label);
      if (opts.height) root.style.setProperty('--mud-map-height', opts.height);

      const canvas = document.createElement('div');
      canvas.className = 'mud-map__canvas';
      const status = document.createElement('p');
      status.className = 'mud-map__status';
      status.setAttribute('role', 'status');
      status.textContent = ctx.t('osm-map.loading', {}, 'Loading the map…');
      const list = document.createElement('ul');
      list.className = 'mud-map__list';
      list.setAttribute('aria-label', ctx.t('osm-map.markers', {}, 'Map markers'));
      root.append(canvas, status, list);
      host?.appendChild(root);

      let map = null;
      let disposed = false;
      let styleChoice = opts.style ?? 'auto';
      const markers = new Set();
      const pending = [];
      let libraryRef = null;

      const resolvedStyle = () => (styleChoice === 'auto' ? (isDarkTheme() ? 'dark' : 'positron') : styleChoice);
      const renderList = () => {
        list.replaceChildren(...[...markers].map((m) => {
          const li = document.createElement('li');
          li.textContent = m.label ?? `${m.lng}, ${m.lat}`;
          return li;
        }));
      };
      const addMarkerNow = (m) => {
        if (!libraryRef || !map) return;
        const el = new libraryRef.Marker({ color: '#2563eb' }).setLngLat([m.lng, m.lat]).addTo(map);
        m.marker = el;
        markers.add(m);
        renderList();
      };

      const fail = (error) => {
        if (disposed) return;
        const message = error?.message ?? String(error);
        root.dataset.state = 'error';
        status.textContent = ctx.t('osm-map.error', {}, 'The map could not be loaded.');
        emit('error', { message });
      };

      const create = async () => {
        try {
          ensureMapLibreCss();
          const lib = await loadMapLibre(MAPLIBRE_MODULE);
          if (disposed) return;
          libraryRef = lib;
          const [lng, lat] = lngLat(...(opts.center ?? [0, 20]));
          map = new lib.Map({
            container: canvas,
            style: styleUrl(resolvedStyle()),
            center: [lng, lat],
            zoom: opts.zoom ?? 2,
          });
          map.addControl(new lib.NavigationControl({ showCompass: false }), 'top-right');
          map.on('error', (e) => fail(e?.error ?? e));
          map.once('load', () => {
            if (disposed) return;
            status.textContent = '';
            for (const m of pending.splice(0)) addMarkerNow(m);
            for (const m of opts.markers ?? []) addMarkerNow(normalizeMarker(m));
            emit('ready', null);
          });
          map.on('click', (e) => emit('click', { lng: e.lngLat.lng, lat: e.lngLat.lat }));
        } catch (error) {
          fail(error);
        }
      };

      const normalizeMarker = (m) => {
        const [lng, lat] = lngLat(m.lng, m.lat);
        return { lng, lat, label: m.label ?? '' };
      };

      // Follow MudTail's theme when the style is 'auto'.
      const offTheme = styleChoice === 'auto'
        ? ctx.on('theme', () => { if (map) map.setStyle(styleUrl(resolvedStyle())); })
        : () => {};

      create();

      return {
        /** Moves the view. */
        setCenter(lng, lat, zoom) {
          const [x, y] = lngLat(lng, lat);
          if (map) map.easeTo({ center: [x, y], zoom: zoom ?? map.getZoom() });
        },
        /** Adds a marker; before the map has loaded it is added when it does. */
        addMarker(m) {
          const normalized = normalizeMarker(m);
          if (map && libraryRef && map.loaded()) addMarkerNow(normalized);
          else pending.push(normalized);
          return normalized;
        },
        /** 'positron' | 'dark' | 'auto'. */
        setStyle(name) {
          styleChoice = name;
          if (map) map.setStyle(styleUrl(resolvedStyle()));
        },
        getElement: () => root,
        dispose() {
          disposed = true;
          offTheme();
          for (const m of markers) m.marker?.remove();
          markers.clear();
          map?.remove();
          map = null;
          root.remove();
        },
      };
    });

    return {
      /** The style document for 'positron' or 'dark'. */
      styleUrl,
      /** The MapLibre version this plugin loads. */
      mapLibreVersion: MAPLIBRE_VERSION,
    };
  },
};
