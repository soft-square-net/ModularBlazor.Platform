// HERE WeGo: a MudTail plugin that shows a HERE map (HERE Maps JavaScript API 3.1) with markers and events.
//
// It imports nothing: MudTail hands it the API (ctx.mudtail) and GSAP (ctx.gsap), so the same file works when a bundler
// imports it (use(hereWeGo)) and when a page or Blazor loads it at runtime (loadPlugin('./here-wego.plugin.js')).
// The HERE scripts load the first time a map is created, with the key the component is given.
//
//   Component (vanilla JS):  createComponent('here-map', host, { apiKey, center: [31.2357, 30.0444], zoom: 11, markers: [...] }, onEvent)
//   Component (Blazor):      mud.InvokeAsync<IJSObjectReference>("create", "here-map", host, options, dotNetRef)
//   API:                     getPlugin('here-wego').scriptUrls()
//   Handle:                  setCenter(lng, lat, zoom), addMarker({ lng, lat, label }), setStyle('light' | 'dark' | 'auto'), dispose()
//   Events:                  ready, click { lng, lat }, error { message }
//
// Options: apiKey (required; a HERE API key from your project in the HERE developer portal), center [lng, lat], zoom,
// markers [{ lng, lat, label }], style ('auto' follows MudTail's theme), language (labels, e.g. 'ar'), label (the
// accessible name), height (CSS length, default 22rem).
//
// Dark mode here is a CSS filter on the map canvas: HERE's own night style is not used by this prototype.

const VERSION = '3.1';
const BASE = `https://js.api.here.com/v3/${VERSION}`;
/** The scripts the HERE Maps JavaScript API needs, in order (ui and mapevents use core and service). */
export const scriptUrls = () => [
  `${BASE}/mapsjs-core.js`,
  `${BASE}/mapsjs-service.js`,
  `${BASE}/mapsjs-ui.js`,
  `${BASE}/mapsjs-mapevents.js`,
];
const STYLESHEET = `${BASE}/mapsjs-ui.css`;

let loading = null; // one load per page
function loadScript(url) {
  return new Promise((resolve, reject) => {
    const script = document.createElement('script');
    script.src = url;
    script.async = false; // keep the order
    script.dataset.mudPlugin = 'here-wego';
    script.onload = resolve;
    script.onerror = () => reject(new Error(`here-wego: ${url} could not be loaded`));
    document.head.appendChild(script);
  });
}
function loadHere() {
  if (window.H?.service?.Platform) return Promise.resolve(window.H);
  if (!loading) {
    if (!document.querySelector('link[data-mud-plugin="here-wego"]')) {
      const link = document.createElement('link');
      link.rel = 'stylesheet';
      link.href = STYLESHEET;
      link.dataset.mudPlugin = 'here-wego';
      document.head.appendChild(link);
    }
    loading = scriptUrls().reduce((p, url) => p.then(() => loadScript(url)), Promise.resolve())
      .then(() => {
        if (!window.H?.service?.Platform) throw new Error('here-wego: the HERE API loaded without its service');
        return window.H;
      })
      .catch((error) => { loading = null; throw error; });
  }
  return loading;
}

const isDarkTheme = () => typeof document !== 'undefined' && document.documentElement.getAttribute('data-theme') === 'dark';

function lngLat(lng, lat) {
  const x = Number(lng);
  const y = Number(lat);
  if (!Number.isFinite(x) || !Number.isFinite(y) || Math.abs(y) > 90 || Math.abs(x) > 180) {
    throw new Error(`here-map: "${lng}, ${lat}" is not a longitude and latitude`);
  }
  return [x, y];
}

const STYLES_CSS = `
.mud-map { position: relative; display: flex; flex-direction: column; gap: .5rem; min-inline-size: 0; }
.mud-map__canvas { position: relative; inline-size: 100%; block-size: var(--mud-map-height, 22rem); border-radius: var(--mud-default-borderradius);
  overflow: hidden; border: 1px solid var(--mud-map-border); background: var(--mud-map-surface); }
.mud-map__canvas[data-dark="true"] { filter: invert(.92) hue-rotate(180deg); }
.mud-map__status { font-size: .875rem; color: var(--mud-map-caption-fg); margin: 0; }
.mud-map__list { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
.mud-map[data-state="error"] .mud-map__canvas { display: grid; place-items: center; }
`;

export default {
  name: 'here-wego',
  version: '1.0.0',
  description: 'HERE map (HERE Maps JavaScript API 3.1) with markers, a light and dark look and events: a component and an API.',
  requires: { mudtail: '^0.1.0' },

  tokens: {
    'map-border': { light: '#d1d5db', dark: '#374151' },
    'map-surface': { light: '#f3f4f6', dark: '#111827' },
    'map-caption-fg': { light: '#4b5563', dark: '#9ca3af' },
  },
  styles: STYLES_CSS,

  setup(ctx) {
    ctx.component('here-map', (host, opts, emit) => {
      const label = opts.label ?? ctx.t('here-map.label', {}, 'Map');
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
      status.textContent = ctx.t('map.loading', {}, 'Loading the map…');
      const list = document.createElement('ul');
      list.className = 'mud-map__list';
      list.setAttribute('aria-label', ctx.t('map.markers', {}, 'Map markers'));
      root.append(canvas, status, list);
      host?.appendChild(root);

      let H = null;
      let map = null;
      let ui = null;
      let ready = false;
      let disposed = false;
      let styleChoice = opts.style ?? 'auto';
      const markers = [];
      const pending = [];

      const applyStyle = () => {
        const dark = styleChoice === 'dark' || (styleChoice === 'auto' && isDarkTheme());
        canvas.dataset.dark = dark ? 'true' : 'false';
      };
      const renderList = () => {
        list.replaceChildren(...markers.map((m) => {
          const li = document.createElement('li');
          li.textContent = m.label || `${m.lng}, ${m.lat}`;
          return li;
        }));
      };
      const addMarkerNow = (m) => {
        const marker = new H.map.Marker({ lat: m.lat, lng: m.lng });
        marker.setData(m.label ?? '');
        map.addObject(marker);
        markers.push({ ...m, marker });
        renderList();
      };
      const fail = (error) => {
        if (disposed) return;
        root.dataset.state = 'error';
        status.textContent = ctx.t('map.error', {}, 'The map could not be loaded.');
        emit('error', { message: error?.message ?? String(error) });
      };
      const normalizeMarker = (m) => {
        const [lng, lat] = lngLat(m.lng, m.lat);
        return { lng, lat, label: m.label ?? '' };
      };

      const create = async () => {
        try {
          if (!opts.apiKey) throw new Error('here-map: an apiKey is required');
          H = await loadHere();
          if (disposed) return;
          const platform = new H.service.Platform({ apikey: opts.apiKey });
          const layers = platform.createDefaultLayers({ lg: opts.language ?? 'en' });
          const [lng, lat] = lngLat(...(opts.center ?? [0, 20]));
          map = new H.Map(canvas, layers.vector.normal.map, {
            center: { lat, lng },
            zoom: opts.zoom ?? 2,
            pixelRatio: window.devicePixelRatio || 1,
          });
          new H.mapevents.Behavior(new H.mapevents.MapEvents(map));
          ui = H.ui.UI.createDefault(map, layers);
          map.addEventListener('tap', (e) => {
            const p = map.screenToGeo(e.currentPointer.viewportX, e.currentPointer.viewportY);
            emit('click', { lng: p.lng, lat: p.lat });
          });
          applyStyle();
          ready = true;
          status.textContent = '';
          for (const m of pending.splice(0)) addMarkerNow(m);
          for (const m of opts.markers ?? []) addMarkerNow(normalizeMarker(m));
          emit('ready', null);
        } catch (error) {
          fail(error);
        }
      };

      const offTheme = styleChoice === 'auto' ? ctx.on('theme', applyStyle) : () => {};

      create();

      return {
        setCenter(lng, lat, zoom) {
          const [x, y] = lngLat(lng, lat);
          if (!map) return;
          map.setCenter({ lat: y, lng: x });
          if (zoom != null) map.setZoom(zoom);
        },
        addMarker(m) {
          const normalized = normalizeMarker(m);
          if (ready) addMarkerNow(normalized);
          else pending.push(normalized);
          return normalized;
        },
        setStyle(name) {
          styleChoice = name;
          applyStyle();
        },
        getElement: () => root,
        dispose() {
          disposed = true;
          offTheme();
          for (const m of markers) map?.removeObject(m.marker);
          markers.length = 0;
          ui?.dispose?.();
          map?.dispose?.();
          map = null;
          root.remove();
        },
      };
    });

    return {
      /** The scripts the HERE API loads, in order. */
      scriptUrls,
      /** The HERE Maps JavaScript API version. */
      apiVersion: VERSION,
    };
  },
};
