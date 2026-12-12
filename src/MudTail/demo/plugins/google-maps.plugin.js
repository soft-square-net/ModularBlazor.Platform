// Google Maps: a MudTail plugin that shows a Google map (Maps JavaScript API) with markers and events.
//
// It imports nothing: MudTail hands it the API (ctx.mudtail) and GSAP (ctx.gsap), so the same file works when a bundler
// imports it (use(googleMaps)) and when a page or Blazor loads it at runtime (loadPlugin('./google-maps.plugin.js')).
// The Maps JavaScript API is loaded the first time a map is created, with the key the component is given.
//
//   Component (vanilla JS):  createComponent('google-map', host, { apiKey, center: [31.2357, 30.0444], zoom: 11, markers: [...] }, onEvent)
//   Component (Blazor):      mud.InvokeAsync<IJSObjectReference>("create", "google-map", host, options, dotNetRef)
//   API:                     getPlugin('google-maps').scriptUrl(key)
//   Handle:                  setCenter(lng, lat, zoom), addMarker({ lng, lat, label }), setStyle('light' | 'dark' | 'auto'), dispose()
//   Events:                  ready, click { lng, lat }, error { message }
//
// Options: apiKey (required; a Maps JavaScript API key, restricted to your sites), center [lng, lat], zoom, markers
// [{ lng, lat, label }], style ('auto' follows MudTail's theme), language (e.g. 'ar', labels follow it), label (the
// accessible name of the map), height (CSS length, default 22rem).
//
// The key is sent to Google's script URL only; nothing here stores it. Google bills map loads on the project that owns the key.

/** The Maps JavaScript API script for a key. Loaded once per page and language. */
export const scriptUrl = (key, language = 'en') =>
  `https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(key)}&v=weekly&language=${encodeURIComponent(language)}`;

let loading = null; // one load for the page (per key and language)
let loadedKey = null;
function loadGoogleMaps(key, language) {
  if (typeof window === 'undefined') return Promise.reject(new Error('google-maps: needs a browser'));
  if (window.google?.maps && loadedKey === `${key}|${language}`) return Promise.resolve(window.google.maps);
  if (loading && loadedKey === `${key}|${language}`) return loading;
  if (window.google?.maps && loadedKey && loadedKey !== `${key}|${language}`) {
    return Promise.reject(new Error('google-maps: a page can load the Maps script once; use the same key and language for every map'));
  }
  loadedKey = `${key}|${language}`;
  loading = new Promise((resolve, reject) => {
    const script = document.createElement('script');
    script.src = scriptUrl(key, language);
    script.async = true;
    script.dataset.mudPlugin = 'google-maps';
    script.onload = () => (window.google?.maps ? resolve(window.google.maps) : reject(new Error('google-maps: the script loaded without the Maps API')));
    script.onerror = () => { loading = null; loadedKey = null; reject(new Error('google-maps: the Maps script could not be loaded')); };
    document.head.appendChild(script);
  });
  return loading;
}

/** Light and dark map styles (the standard JSON style format). Dark is used when MudTail's theme is dark. */
const DARK_STYLE = [
  { elementType: 'geometry', stylers: [{ color: '#1d2433' }] },
  { elementType: 'labels.text.fill', stylers: [{ color: '#c4cad6' }] },
  { elementType: 'labels.text.stroke', stylers: [{ color: '#1d2433' }] },
  { featureType: 'water', elementType: 'geometry', stylers: [{ color: '#0f1624' }] },
  { featureType: 'road', elementType: 'geometry', stylers: [{ color: '#2f3a4f' }] },
  { featureType: 'poi', stylers: [{ visibility: 'off' }] },
];

const isDarkTheme = () => typeof document !== 'undefined' && document.documentElement.getAttribute('data-theme') === 'dark';

function lngLat(lng, lat) {
  const x = Number(lng);
  const y = Number(lat);
  if (!Number.isFinite(x) || !Number.isFinite(y) || Math.abs(y) > 90 || Math.abs(x) > 180) {
    throw new Error(`google-map: "${lng}, ${lat}" is not a longitude and latitude`);
  }
  return [x, y];
}

const STYLES_CSS = `
.mud-map { position: relative; display: flex; flex-direction: column; gap: .5rem; min-inline-size: 0; }
.mud-map__canvas { position: relative; inline-size: 100%; block-size: var(--mud-map-height, 22rem); border-radius: var(--mud-default-borderradius);
  overflow: hidden; border: 1px solid var(--mud-map-border); background: var(--mud-map-surface); }
.mud-map__status { font-size: .875rem; color: var(--mud-map-caption-fg); margin: 0; }
.mud-map__list { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
.mud-map[data-state="error"] .mud-map__canvas { display: grid; place-items: center; }
`;

export default {
  name: 'google-maps',
  version: '1.0.0',
  description: 'Google map (Maps JavaScript API) with markers, a light and dark style and events: a component and an API.',
  requires: { mudtail: '^0.1.0' },

  tokens: {
    'map-border': { light: '#d1d5db', dark: '#374151' },
    'map-surface': { light: '#f3f4f6', dark: '#111827' },
    'map-caption-fg': { light: '#4b5563', dark: '#9ca3af' },
  },
  styles: STYLES_CSS,

  setup(ctx) {
    ctx.component('google-map', (host, opts, emit) => {
      const label = opts.label ?? ctx.t('google-map.label', {}, 'Map');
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

      let map = null;
      let disposed = false;
      let ready = false;
      let styleChoice = opts.style ?? 'auto';
      const markers = [];
      const pending = [];
      let gm = null;

      const renderList = () => {
        list.replaceChildren(...markers.map((m) => {
          const li = document.createElement('li');
          li.textContent = m.label || `${m.lng}, ${m.lat}`;
          return li;
        }));
      };
      const styleFor = () => {
        const dark = styleChoice === 'dark' || (styleChoice === 'auto' && isDarkTheme());
        return dark ? DARK_STYLE : [];
      };
      const addMarkerNow = (m) => {
        const marker = new gm.Marker({ map, position: { lat: m.lat, lng: m.lng }, title: m.label ?? '' });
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
          if (!opts.apiKey) throw new Error('google-map: an apiKey is required');
          gm = await loadGoogleMaps(opts.apiKey, opts.language ?? 'en');
          if (disposed) return;
          const [lng, lat] = lngLat(...(opts.center ?? [0, 20]));
          map = new gm.Map(canvas, {
            center: { lat, lng },
            zoom: opts.zoom ?? 2,
            styles: styleFor(),
            disableDefaultUI: false,
            mapTypeControl: false,
            streetViewControl: false,
            fullscreenControl: true,
          });
          map.addListener('click', (e) => { if (e.latLng) emit('click', { lng: e.latLng.lng(), lat: e.latLng.lat() }); });
          gm.event.addListenerOnce(map, 'idle', () => {
            if (disposed) return;
            ready = true;
            status.textContent = '';
            for (const m of pending.splice(0)) addMarkerNow(m);
            for (const m of opts.markers ?? []) addMarkerNow(normalizeMarker(m));
            emit('ready', null);
          });
        } catch (error) {
          fail(error);
        }
      };

      const offTheme = styleChoice === 'auto'
        ? ctx.on('theme', () => { if (map) map.setOptions({ styles: styleFor() }); })
        : () => {};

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
          if (map) map.setOptions({ styles: styleFor() });
        },
        getElement: () => root,
        dispose() {
          disposed = true;
          offTheme();
          for (const m of markers) m.marker?.setMap(null);
          markers.length = 0;
          map = null;
          root.remove();
        },
      };
    });

    return {
      /** The script URL for a key and language (the key is part of it; do not log it). */
      scriptUrl,
    };
  },
};
