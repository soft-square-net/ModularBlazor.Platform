// Maps prototype: the OpenStreetMap plugin on a page, with light/dark switching and a live event log.
import '../../src/styles/mudtail.scss';
import { initTheme, use, hasPlugin, createComponent, getPlugin } from 'mudtail';
import osmMap from '../plugins/osm-map.plugin.js';

initTheme();
if (!hasPlugin('osm-map')) use(osmMap);

const root = document.getElementById('root');

const CITIES = [
  { label: 'القاهرة', lng: 31.2357, lat: 30.0444, zoom: 10 },
  { label: 'الرياض', lng: 46.6753, lat: 24.7136, zoom: 10 },
  { label: 'دبي', lng: 55.2708, lat: 25.2048, zoom: 10 },
];

root.innerHTML = `
  <main class="mx-auto max-w-5xl p-4 space-y-4">
    <header class="space-y-1">
      <h1 class="text-2xl font-bold">خرائط OpenStreetMap: نموذج أولي</h1>
      <p class="text-sm opacity-75">إضافة MudTail "osm-map": MapLibre GL JS مع بيانات OpenStreetMap من OpenFreeMap. الأسماء العربية تظهر حيث تتوفر في البيانات.</p>
      <div class="flex gap-2 flex-wrap">
        <button id="toggle-theme" type="button" class="btn btn-outlined">تبديل المظهر الفاتح/الداكن</button>
        <button id="toggle-style" type="button" class="btn btn-outlined">نمط الخريطة: تلقائي</button>
      </div>
    </header>
    <section id="maps" class="grid gap-4 md:grid-cols-2"></section>
    <p id="log" role="status" class="text-sm"></p>
  </main>
`;

const log = (text) => { root.querySelector('#log').textContent = text; };
const mapsHost = root.querySelector('#maps');

const handles = CITIES.map((city) => {
  const cell = document.createElement('div');
  mapsHost.appendChild(cell);
  return createComponent('osm-map', cell, {
    center: [city.lng, city.lat],
    zoom: city.zoom,
    label: city.label,
    markers: [{ lng: city.lng, lat: city.lat, label: city.label }],
    height: '18rem',
    style: 'auto',
  }, {
    ready: () => log(`جاهزة: ${city.label}`),
    click: ({ lng, lat }) => log(`نقرة: ${city.label} (${lng.toFixed(4)}, ${lat.toFixed(4)})`),
    error: ({ message }) => log(`خطأ في ${city.label}: ${message}`),
  });
});

let styleMode = 'auto';
root.querySelector('#toggle-theme').addEventListener('click', () => {
  // The plugin follows MudTail's theme: switch the attribute and announce it the way updateTheme() does.
  const dark = document.documentElement.getAttribute('data-theme') !== 'dark';
  if (dark) document.documentElement.setAttribute('data-theme', 'dark');
  else document.documentElement.removeAttribute('data-theme');
  window.dispatchEvent(new CustomEvent('mud-theme-changed', { detail: { mode: dark ? 'dark' : 'light' } }));
});

root.querySelector('#toggle-style').addEventListener('click', (e) => {
  styleMode = styleMode === 'auto' ? 'dark' : styleMode === 'dark' ? 'positron' : 'auto';
  for (const h of handles) h.setStyle(styleMode);
  e.currentTarget.textContent = `نمط الخريطة: ${styleMode === 'auto' ? 'تلقائي' : styleMode === 'dark' ? 'داكن' : 'فاتح'}`;
});

// The plugin's API: the style documents it uses.
log(`OpenFreeMap: ${getPlugin('osm-map').styleUrl('positron')}`);
