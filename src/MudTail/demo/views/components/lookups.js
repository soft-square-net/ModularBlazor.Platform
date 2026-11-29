// Components ▸ Forms ▸ Lookups: MudTail's remote autocomplete over a lookup, and how the Blazor lookup components use it.
// The demo has no server, so every live example searches a fake lookup in this file: same page shape, same paging,
// a short delay, and the abort signal honoured. In an app the same calls go to /api/{prefix}/lookups/{name}.
import { createAutocomplete, getIconSvg } from 'mudtail';
import { componentPage, esc } from './page.js';

const TRAIL = ['Components', 'Forms'];

// ---- the fake lookups -----------------------------------------------------------------------------------------------

const COUNTRIES = [
  { key: 'eg', text: 'Egypt' }, { key: 'jo', text: 'Jordan' }, { key: 'ae', text: 'United Arab Emirates' },
  { key: 'fr', text: 'France' }, { key: 'jp', text: 'Japan' }, { key: 'br', text: 'Brazil' },
];
const CITIES = [
  ['eg', 'Cairo'], ['eg', 'Alexandria'], ['eg', 'Giza'], ['eg', 'Luxor'], ['eg', 'Aswan'],
  ['jo', 'Amman'], ['jo', 'Irbid'], ['jo', 'Aqaba'],
  ['ae', 'Dubai'], ['ae', 'Abu Dhabi'], ['ae', 'Sharjah'],
  ['fr', 'Paris'], ['fr', 'Lyon'], ['fr', 'Marseille'],
  ['jp', 'Tokyo'], ['jp', 'Osaka'], ['jp', 'Kyoto'],
  ['br', 'São Paulo'], ['br', 'Rio de Janeiro'],
].map(([parentKey, text], i) => ({ key: `c${i + 1}`, text, parentKey }));

// A tree (Hierarchy in a lookup definition): sections › desks › beats.
const SECTIONS = [
  { key: '1', text: 'News' }, { key: '2', text: 'Sports' }, { key: '3', text: 'Culture' },
  { key: '11', text: 'Local', parentKey: '1' }, { key: '12', text: 'World', parentKey: '1' }, { key: '13', text: 'Politics', parentKey: '1' },
  { key: '21', text: 'Football', parentKey: '2' }, { key: '22', text: 'Tennis', parentKey: '2' },
  { key: '31', text: 'Books', parentKey: '3' }, { key: '32', text: 'Cinema', parentKey: '3' },
  { key: '111', text: 'Cairo', parentKey: '11' }, { key: '112', text: 'Delta', parentKey: '11' },
  { key: '121', text: 'Middle East', parentKey: '12' }, { key: '122', text: 'Europe', parentKey: '12' },
  { key: '211', text: 'Premier League', parentKey: '21' }, { key: '212', text: 'Egyptian League', parentKey: '21' },
];
for (const s of SECTIONS) s.hasChildren = SECTIONS.some((c) => c.parentKey === s.key);

const KINDS = ['Gear', 'Widget', 'Cable', 'Sensor'];
const STOCK = Array.from({ length: 120 }, (_, i) => {
  const kind = KINDS[i % KINDS.length];
  const sku = `SKU-${String(1001 + i)}`;
  return { key: String(i + 1), text: `${sku} · ${kind} ${Math.floor(i / 4) + 1}`, extra: { Kind: kind, Price: String(5 + ((i * 37) % 200)) } };
});

/**
 * A fake lookup: what the server does for GET /api/{prefix}/lookups/{name}?q&parent&skip&take and
 * POST …/query (filters, total), in memory, after a short delay. Rejects with an AbortError when aborted.
 */
function fakeLookup(rows, { tree = false } = {}) {
  return (q, { skip = 0, take = 20, signal, parent, filters = [], includeTotal = false } = {}) => new Promise((resolve, reject) => {
    const timer = setTimeout(() => {
      const text = (q ?? '').trim().toLowerCase();
      let found = rows;
      if (parent !== undefined) found = found.filter((r) => (r.parentKey ?? null) === parent);
      else if (tree) found = found.filter((r) => !r.parentKey); // a tree with no parent lists its roots
      if (text) found = found.filter((r) => r.text.toLowerCase().includes(text));
      for (const f of filters) found = found.filter((r) => matches(r.extra?.[f.field], f));
      const page = found.slice(skip, skip + take);
      resolve({ items: page, hasMore: skip + take < found.length, total: includeTotal ? found.length : undefined });
    }, 350);
    signal?.addEventListener('abort', () => { clearTimeout(timer); reject(new DOMException('Aborted', 'AbortError')); }, { once: true });
  });
}

function matches(value, { op, value: v, values }) {
  const n = Number(value);
  switch (op) {
    case 'eq': return value === v;
    case 'ne': return value !== v;
    case 'in': return values.includes(value);
    case 'gt': return n > Number(v);
    case 'lt': return n < Number(v);
    case 'between': return n >= Number(values[0]) && n <= Number(values[1]);
    default: return true;
  }
}

const searchCountries = fakeLookup(COUNTRIES);
const searchCities = fakeLookup(CITIES);
const searchSections = fakeLookup(SECTIONS, { tree: true });
const searchStock = fakeLookup(STOCK);

/** A line under an example that shows the value, as Blazor's @bind would hold it. */
function valueLine() {
  const out = document.createElement('div');
  out.className = 'mud-input-helper-text';
  out.setAttribute('aria-live', 'polite');
  out.textContent = 'Value: null';
  return { out, show: (v) => { out.textContent = `Value: ${JSON.stringify(v)}`; } };
}

// ---- the JavaScript sketches of the Blazor-only components --------------------------------------------------------

/**
 * What LookupCascade does, in plain JavaScript: one autocomplete per level, each searching the children of the item
 * chosen above it. Choosing at a level drops the levels below it; a level opens only when its parent has children.
 */
function mountCascade(el, { maxDepth = 4 } = {}) {
  const abort = new AbortController();
  const wrap = document.createElement('div');
  wrap.className = 'mud-lookup-cascade';
  const { out, show } = valueLine();
  el.append(wrap, out);
  const levels = []; // { element, item }

  function emit() { show(levels.filter((l) => l.item).map((l) => ({ key: l.item.key, text: l.item.text }))); }

  function addLevel(parent) {
    const index = levels.length;
    const element = document.createElement('div');
    element.className = 'mud-lookup-cascade__level';
    const level = { element, item: null };
    element.appendChild(createAutocomplete({
      label: index === 0 ? 'Section' : '',
      placeholder: index === 0 ? 'Choose a section' : 'Narrow it down (optional)',
      minChars: 0,
      signal: abort.signal,
      search: (q, opts) => searchSections(q, { ...opts, parent }),
      onSelect: (item) => {
        // Drop every level under this one, then open the next if the item has children.
        for (const dropped of levels.splice(index + 1)) dropped.element.remove();
        level.item = item;
        if (item?.hasChildren && levels.length < maxDepth) addLevel(item.key);
        emit();
      },
    }));
    levels.push(level);
    wrap.appendChild(element);
  }

  addLevel(undefined);
  return () => abort.abort();
}

/**
 * What LookupPicker does, in plain JavaScript: filter chips (field → operator → value) that combine with AND, a search
 * inside the results, a paged list with a total, check boxes, and the chosen items as chips that survive a filter change.
 */
function mountPicker(el) {
  const abort = new AbortController();
  const fields = [
    { name: 'Kind', label: 'Kind', ops: ['eq', 'ne', 'in'], options: KINDS },
    { name: 'Price', label: 'Price', ops: ['gt', 'lt', 'between'] },
  ];
  const symbols = { eq: '=', ne: '≠', in: 'in', gt: '>', lt: '<', between: 'between' };
  const preset = [{ field: 'Price', op: 'lt', value: '180' }]; // locked: set by whoever placed the picker
  const filters = [];
  let selected = [];
  let items = [];
  let hasMore = false;
  let total = 0;
  let q = '';
  let pending = null;

  const root = document.createElement('div');
  root.className = 'mud-lookup-picker';
  root.innerHTML = `
    <div class="mud-lookup-picker__bar">
      <div class="mud-input-wrapper mud-input-wrapper--select"><select class="mud-input-slot" data-field aria-label="Field">
        ${fields.map((f) => `<option value="${f.name}">${esc(f.label)}</option>`).join('')}</select></div>
      <div class="mud-input-wrapper mud-input-wrapper--select"><select class="mud-input-slot" data-op aria-label="Operator"></select></div>
      <div class="mud-input-wrapper"><input class="mud-input-slot" data-value aria-label="Value"></div>
      <button type="button" class="mud-button-root mud-button-outlined mud-button-primary mud-button-small" data-add>Add filter</button>
    </div>
    <div class="mud-lookup-picker__chips" data-filters aria-label="Filters"></div>
    <div class="mud-lookup-picker__search">
      <div class="mud-input-wrapper"><input class="mud-input-slot" type="search" data-q placeholder="Search in results…"></div>
      <span class="mud-typography mud-typography-body2 mn-muted" data-total></span>
    </div>
    <div class="mud-lookup-picker__results" role="listbox" aria-multiselectable="true" data-results></div>
    <div class="mud-lookup-picker__chips" data-selected aria-label="Selected"></div>`;
  el.appendChild(root);
  const $ = (s) => root.querySelector(s);
  const fieldSelect = $('[data-field]');
  const opSelect = $('[data-op]');
  const valueInput = $('[data-value]');

  function syncOps() {
    const field = fields.find((f) => f.name === fieldSelect.value);
    opSelect.innerHTML = field.ops.map((op) => `<option value="${op}">${esc(symbols[op])}</option>`).join('');
    valueInput.placeholder = field.options ? field.options.join(', ') : 'e.g. 50, or 20, 80 for between';
  }

  const chipText = (f) => `${f.field} ${symbols[f.op]} ${f.values ? f.values.join(f.op === 'between' ? ' – ' : ', ') : f.value}`;

  function renderChips() {
    $('[data-filters]').innerHTML = [
      ...preset.map((f) => `<span class="mud-lookup-chip mud-lookup-chip--filter mud-lookup-chip--locked" title="Set by the field">⧩ ${esc(chipText(f))}</span>`),
      ...filters.map((f, i) => `<span class="mud-lookup-chip mud-lookup-chip--filter">⧩ ${esc(chipText(f))}<button type="button" data-remove-filter="${i}" aria-label="Remove">✕</button></span>`),
    ].join('');
    $('[data-selected]').innerHTML = selected.map((s) =>
      `<span class="mud-lookup-chip mud-lookup-chip--selected">${esc(s.text)}<button type="button" data-unselect="${esc(s.key)}" aria-label="Remove">✕</button></span>`).join('');
  }

  function renderResults(loading) {
    const rows = items.map((item) => {
      const chosen = selected.some((s) => s.key === item.key);
      return `<label class="mud-lookup-picker__row${chosen ? ' selected' : ''}">
        <input type="checkbox" data-toggle="${esc(item.key)}" ${chosen ? 'checked' : ''}>
        <span class="mud-lookup-picker__text">${esc(item.text)}</span>
        <span class="mud-lookup-picker__cell">${esc(item.extra.Kind)}</span>
        <span class="mud-lookup-picker__cell">${esc(item.extra.Price)}</span></label>`;
    }).join('');
    const tail = loading ? '<div class="mud-autocomplete-status">Loading…</div>'
      : items.length === 0 ? '<div class="mud-autocomplete-status">No matches found</div>'
        : hasMore ? '<button type="button" class="mud-autocomplete-more" data-more>Load more</button>' : '';
    $('[data-results]').innerHTML = rows + tail;
    $('[data-total]').textContent = `${total} results`;
  }

  async function load(reset) {
    pending?.abort();
    pending = new AbortController();
    if (reset) items = [];
    renderResults(true);
    try {
      const page = await searchStock(q, { skip: reset ? 0 : items.length, take: 10, signal: pending.signal, filters: [...preset, ...filters], includeTotal: reset });
      items = reset ? page.items : [...items, ...page.items];
      hasMore = page.hasMore;
      if (reset) total = page.total;
      renderResults(false);
    } catch (e) {
      if (e.name !== 'AbortError') throw e;
    }
  }

  function addFilter() {
    const field = fieldSelect.value;
    const op = opSelect.value;
    const parts = valueInput.value.split(',').map((v) => v.trim()).filter(Boolean);
    if (parts.length === 0 || (op === 'between' && parts.length !== 2)) { valueInput.focus(); return; }
    filters.push(op === 'in' || op === 'between' ? { field, op, values: parts } : { field, op, value: parts[0] });
    valueInput.value = '';
    renderChips();
    load(true);
  }

  root.addEventListener('click', (e) => {
    const t = e.target.closest('button, input[type=checkbox]');
    if (!t) return;
    if (t.matches('[data-add]')) addFilter();
    else if (t.matches('[data-more]')) load(false);
    else if (t.dataset.removeFilter !== undefined) { filters.splice(Number(t.dataset.removeFilter), 1); renderChips(); load(true); }
    else if (t.dataset.unselect !== undefined) { selected = selected.filter((s) => s.key !== t.dataset.unselect); renderChips(); renderResults(false); }
    else if (t.dataset.toggle !== undefined) {
      const item = items.find((i) => i.key === t.dataset.toggle);
      selected = t.checked ? [...selected, { key: item.key, text: item.text }] : selected.filter((s) => s.key !== item.key);
      renderChips();
      renderResults(false);
    }
  }, { signal: abort.signal });
  fieldSelect.addEventListener('change', syncOps, { signal: abort.signal });
  valueInput.addEventListener('keydown', (e) => { if (e.key === 'Enter') addFilter(); }, { signal: abort.signal });
  let timer;
  $('[data-q]').addEventListener('input', (e) => { clearTimeout(timer); timer = setTimeout(() => { q = e.target.value; load(true); }, 300); }, { signal: abort.signal });

  syncOps();
  renderChips();
  load(true);
  return () => { abort.abort(); pending?.abort(); clearTimeout(timer); };
}

/** A guidance block in the preview area (for the Blazor examples, which do not run in this demo). */
function note(html) {
  return (el) => {
    const box = document.createElement('div');
    box.className = 'cp-note';
    box.style.cssText = 'display:flex;gap:10px;align-items:flex-start;line-height:1.55';
    box.innerHTML = `<span aria-hidden="true" style="flex:none;opacity:.7">${getIconSvg('info', 18)}</span><div>${html}</div>`;
    el.appendChild(box);
  };
}

// ---- the page -------------------------------------------------------------------------------------------------------

export const LOOKUPS_PAGE = {
  id: 'lookups', label: 'Lookups', icon: 'search',
  render: () => componentPage({
    title: 'Lookups', trail: TRAIL, kinds: ['JS', 'Blazor'],
    lead: `A <strong>lookup</strong> is a key/text list a module publishes over its own entities (stock items, sections,
      cities), for pickers and for checking saved values. MudTail's autocomplete searches one a page at a time while the user
      types. In a ModularBlazor app the lists come from the server (<code>/api/{prefix}/lookups/{name}</code>) and three
      Blazor components wrap them: <code>LookupAutocomplete</code>, <code>LookupCascade</code> and <code>LookupPicker</code>.
      <br><br><strong>About the examples on this page.</strong> This demo is plain JavaScript with no server, so every live
      example searches a <em>fake lookup</em> defined in the page (same page shape, paging, a short delay, aborts). The
      autocomplete examples are MudTail itself, exactly as Blazor drives it. The cascade and the picker are Blazor components
      (<code>ModularBlazor.Abstractions</code>), which cannot run here: their examples are small JavaScript sketches that
      behave the same way, so you can see what you get. The <em>Blazor</em> sections further down show the real code.`,
    examples: [
      // ---- live: MudTail remote autocomplete
      {
        title: 'Search a lookup',
        description: 'Give <code>search</code> instead of <code>items</code>: it is called with the typed text and a page, and resolves to a lookup page. With <code>minChars: 0</code> the first page opens on focus; scrolling to the end loads the next one. The value is an item (<code>{ key, text }</code>), never free text.',
        code: `
          import { createAutocomplete } from 'mudtail';

          // In an app: fetch(\`/api/geo/lookups/countries?q=\${q}&skip=\${skip}&take=\${take}\`, { signal })
          const search = (q, { skip, take, signal }) => fakeLookup(q, { skip, take, signal });
          //   → Promise<{ items: [{ key, text }], hasMore }>

          host.appendChild(createAutocomplete({
            label: 'Country',
            search,
            minChars: 0,
            onSelect: (item) => console.log(item),   // { key: 'eg', text: 'Egypt' } or null
            signal: abort.signal,
          }));`,
        mount(el) {
          const abort = new AbortController();
          const { out, show } = valueLine();
          el.append(createAutocomplete({ label: 'Country', placeholder: 'Type or open the list', search: searchCountries, minChars: 0, signal: abort.signal, onSelect: show }), out);
          return () => abort.abort();
        },
      },
      {
        title: 'Several values (chips)',
        description: '<code>multiple: true</code> keeps the chosen items as chips; <code>onChange</code> gets the whole list. 120 fake stock items, 20 per page.',
        code: `
          createAutocomplete({
            label: 'Stock items',
            search,                     // the stock-items lookup
            multiple: true,
            pageSize: 20,
            onChange: (items) => console.log(items),
            signal: abort.signal,
          });`,
        mount(el) {
          const abort = new AbortController();
          const { out, show } = valueLine();
          show([]);
          el.append(createAutocomplete({ label: 'Stock items', placeholder: 'Type a SKU or a kind', search: searchStock, minChars: 0, multiple: true, signal: abort.signal, onChange: show }), out);
          return () => abort.abort();
        },
      },
      {
        title: 'Dependent lists (country → city)',
        description: 'The city list is filtered by the chosen country (a lookup with <code>ParentField</code>). When the country changes, the city is cleared with <code>reset()</code> and stays disabled until a country is chosen.',
        code: `
          const city = createAutocomplete({
            label: 'City', disabled: true, minChars: 0, signal,
            search: (q, page) => searchCities(q, { ...page, parent: country?.key }),  // ?parent=eg
          });
          const countryField = createAutocomplete({
            label: 'Country', minChars: 0, signal, search: searchCountries,
            onSelect: (item) => {
              country = item;
              city.mudAutocomplete.reset();             // forget the old country's cities
              city.mudAutocomplete.setDisabled(!item);
            },
          });`,
        mount(el) {
          const abort = new AbortController();
          let country = null;
          const { out, show } = valueLine();
          const city = createAutocomplete({
            label: 'City', placeholder: 'Choose a country first', disabled: true, minChars: 0, signal: abort.signal,
            search: (q, page) => searchCities(q, { ...page, parent: country?.key }),
            onSelect: (item) => show({ country, city: item }),
          });
          const countryField = createAutocomplete({
            label: 'Country', minChars: 0, signal: abort.signal, search: searchCountries,
            onSelect: (item) => {
              country = item;
              city.mudAutocomplete.reset();
              city.mudAutocomplete.setDisabled(!item);
              show({ country, city: null });
            },
          });
          const grid = document.createElement('div');
          grid.className = 'cp-stack';
          grid.append(countryField, city, out);
          el.appendChild(grid);
          return () => abort.abort();
        },
      },

      // ---- sketches of the Blazor-only components
      {
        title: 'Cascade (a sketch of LookupCascade)',
        description: 'A tree lookup (<code>Hierarchy</code>): one autocomplete per level, each listing the children of the item chosen above it. Changing a level drops the levels under it; the next level appears only when the chosen item has children. The value is the path, root first. <em>This is a JavaScript sketch for the demo: in Blazor you write one <code>&lt;LookupCascade&gt;</code> (see below).</em>',
        code: false,
        mount: (el) => mountCascade(el),
      },
      {
        title: 'Picker with filter chips (a sketch of LookupPicker)',
        description: 'Filters are chips (field → operator → value) that combine with AND; the dashed one is locked (a preset the page or field set). Search inside the results, page through them with the total, tick items: the chosen ones stay as chips when the filters change. <em>A JavaScript sketch for the demo: in Blazor it is one <code>&lt;LookupPicker&gt;</code> (see below).</em>',
        code: false,
        mount: (el) => mountPicker(el),
      },

      // ---- Blazor guide
      {
        title: 'Blazor 1 — declare the lookup in your module (server)',
        language: 'C#',
        description: 'A module publishes its lookups in one class implementing <code>ILookupModule</code>, in its Web (entry) assembly. The runtime finds it when the module loads, maps <code>/api/{prefix}/lookups/{name}</code> for each lookup, and lists them in the catalog (<code>GET /api/lookups</code>). Nothing else to register. Real example: <code>Module.Shifts/…/ShiftsLookups.cs</code>.',
        code: `
          using soft.square.net.WebApi.Contracts.Lookups;

          public sealed class InventoryLookups : ILookupModule
          {
              public void Register(ILookupBuilder lookups)
              {
                  // inventory.stock-items: a flat list with filters and columns (for the picker)
                  lookups.For<StockItem>("stock-items")
                      .Key(i => i.Id)
                      .Text(i => i.Sku + " · " + i.Name)
                      .SearchOn(nameof(StockItem.Sku), nameof(StockItem.Name))
                      .FilterOn(nameof(StockItem.Kind), "Kind")
                      .FilterOn(nameof(StockItem.Price), "Price")
                      .Columns(nameof(StockItem.Kind), nameof(StockItem.Price))
                      .Where(i => !i.Archived)                 // always applied
                      .Permission(InventoryPermissions.Read)   // optional; signing in is enough without it
                      .Label("Stock items", "Items in the warehouse.");

                  // geo.cities: a dependent list, filtered by ?parent={countryId}
                  lookups.For<City>("cities")
                      .Key(c => c.Id).Text(c => c.Name).SearchOn(nameof(City.Name))
                      .ParentField(nameof(City.CountryId));

                  // content.sections: a tree (cascade); HasChildren comes from the leaf flag, or an EXISTS query
                  lookups.For<Section>("sections")
                      .Key(s => s.Id).Text(s => s.Name).SearchOn(nameof(Section.Name))
                      .Hierarchy(nameof(Section.ParentId), leafProperty: nameof(Section.IsLeaf));
              }
          }`,
        mount: note(`The query runs in SQL on the module's tenant <code>DbContext</code> (or the <code>Source(...)</code> you give),
          paged, case-insensitive, with parameters. The definitions live in the module's container and unload with it.
          Another module that only needs to <em>check</em> keys injects <code>ILookupClient</code> and calls
          <code>ResolveAsync(key, keys)</code>; it works whether the owner runs in the same process or another pool.`),
      },
      {
        title: 'Blazor 2 — one value, several values, dependent',
        language: 'Razor',
        description: '<code>LookupAutocomplete</code> drives the MudTail autocomplete above: it calls the lookup through the gateway with the user\'s token and language. Bind a <code>LookupItem</code> (key and text, so a saved value shows without a request) or a list of them. Needs the Layouts.Default module (MudTail) active, and <code>ILookupService</code>, which the host registers.',
        code: `
          @using soft.square.net.ModularBlazor.Abstractions.Lookups

          <LookupAutocomplete Lookup="inventory.stock-items" Label="Item" @bind-Value="_item" />

          <LookupAutocomplete Lookup="inventory.stock-items" Label="Items" Multiple
                              Fields="@(["Sku"])" MinChars="2" @bind-Values="_items" />

          @* dependent: the city list follows the country; changing Parent empties it *@
          <LookupAutocomplete Lookup="geo.countries" Label="Country" Value="_country" ValueChanged="CountryChanged" />
          <LookupAutocomplete Lookup="geo.cities" Label="City" Parent="@_country?.Key"
                              Disabled="@(_country is null)" @bind-Value="_city" />

          @code {
            private LookupItem? _item, _country, _city;
            private IReadOnlyList<LookupItem> _items = [];

            private void CountryChanged(LookupItem? country)
            {
              _country = country;
              _city = null;       // a city of the old country is not a city of the new one
            }
          }`,
        mount: note(`Parameters: <code>Lookup</code> ("{prefix}.{name}"), <code>Label</code>, <code>Placeholder</code>,
          <code>Fields</code> (narrow the search fields), <code>Parent</code>, <code>Filters</code> (applied to every search),
          <code>MinChars</code>, <code>PageSize</code>, <code>Multiple</code>, <code>Disabled</code>,
          <code>Value</code>/<code>ValueChanged</code>, <code>Values</code>/<code>ValuesChanged</code>.`),
      },
      {
        title: 'Blazor 3 — a cascade over a tree',
        language: 'Razor',
        description: 'For a lookup declared with <code>Hierarchy</code>. The value is the path from the root; its last item is the chosen one. Save the path, or just its last key.',
        code: `
          <LookupCascade Lookup="content.sections" Label="Section"
                         RootKey="1" MaxDepth="3" LeafOnly
                         @bind-Path="_path" />

          <p>Chosen: @(_path.Count > 0 ? string.Join(" › ", _path.Select(p => p.Text)) : "nothing")</p>

          @code {
            private IReadOnlyList<LookupItem> _path = [];   // root first
          }`,
        mount: note(`<code>RootKey</code>: the first level lists this item's children (null: the roots).
          <code>MaxDepth</code>: levels at most (5). <code>LeafOnly</code>: shows "Choose a more specific item." until the
          chosen item has no children (check it on the server too). <code>MinChars</code>, <code>Disabled</code>.
          A saved path rebuilds its levels on load and asks the server whether its last item has children.`),
      },
      {
        title: 'Blazor 4 — a picker with filter chips',
        language: 'Razor',
        description: 'For browsing a big list. The filter fields and their operators come from the lookup\'s <code>FilterOn</code> (text: = ≠ contains starts with in; number and date: = ≠ > ≥ < ≤ between in; yes/no; keys). Preset filters are locked chips the user cannot remove.',
        code: `
          <LookupPicker Lookup="inventory.stock-items" Multiple MaxSelections="10"
                        PresetFilters="_onlyGear" AllowUserFilters
                        @bind-Selected="_chosen" />

          @code {
            private static readonly IReadOnlyList<LookupFilter> _onlyGear =
              [new("Kind", "eq", "Gear"), new("Price", "between", Values: ["10", "100"])];

            private IReadOnlyList<LookupItem> _chosen = [];
          }`,
        mount: note(`Parameters: <code>Lookup</code>, <code>Multiple</code> (check boxes; otherwise radio buttons),
          <code>MaxSelections</code>, <code>PresetFilters</code>, <code>AllowUserFilters</code> (true),
          <code>PageSize</code> (25), <code>Selected</code>/<code>SelectedChanged</code>. A filter whose field has its own
          value lookup (<code>FilterOn("CategoryId", "Category", valueLookup: "inventory.categories")</code>) gets an
          autocomplete for its value.`),
      },
      {
        title: 'Blazor 5 — in code, and as a DynamicFields value',
        language: 'C#',
        description: '<code>ILookupService</code> (browser) is what the components use; call it yourself for anything custom. In DynamicFields, a value of kind <strong>Item of a list</strong> is bound to a lookup in the field builder (autocomplete, picker or cascade, search fields, preset filters, a parent value), and the server checks saved values with the owner.',
        code: `
          @inject ILookupService Lookups

          // the lists the user may use (read once per session)
          var catalog = await Lookups.CatalogAsync();

          // a page of a search, or a filtered query with a total
          var page = await Lookups.SearchAsync("inventory.stock-items", new LookupQuery
          {
              Q = "gear", Skip = 0, Take = 20,
              Filters = [new("Price", "lt", "50")], IncludeTotal = true,
          });

          // the text of saved keys (missing keys are absent)
          var items = await Lookups.ResolveAsync("inventory.stock-items", ["12", "40"]);

          // a DynamicFields value of kind Lookup is stored as an item:
          //   { "key": "12", "text": "SKU-1012 · Gear 3" }
          //   cascade: { "key": "211", "text": "Premier League", "path": [{ "key": "2", ... }, { "key": "21", ... }] }`,
        mount: note(`More: the docs page <em>Backend › Lookups</em> (design, endpoints, security, scaling across pools).`),
      },
    ],
    api: [
      { title: 'createAutocomplete — remote options', rows: [
        ['search(q, { skip, take, signal })', 'Resolves to <code>{ items: [{ key, text }], hasMore }</code>. A newer search aborts the running one (its <code>signal</code>).'],
        ['minChars', 'Characters before the first search; 0 opens the first page on focus.'],
        ['debounce', 'Milliseconds after the last key stroke (250).'],
        ['pageSize', 'Items per page (20).'],
        ['multiple', 'Chips; <code>values</code> sets them, <code>onChange(items)</code> reports them.'],
        ['value / onSelect(item | null)', 'The single value.'],
        ['disabled', 'Starts disabled.'],
        ['signal', 'An AbortSignal; aborting it removes the listeners.'],
      ] },
      { title: 'Element API (element.mudAutocomplete)', rows: [
        ['setValue(item | null)', 'Shows an item as the value.'], ['setValues(items)', 'Sets the chips (multiple).'],
        ['setDisabled(bool)', 'Enables or disables it.'], ['reset()', 'Clears the value and forgets the loaded pages (the parent changed).'],
        ['focus()', 'Focuses the input.'],
      ] },
      { title: 'Blazor (ModularBlazor.Abstractions.Lookups)', rows: [
        ['LookupAutocomplete', 'One or several values; dependent through <code>Parent</code>.'],
        ['LookupCascade', 'A tree, level by level; <code>@bind-Path</code>.'],
        ['LookupPicker', 'Filter chips, paged results, single or multiple; <code>@bind-Selected</code>.'],
        ['ILookupService', '<code>CatalogAsync</code>, <code>FindAsync</code>, <code>SearchAsync</code>, <code>ResolveAsync</code>.'],
        ['create("autocomplete", host, { remote: true, … }, dotNetRef)', 'What LookupAutocomplete calls: MudTail asks <code>dotNetRef.Search(q, skip, take)</code> and raises <code>select</code> / <code>change</code>.'],
      ] },
      { title: 'Classes', rows: [
        ['.mud-lookup-cascade / __level', 'The cascade and each level (indented with a line).'],
        ['.mud-lookup-picker, __bar, __search, __results, __row, __text, __cell, __chips', 'The picker\'s parts.'],
        ['.mud-lookup-chip --filter --locked --selected', 'Filter chips (outlined; dashed when locked) and chosen items (filled).'],
      ] },
    ],
  }),
};
