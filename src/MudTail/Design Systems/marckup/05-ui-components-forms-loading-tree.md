# MudTail: Core UI Components (Forms, EditForm, Loading and Progress, Tree View, Dialogs and Basics)

> Standalone knowledge file covering MudTail's general-purpose components: buttons, dialog, drawer, tabs, accordion, tooltip, autocomplete, the form controls and input groups, MudEditForm, loading (spinners, skeletons, overlay, busy button, page loader), progress (linear, CSS donut, SVG ring) and MudTreeView.

## 1. Architectural decisions and business logic

- **Basic components** (from the AI Studio base, hardened): `createMudButton` (GSAP ripple), `MudDialog`, `MudDrawer`, `MudTabs`, `MudAccordion`, `attachTooltip`, `createAutocomplete`.
  - Each returns a handle with `dispose()`.
  - Anchors and positions accept `start` / `end` (logical) and `left` / `right` (physical).
- **Form controls are markup and CSS**, so Razor binds them with `@bind`. Only the password reveal needs a behaviour.
- **MudEditForm mirrors Blazor's `EditForm` + DataAnnotations:**
  - It is built from field definitions and edits a **copy** of the model.
  - It validates a field on blur, then live after the first submit.
  - Submit can be async and can return server errors.
- **Loading guidance** (which pattern to use):

| Pattern | Use it for |
| --- | --- |
| Skeleton `.mud-skeleton` | The first load of a content area; the layout doesn't jump |
| Spinner `.mud-spinner` (`-dots`, `-bars`, `-pulse`) | Short waits in small places. Bars suit live audio or a live match; pulse is a "live" beacon |
| Overlay `showLoading(el)` | Refreshing content already on screen (dimmed, children untouched) |
| Busy button `setButtonLoading` | While a form or action is sent; it stops a second click and keeps its width |
| Page loader `pageLoader` | Page and module changes; calls nest |
| Progress bar or ring | Whenever the amount is known |

- **Progress is CSS-variable driven,** so Razor can re-render a `style` attribute. The SVG ring (`MudProgressCircular`) adds caps, a start angle, a direction and thresholds.
- **Tree view** follows the WAI-ARIA tree pattern. Reordering works by buttons (same level) or by drag and drop, constrained by `dragMode`.

## 2. Working code

### Form controls (markup)

| Control | Markup |
| --- | --- |
| Field | `.mud-input-control` › `.mud-input-label` + `.mud-input-wrapper` › `.mud-input-slot` (+ `.mud-input-helper-text`). States: `mud-input-error`, `mud-input-success`, `mud-input-wrapper--dense`. Adornments: `.mud-input-adornment-start / -end` |
| Text area, number, date / time / colour, file | The same field with `textarea` / `input[type=…]` as the slot; file inputs get a themed button |
| Select | `.mud-input-wrapper--select` › `select.mud-input-slot` (also `multiple`), with a chevron |
| Checkbox, radio, switch | `label.mud-checkbox`, `label.mud-radio`, `label.mud-switch`, inside `fieldset.mud-choice-group` (`--column`) |
| Slider | `.mud-slider-field` › `input.mud-slider` + `output` |
| Password | `data-mud="password-toggle"` on the wrapper + a `.mud-input-toggle[data-mud-password-toggle]` button |
| Input group | `.mud-input-group` joins `.mud-input-addon`, `.mud-input-wrapper` and `.mud-button-root` children |

Validators (`src/core/form-validators.ts`):
- `validateEmail` and `validateNumericRange` return `{ isValid, error }`. The field is **`.error`, not `.message`**.
- `evaluatePasswordStrength` returns `{ score, label, color, feedback }`.
- `formatCurrency` returns a string.

### MudEditForm

```js
import { MudEditForm, openEditDialog, confirmDialog, validateField } from 'mudtail';

const saved = await openEditDialog({
  title: 'Edit article',
  model: row,
  fields: [
    { key: 'title', label: 'Title', required: true, maxLength: 120, span: 2 },
    { key: 'section', label: 'Section', type: 'select', options: ['News', 'Sport'] },
    { key: 'views', label: 'Views', type: 'number', min: 0 },
    { key: 'email', type: 'email', validate: (value, model) => (value.endsWith('.test') ? 'No test domains' : null) },
  ],
  onSubmit: async (model) => {
    const res = await api.save(model);
    return res.ok ? res.row : { errors: { title: 'Already used' } };   // or throw → form stays open
  },
});                                                                     // resolves the saved model, or null if cancelled
if (await confirmDialog({ title: 'Delete?', message: 'This cannot be undone', confirmText: 'Delete', color: 'error' })) { … }
```

- **Field types:** text, textarea, number, email, url, tel, password, date, datetime-local, time, color, select, radio, checkbox, switch, hidden.
- **Rules:** `required`, `min`/`max`, `minLength`/`maxLength`, `pattern`, the email/url formats, and `validate(value, model)`.
- **Accessibility:** `aria-invalid` + `aria-describedby` on fields, an error summary on submit, and a busy submit button while `onSubmit` runs. `setErrors(errors, message)` sets server errors.

### Loading and progress

```html
<span class="mud-spinner mud-tone-success" style="--mud-spinner-size:48px; --mud-spinner-width:6px" role="status">
  <span class="mud-sr-only">Loading…</span></span>

<div class="mud-progress" role="progressbar" aria-valuenow="42" aria-valuemin="0" aria-valuemax="100" style="--mud-progress-value:42">
  <div class="mud-progress__track"><div class="mud-progress__bar"></div></div><span class="mud-progress__label">42%</span>
</div>

<div class="mud-donut mud-tone-warning" role="progressbar" aria-valuenow="68"
     style="--mud-progress-value:68; --mud-progress-thickness:10px; --mud-progress-border-width:2px; --mud-progress-border-color:var(--mud-palette-warning)">
  <span class="mud-donut__label">68%</span>
</div>
```

```js
import { MudProgressCircular, MudProgressLinear, createSpinner, showLoading, setButtonLoading, pageLoader, toneColor, colorForValue } from 'mudtail';

const ring = new MudProgressCircular({
  value: 62, size: 120, thickness: 12, color: 'primary', trackColor: '#e4e1fb',
  borderWidth: 2, borderColor: 'primary', linecap: 'round', sublabel: 'possession',
  thresholds: [{ from: 0, color: 'error' }, { from: 40, color: 'warning' }, { from: 75, color: 'success' }],
});
ring.setValue(80);                     // also update({...}), setIndeterminate(true)
const overlay = showLoading(tableEl);  // overlay.hide()
setButtonLoading(btn, true);
pageLoader.start(); pageLoader.set(60); pageLoader.done();
```

- **Custom properties:** `--mud-progress-value`, `-buffer`, `-color`, `-track`, `-height`, `-radius`, `-size`, `-thickness`, `-border-width`, `-border-color`, `-steps`.
- **Modifiers:** `--small`, `--large`, `--striped`, `--animated`, `--indeterminate`, `--steps`, `--stacked`, `--square`.
- **Tone classes:** `.mud-tone-*` colour both spinners and bars.
- **Labels** follow the page's digits (numerals setting).

Files: `src/styles/_loading.scss`, `_progress.scss`, `src/components/MudLoading.js`, `MudProgress.js` (+ test).

### Tree view

```js
import { MudTreeView } from 'mudtail';
const tree = new MudTreeView({
  label: 'Site sections',
  nodes: [
    { id: 'news', label: 'News', icon: 'news', expanded: true, badge: 128, children: [{ id: 'world', label: 'World' }] },
    { id: 'about', label: 'About us', draggable: false, droppable: false },
  ],
  dragMode: 'any',              // 'any' | 'level' | 'siblings' | 'none'
  maxDepth: 4,
  canDrop: (node, target, position) => true,
  onMove: ({ node, from, to, source }) => api.move(node.id, to.parentId, to.index),
  onChange: (nodes) => …, onSelect: (node) => …, onToggle: (node, expanded) => …,
});
host.appendChild(tree.getElement());
// moveUp, moveDown, move(id, parentId, index), addNode, removeNode, updateNode, select, toggle,
// expandAll, collapseAll, getData (current order, your own fields kept), setData
```

- **Buttons:** up/down buttons on each node move it among its siblings, and are disabled at the ends. Alt+↑ / Alt+↓ do the same from the keyboard.
- **Drag and drop:** mouse on the whole row; pen or touch on the grip, so the page still scrolls.
  - A drop line is indented to the target level. Dropping on the middle of a row puts the node inside it, and a collapsed node opens while you hold.
  - Esc cancels, and the page auto-scrolls near its edges.
  - A node can never be dropped into its own branch.
- **Feedback:** rows slide (a FLIP animation) and the moved node flashes; both are skipped with reduced motion. Each move is announced: "World moved to position 2 of 4 in News".
- **Keyboard:** roving focus; ↑ ↓ Home End; → ← mirrored in RTL; Enter selects; `*` opens all siblings; typing a letter jumps.
- **Blazor:** `create("tree", …)` raises `move` `{ id, from, to, source }`, `change` (the whole tree), `select` and `toggle`.

## 3. Bugs fixed and edge cases to avoid

- **Autocomplete:**
  - Escape the typed text before using it in a regex (input like `(` crashed it).
  - Use unique `id`s (two on one page clashed).
  - Remove the document click listener on dispose.
- **Validators return `.error`, not `.message`.** The demo forms pages were fixed.
- **EditForm in a data table** with five actions makes the column wide. Use `actionsDisplay: 'menu'` on narrow screens.
- **Tree drag and drop was tested only with synthetic pointer events.** Try a real mouse and touch once.
- **Busy button:** keep its width (no layout jump) and re-enable it afterwards. This was verified.
- **The demo's sidebar drawer on tablet and phone:**
  - The sidebar stayed in the page as a full-height first row, which left a big empty space under the app bar. It is now hidden below 1024px and opens as an overlay drawer from ☰.
  - Two conflicting position class sets were on the element at once. Each state now swaps in its own full set of classes.

## 4. Pending tasks and next steps

- [ ] Do a manual touch test of the tree drag and drop.
- [ ] Escape, or offer a text option for, HTML-taking options (dialog titles, tab content, tooltips).
- [ ] Wire MudEditForm to the real API validation (ValidationProblemDetails → `{ errors }`) in a real module.
