// Kanban: a board of columns and cards, and a team chat with one group per shift, as two MudTail plugin components.
//
// It imports nothing: MudTail hands it the API (ctx.mudtail) through the plugin context, so the same file works when a
// bundler imports it (use(kanban)) and when a page or Blazor loads it at runtime (loadPlugin('./kanban.plugin.js')).
//
//   Board (vanilla JS):   createComponent('kanban', host, { columns, cards, editable }, onEvent)
//   Chat (vanilla JS):    createComponent('team-chat', host, { members, shifts, me, presence }, onEvent)
//   Dock panel:           MudDock definitions → render(panel) { createComponent('team-chat', el, …) }
//   Blazor:               mud.InvokeAsync<IJSObjectReference>("create", "kanban", host, options, dotNetRef)
//   API:                  getPlugin('kanban').moveCard(cards, id, column, index), .wipOver(cards, column, wip), …
//   Board events:         move { card, from, to, index }, add { card }
//   Chat events:          send { shift, message }, select { shift }, presence { member, state }
//
// The board and the chat keep their state in the component: pass data in, listen to the events, and call the handle's
// methods (setCards, addCard, moveCard, setPresence, receive) when your server pushes a change. Nothing is sent over the
// network here: the demo's chat and board are local, and onSend / the events are where your backend connects.

const COLUMN_COLORS = ['#2fb8d6', '#7ab8ff', '#7bd33b', '#f5c518', '#f2855b'];

export const DEFAULT_COLUMNS = [
  { id: 'ideas', title: 'Ideas', color: COLUMN_COLORS[0] },
  { id: 'research', title: 'Research', color: COLUMN_COLORS[1] },
  { id: 'progress', title: 'In progress', color: COLUMN_COLORS[2], wip: 4 },
  { id: 'qc', title: 'QC', color: COLUMN_COLORS[3], wip: 3 },
  { id: 'done', title: 'Done', color: COLUMN_COLORS[4] },
];

export const PRESENCE_STATES = ['online', 'away', 'offline'];

// ───────────── pure helpers (no DOM, tested in kanban.plugin.test.js) ─────────────

/** Cards in one column, in board order. */
export function cardsIn(cards, column) {
  return cards.filter((c) => c.column === column);
}

/** A card with every field present, so the view never checks for undefined. */
export function normalizeCard(card, index = 0) {
  return {
    id: String(card.id ?? `card-${index}`),
    column: String(card.column),
    title: String(card.title ?? ''),
    description: String(card.description ?? ''),
    labels: Array.isArray(card.labels) ? card.labels.map((l) => ({ text: String(l.text ?? ''), tone: l.tone ?? 'primary' })) : [],
    assignees: Array.isArray(card.assignees) ? card.assignees.map((a) => ({ id: String(a.id ?? a.name), name: String(a.name ?? ''), initials: String(a.initials ?? initialsOf(a.name)) })) : [],
    due: card.due ? new Date(card.due).toISOString() : null,
    done: Boolean(card.done),
  };
}

/** Two letters from a name ("Layla Hassan" → "LH"). */
export function initialsOf(name = '') {
  return String(name).trim().split(/\s+/).slice(0, 2).map((w) => w[0] ?? '').join('').toUpperCase();
}

/**
 * Moves a card to a column at an index among that column's other cards (Infinity or past the end appends).
 * Returns a new array, plus where it came from: { cards, from, to, index }. An unknown id changes nothing.
 */
export function moveCard(cards, id, toColumn, index = Infinity) {
  const card = cards.find((c) => c.id === id);
  if (!card) return { cards, from: null, to: null, index: -1 };
  const rest = cards.filter((c) => c.id !== id);
  const column = cardsIn(rest, toColumn);
  const at = Math.max(0, Math.min(index, column.length));
  const anchor = column[at];
  const position = anchor
    ? rest.indexOf(anchor)
    : column.length ? rest.indexOf(column[column.length - 1]) + 1 : rest.length;
  const next = rest.slice();
  next.splice(position, 0, { ...card, column: toColumn });
  return { cards: next, from: card.column, to: toColumn, index: at };
}

/** A new card at the end of a column. */
export function addCard(cards, column, title, id = `card-${cards.length + 1}`) {
  return [...cards, normalizeCard({ id, column, title })];
}

/** True when a column has a work-in-progress limit and more cards than it. */
export function wipOver(cards, column, wip) {
  return Boolean(wip) && cardsIn(cards, column).length > wip;
}

/** The shifts a member belongs to: each one is a separate chat group. */
export function shiftsFor(shifts, memberId) {
  return shifts.filter((s) => s.memberIds.includes(memberId));
}

/** Adds a message to one shift's log, without changing the other logs. */
export function appendMessage(logs, shiftId, message) {
  return { ...logs, [shiftId]: [...(logs[shiftId] ?? []), message] };
}

/** How close a due date is: 'overdue', 'today', 'planned', or null with no date or a done card. */
export function dueState(due, now = Date.now(), done = false) {
  if (!due || done) return null;
  const time = new Date(due).getTime();
  if (Number.isNaN(time)) return null;
  if (time < now) return 'overdue';
  const sameDay = new Date(time).toDateString() === new Date(now).toDateString();
  return sameDay ? 'today' : 'planned';
}

const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

// ───────────── demo data (used when the options are left out) ─────────────

const hoursFromNow = (h) => new Date(Date.now() + h * 3600_000).toISOString();

export const DEMO_MEMBERS = [
  { id: 'layla', name: 'Layla Hassan' },
  { id: 'omar', name: 'Omar Adel' },
  { id: 'sara', name: 'Sara Nabil' },
  { id: 'karim', name: 'Karim Fathy' },
  { id: 'dalia', name: 'Dalia Mostafa' },
];

export const DEMO_SHIFTS = [
  { id: 'morning', name: 'Morning shift', memberIds: ['layla', 'omar', 'sara'] },
  { id: 'evening', name: 'Evening shift', memberIds: ['layla', 'karim', 'dalia'] },
  { id: 'night', name: 'Night shift', memberIds: ['omar', 'dalia'] },
];

export const DEMO_CARDS = [
  { id: 'c1', column: 'ideas', title: 'Holiday sale landing page', labels: [{ text: 'Marketing', tone: 'primary' }], assignees: [{ name: 'Layla Hassan' }], due: null },
  { id: 'c2', column: 'research', title: 'Audience persona', description: 'Who buys during the holiday week.', labels: [{ text: 'Research', tone: 'info' }], assignees: [{ name: 'Omar Adel' }, { name: 'Sara Nabil' }], due: hoursFromNow(5) },
  { id: 'c3', column: 'progress', title: 'Gameplay implementation', labels: [{ text: 'Dev', tone: 'success' }], assignees: [{ name: 'Karim Fathy' }], due: hoursFromNow(-2) },
  { id: 'c4', column: 'progress', title: 'Campaign texts', assignees: [{ name: 'Dalia Mostafa' }], due: hoursFromNow(30) },
  { id: 'c5', column: 'qc', title: 'Internal testing', labels: [{ text: 'QA', tone: 'warning' }], assignees: [{ name: 'Sara Nabil' }], due: hoursFromNow(2) },
  { id: 'c6', column: 'done', title: 'Budget overview', done: true, assignees: [{ name: 'Layla Hassan' }], due: hoursFromNow(-48) },
];

const DEMO_MESSAGES = {
  morning: [
    { id: 'm1', from: 'omar', text: 'Stock count is done for aisle 3.', at: Date.now() - 3600_000 },
    { id: 'm2', from: 'sara', text: 'Great, I will start the returns after lunch.', at: Date.now() - 3000_000 },
  ],
  evening: [{ id: 'm3', from: 'karim', text: 'Deploy window moved to 20:00.', at: Date.now() - 1800_000 }],
};

// ───────────── styles and tokens ─────────────

const STYLES = `
.mud-kanban { display: flex; gap: .75rem; align-items: flex-start; overflow-x: auto; padding: .25rem .25rem .75rem; min-block-size: 100%; }
.mud-kanban__col { flex: 0 0 15rem; display: flex; flex-direction: column; gap: .5rem; background: var(--mud-kanban-column-bg);
  border-radius: var(--mud-default-borderradius); padding: .5rem; min-inline-size: 0; }
.mud-kanban__head { display: flex; align-items: center; gap: .5rem; padding: .5rem .625rem; border-radius: calc(var(--mud-default-borderradius) - 2px);
  color: #fff; background: var(--mud-kanban-lane); font-weight: 600; }
.mud-kanban__head h3 { margin: 0; flex: 1; font-size: .9375rem; font-weight: 600; }
.mud-kanban__count { min-inline-size: 1.5rem; padding: 0 .375rem; border-radius: 999px; background: rgb(255 255 255 / .28); font-size: .75rem; text-align: center; }
.mud-kanban__col[data-wip-over] .mud-kanban__count { background: var(--mud-kanban-danger); }
.mud-kanban__list { display: flex; flex-direction: column; gap: .5rem; min-block-size: 3rem; }
.mud-kanban__card { display: flex; flex-direction: column; gap: .375rem; padding: .625rem .75rem; border-radius: var(--mud-default-borderradius);
  background: var(--mud-kanban-card-bg); border: 1px solid var(--mud-kanban-card-border); box-shadow: 0 1px 2px rgb(0 0 0 / .06); cursor: grab; }
.mud-kanban__card:focus-visible { outline: 2px solid var(--mud-kanban-accent); outline-offset: 2px; }
.mud-kanban__card.is-dragging { opacity: .45; }
.mud-kanban__card[data-done] .mud-kanban__title { text-decoration: line-through; opacity: .7; }
.mud-kanban__labels { display: flex; flex-wrap: wrap; gap: .25rem; }
.mud-kanban__label { padding: .0625rem .5rem; border-radius: 999px; font-size: .6875rem; font-weight: 600; background: var(--mud-kanban-tone); color: #fff; }
.mud-kanban__label[data-tone="success"] { --mud-kanban-tone: #3d9a4a; }
.mud-kanban__label[data-tone="warning"] { --mud-kanban-tone: #c98a00; }
.mud-kanban__label[data-tone="info"] { --mud-kanban-tone: #2f8fd6; }
.mud-kanban__label[data-tone="primary"] { --mud-kanban-tone: var(--mud-palette-primary, #594ae2); }
.mud-kanban__title { margin: 0; font-size: .9rem; font-weight: 600; line-height: 1.3; }
.mud-kanban__desc { margin: 0; font-size: .8125rem; color: var(--mud-kanban-muted); }
.mud-kanban__meta { display: flex; align-items: center; gap: .375rem; flex-wrap: wrap; }
.mud-kanban__due { padding: .0625rem .5rem; border-radius: 999px; font-size: .6875rem; font-weight: 600; background: var(--mud-kanban-due-bg); color: var(--mud-kanban-due-fg); }
.mud-kanban__due[data-state="overdue"] { --mud-kanban-due-bg: var(--mud-kanban-danger); --mud-kanban-due-fg: #fff; }
.mud-kanban__due[data-state="today"] { --mud-kanban-due-bg: #f5c518; --mud-kanban-due-fg: #1f1400; }
.mud-kanban__due[data-state="planned"] { --mud-kanban-due-bg: #7cd3e6; --mud-kanban-due-fg: #062d36; }
.mud-kanban__avatars { display: inline-flex; margin-inline-start: auto; }
.mud-kanban__avatar { display: grid; place-items: center; inline-size: 1.5rem; block-size: 1.5rem; margin-inline-start: -.3rem; border-radius: 50%;
  background: var(--mud-kanban-accent); color: #fff; font-size: .6rem; font-weight: 700; box-shadow: 0 0 0 2px var(--mud-kanban-card-bg); }
.mud-kanban__avatars .mud-kanban__avatar:first-child { margin-inline-start: 0; }
.mud-kanban__move { border: 0; background: transparent; color: var(--mud-kanban-muted); border-radius: 4px; padding: 0 .25rem; cursor: pointer; font-size: 1rem; }
.mud-kanban__move:disabled { opacity: .3; cursor: default; }
.mud-kanban__move:hover:not(:disabled) { background: rgb(127 127 127 / .15); }
.mud-kanban__slot { block-size: .5rem; border-radius: 4px; background: var(--mud-kanban-accent); opacity: .6; }
.mud-kanban__add { display: flex; align-items: center; justify-content: center; gap: .25rem; border: 1px dashed var(--mud-kanban-card-border); background: transparent;
  color: var(--mud-kanban-muted); border-radius: var(--mud-default-borderradius); padding: .4rem; cursor: pointer; font: inherit; font-size: .8125rem; }
.mud-kanban__add:hover { color: var(--mud-kanban-accent); border-color: var(--mud-kanban-accent); }
.mud-kanban__form { display: flex; flex-direction: column; gap: .375rem; }
.mud-kanban__form input { font: inherit; font-size: .875rem; padding: .45rem .6rem; border-radius: var(--mud-default-borderradius);
  border: 1px solid var(--mud-kanban-accent); background: var(--mud-kanban-card-bg); color: inherit; }
.mud-kanban__form-actions { display: flex; gap: .375rem; }
.mud-kanban__form-actions button { font: inherit; font-size: .8125rem; padding: .3rem .7rem; border-radius: var(--mud-default-borderradius); border: 0; cursor: pointer;
  background: var(--mud-kanban-accent); color: #fff; }
.mud-kanban__form-actions button[type="button"] { background: transparent; color: var(--mud-kanban-muted); border: 1px solid var(--mud-kanban-card-border); }

.mud-chat { display: grid; grid-template-columns: minmax(9rem, 11rem) minmax(0, 1fr); block-size: 100%; min-block-size: 22rem;
  border: 1px solid var(--mud-kanban-card-border); border-radius: var(--mud-default-borderradius); overflow: hidden; background: var(--mud-kanban-card-bg); }
.mud-chat__side { display: flex; flex-direction: column; gap: .5rem; padding: .625rem; background: var(--mud-kanban-column-bg); overflow-y: auto; border-inline-end: 1px solid var(--mud-kanban-card-border); }
.mud-chat__side h3 { margin: .25rem 0 0; font-size: .6875rem; text-transform: uppercase; letter-spacing: .06em; color: var(--mud-kanban-muted); }
.mud-chat__list { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: .125rem; }
.mud-chat__group, .mud-chat__person { display: flex; align-items: center; gap: .5rem; width: 100%; padding: .4rem .5rem; border: 0; background: transparent;
  border-radius: calc(var(--mud-default-borderradius) - 2px); color: inherit; font: inherit; font-size: .8125rem; text-align: start; cursor: pointer; }
.mud-chat__group:hover, .mud-chat__person:hover { background: rgb(127 127 127 / .12); }
.mud-chat__group[aria-pressed="true"] { background: var(--mud-kanban-accent); color: #fff; }
.mud-chat__group small { display: block; font-size: .6875rem; opacity: .75; }
.mud-chat__name { flex: 1; min-inline-size: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.mud-chat__unread { min-inline-size: 1.25rem; padding: 0 .3rem; border-radius: 999px; background: var(--mud-kanban-danger); color: #fff; font-size: .6875rem; text-align: center; }
.mud-chat__dot { inline-size: .55rem; block-size: .55rem; border-radius: 50%; flex: none; background: #9aa0a6; }
.mud-chat__dot[data-state="online"] { background: #2fb36a; box-shadow: 0 0 0 3px rgb(47 179 106 / .2); }
.mud-chat__dot[data-state="away"] { background: #e0a800; }
.mud-chat__main { display: flex; flex-direction: column; min-inline-size: 0; }
.mud-chat__head { display: flex; align-items: center; gap: .5rem; padding: .625rem .875rem; border-bottom: 1px solid var(--mud-kanban-card-border); }
.mud-chat__head h3 { margin: 0; flex: 1; font-size: .9375rem; }
.mud-chat__head p { margin: 0; font-size: .75rem; color: var(--mud-kanban-muted); }
.mud-chat__members { display: inline-flex; }
.mud-chat__log { flex: 1; list-style: none; margin: 0; padding: .75rem; display: flex; flex-direction: column; gap: .5rem; overflow-y: auto; min-block-size: 10rem; }
.mud-chat__msg { max-inline-size: 78%; padding: .45rem .65rem; border-radius: 12px; background: var(--mud-kanban-column-bg); align-self: flex-start; }
.mud-chat__msg[data-mine] { align-self: flex-end; background: var(--mud-kanban-accent); color: #fff; }
.mud-chat__msg .mud-chat__author { display: block; font-size: .6875rem; font-weight: 700; opacity: .75; }
.mud-chat__msg p { margin: 0; font-size: .875rem; overflow-wrap: anywhere; }
.mud-chat__msg time { display: block; font-size: .625rem; opacity: .6; text-align: end; }
.mud-chat__empty { margin: auto; color: var(--mud-kanban-muted); font-size: .875rem; }
.mud-chat__composer { display: flex; gap: .5rem; padding: .625rem; border-top: 1px solid var(--mud-kanban-card-border); }
.mud-chat__composer input { flex: 1; min-inline-size: 0; font: inherit; font-size: .875rem; padding: .45rem .65rem; border-radius: 999px;
  border: 1px solid var(--mud-kanban-card-border); background: var(--mud-kanban-column-bg); color: inherit; }
.mud-chat__composer button { font: inherit; font-size: .8125rem; padding: .4rem .9rem; border-radius: 999px; border: 0; cursor: pointer;
  background: var(--mud-kanban-accent); color: #fff; }
.mud-chat__composer button:disabled { opacity: .5; cursor: default; }
@media (max-width: 40rem) {
  .mud-chat { grid-template-columns: 1fr; }
  .mud-chat__side { flex-direction: row; overflow-x: auto; overflow-y: hidden; border-inline-end: 0; border-bottom: 1px solid var(--mud-kanban-card-border); }
  .mud-chat__side h3, .mud-chat__people { display: none; }
  .mud-chat__list { flex-direction: row; }
  .mud-chat__group { width: auto; white-space: nowrap; }
}
`;

export default {
  name: 'kanban',
  version: '1.0.0',
  description: 'Kanban board (columns, cards, drag and move, WIP limits) and a team chat with one group per shift and live presence.',
  requires: { mudtail: '^0.1.0' },

  // --mud-kanban-* on :root, and dark values for the dark theme. Colour tokens also become Tailwind colours.
  tokens: {
    'kanban-column-bg': { light: '#f1f2f4', dark: '#1d2026' },
    'kanban-card-bg': { light: '#ffffff', dark: '#272b33' },
    'kanban-card-border': { light: '#e3e5e9', dark: '#343a44' },
    'kanban-muted': { light: '#6b7280', dark: '#9ca3af' },
    'kanban-accent': 'var(--mud-palette-primary)',
    'kanban-danger': { light: '#d92d20', dark: '#f04438' },
  },
  styles: STYLES,
  icons: {
    kanban: '<rect x="3" y="4" width="5" height="16" rx="1"/><rect x="10" y="4" width="5" height="10" rx="1"/><rect x="17" y="4" width="4" height="13" rx="1"/>',
    chat: '<path d="M4 5h16v11H9l-5 4z"/>',
  },
  messages: {
    ar: {
      'kanban.addCard': 'إضافة بطاقة', 'kanban.add': 'إضافة', 'kanban.cancel': 'إلغاء', 'kanban.placeholder': 'عنوان البطاقة',
      'kanban.moveLeft': 'نقل إلى اليسار', 'kanban.moveRight': 'نقل إلى اليمين', 'kanban.wip': 'الحد الأقصى للعمل الجاري',
      'chat.shifts': 'الورديات', 'chat.team': 'الفريق', 'chat.placeholder': 'اكتب رسالة للوردية', 'chat.send': 'إرسال',
      'chat.online': 'متصل', 'chat.away': 'غائب', 'chat.offline': 'غير متصل', 'chat.empty': 'لا توجد رسائل بعد.',
    },
  },

  setup(ctx) {
    const { mudtail } = ctx;
    const tr = (key, fallback) => ctx.t(key, {}, fallback);
    const timeOf = (at) => new Date(at).toLocaleTimeString(mudtail.intlLocale?.() ?? undefined, { hour: '2-digit', minute: '2-digit' });
    const fmtDay = (due) => new Date(due).toLocaleDateString(mudtail.intlLocale?.() ?? undefined, { month: 'short', day: 'numeric' });

    // ── the board ──
    ctx.component('kanban', (host, opts, emit) => {
      const columns = (opts.columns ?? DEFAULT_COLUMNS).map((c) => ({ ...c, color: c.color ?? COLUMN_COLORS[0] }));
      const editable = opts.editable !== false;
      let cards = (opts.cards ?? DEMO_CARDS).map(normalizeCard);
      let adding = null; // the column whose add form is open
      let drag = null; // the id of the card being dragged

      const root = document.createElement('div');
      root.className = 'mud-kanban';
      root.setAttribute('role', 'region');
      root.setAttribute('aria-label', opts.label ?? tr('kanban.board', 'Board'));
      host.appendChild(root);

      const cardHtml = (card, column, index) => {
        const due = dueState(card.due, Date.now(), card.done);
        const labels = card.labels.map((l) => `<span class="mud-kanban__label" data-tone="${esc(l.tone)}">${esc(l.text)}</span>`).join('');
        const avatars = card.assignees.map((a) => `<span class="mud-kanban__avatar" title="${esc(a.name)}" aria-label="${esc(a.name)}">${esc(a.initials)}</span>`).join('');
        const moves = editable ? `
          <button type="button" class="mud-kanban__move" data-action="left" aria-label="${esc(tr('kanban.moveLeft', 'Move left'))}" ${column === 0 ? 'disabled' : ''}>‹</button>
          <button type="button" class="mud-kanban__move" data-action="right" aria-label="${esc(tr('kanban.moveRight', 'Move right'))}" ${column === columns.length - 1 ? 'disabled' : ''}>›</button>` : '';
        return `<article class="mud-kanban__card" role="listitem" data-card="${esc(card.id)}" tabindex="0"${card.done ? ' data-done' : ''}
            ${editable ? 'draggable="true"' : ''} aria-label="${esc(card.title)}">
            ${labels ? `<div class="mud-kanban__labels">${labels}</div>` : ''}
            <h4 class="mud-kanban__title">${esc(card.title)}</h4>
            ${card.description ? `<p class="mud-kanban__desc">${esc(card.description)}</p>` : ''}
            <footer class="mud-kanban__meta">
              ${card.due ? `<span class="mud-kanban__due" data-state="${due ?? 'planned'}">${esc(fmtDay(card.due))}</span>` : ''}
              <span class="mud-kanban__avatars">${avatars}</span>${moves}
            </footer>
          </article>`;
      };

      const columnHtml = (col, ci) => {
        const list = cardsIn(cards, col.id);
        const over = wipOver(cards, col.id, col.wip);
        const footer = editable && adding === col.id
          ? `<form class="mud-kanban__form" data-form="${esc(col.id)}">
               <input name="title" autocomplete="off" required placeholder="${esc(tr('kanban.placeholder', 'Card title'))}" aria-label="${esc(tr('kanban.placeholder', 'Card title'))}">
               <div class="mud-kanban__form-actions">
                 <button type="submit">${esc(tr('kanban.add', 'Add'))}</button>
                 <button type="button" data-action="cancel">${esc(tr('kanban.cancel', 'Cancel'))}</button>
               </div>
             </form>`
          : editable ? `<button type="button" class="mud-kanban__add" data-action="open" data-column="${esc(col.id)}">+ ${esc(tr('kanban.addCard', 'Add card'))}</button>` : '';
        return `<section class="mud-kanban__col" data-column="${esc(col.id)}" style="--mud-kanban-lane:${esc(col.color)}"${over ? ' data-wip-over' : ''} aria-label="${esc(col.title)}">
            <header class="mud-kanban__head">
              <h3>${esc(col.title)}</h3>
              <span class="mud-kanban__count" aria-label="${list.length} cards">${list.length}${col.wip ? `/${col.wip}` : ''}</span>
            </header>
            <div class="mud-kanban__list" role="list" data-list="${esc(col.id)}" data-index="${ci}">
              ${list.map((c, i) => cardHtml(c, ci, i)).join('')}
            </div>
            ${footer}
            ${over ? `<p class="mud-kanban__desc" role="status">${esc(tr('kanban.wip', 'Work-in-progress limit reached'))}</p>` : ''}
          </section>`;
      };

      const render = () => {
        root.innerHTML = columns.map(columnHtml).join('');
        if (adding) root.querySelector(`form[data-form="${CSS.escape(adding)}"] input`)?.focus();
      };

      const apply = (result, extra = {}) => {
        cards = result.cards;
        emit('move', { card: cards.find((c) => c.id === extra.id), from: result.from, to: result.to, index: result.index });
        render();
      };

      const indexOf = (list, slot) => {
        const kids = [...list.children];
        return kids.slice(0, kids.indexOf(slot)).filter((n) => n.matches('.mud-kanban__card') && n.dataset.card !== drag).length;
      };
      const clearSlot = () => root.querySelector('.mud-kanban__slot')?.remove();

      root.addEventListener('click', (e) => {
        const btn = e.target.closest('[data-action]');
        if (!btn) return;
        const action = btn.dataset.action;
        if (action === 'open') { adding = btn.dataset.column; render(); return; }
        if (action === 'cancel') { adding = null; render(); return; }
        const cardEl = btn.closest('[data-card]');
        if (!cardEl) return;
        const id = cardEl.dataset.card;
        const card = cards.find((c) => c.id === id);
        const ci = columns.findIndex((c) => c.id === card.column);
        const target = columns[ci + (action === 'left' ? -1 : 1)];
        if (target) apply({ ...moveCard(cards, id, target.id), }, { id });
      });

      root.addEventListener('submit', (e) => {
        const form = e.target.closest('form[data-form]');
        if (!form) return;
        e.preventDefault();
        const title = form.elements.title.value.trim();
        if (!title) return;
        const column = form.dataset.form;
        const id = `card-${Date.now().toString(36)}`;
        cards = addCard(cards, column, title, id);
        adding = null;
        emit('add', { card: cards.find((c) => c.id === id) });
        render();
      });

      root.addEventListener('keydown', (e) => {
        if (!e.altKey || !['ArrowLeft', 'ArrowRight'].includes(e.key)) return;
        const cardEl = e.target.closest('[data-card]');
        if (!cardEl) return;
        e.preventDefault();
        const card = cards.find((c) => c.id === cardEl.dataset.card);
        const ci = columns.findIndex((c) => c.id === card.column);
        const target = columns[ci + (e.key === 'ArrowLeft' ? -1 : 1)];
        if (target) {
          apply(moveCard(cards, card.id, target.id), { id: card.id });
          root.querySelector(`[data-card="${CSS.escape(card.id)}"]`)?.focus();
        }
      });

      if (editable) {
        root.addEventListener('dragstart', (e) => {
          const cardEl = e.target.closest('[data-card]');
          if (!cardEl) return;
          drag = cardEl.dataset.card;
          cardEl.classList.add('is-dragging');
          e.dataTransfer.effectAllowed = 'move';
          e.dataTransfer.setData('text/plain', drag);
        });
        root.addEventListener('dragover', (e) => {
          const list = e.target.closest('[data-list]');
          if (!list || !drag) return;
          e.preventDefault();
          e.dataTransfer.dropEffect = 'move';
          clearSlot();
          const slot = document.createElement('div');
          slot.className = 'mud-kanban__slot';
          const after = [...list.querySelectorAll('.mud-kanban__card:not(.is-dragging)')].find((el) => {
            const r = el.getBoundingClientRect();
            return e.clientY < r.top + r.height / 2;
          });
          list.insertBefore(slot, after ?? null);
        });
        root.addEventListener('drop', (e) => {
          const list = e.target.closest('[data-list]');
          const slot = root.querySelector('.mud-kanban__slot');
          if (!list || !drag) return;
          e.preventDefault();
          const index = slot && slot.parentElement === list ? indexOf(list, slot) : Infinity;
          clearSlot();
          const id = drag;
          drag = null;
          apply(moveCard(cards, id, list.dataset.list, index), { id });
        });
        root.addEventListener('dragend', () => {
          drag = null;
          clearSlot();
          root.querySelector('.is-dragging')?.classList.remove('is-dragging');
        });
      }

      render();

      return {
        getCards: () => cards.map((c) => ({ ...c })),
        /** Replaces every card (for example after a server refresh). */
        setCards(list) { cards = list.map(normalizeCard); render(); },
        /** Adds a card at the end of a column; returns it. */
        addCard(column, title) {
          const id = `card-${Date.now().toString(36)}`;
          cards = addCard(cards, column, title, id);
          render();
          return cards.find((c) => c.id === id);
        },
        /** Moves a card; emits move like a drag does. */
        moveCard(id, column, index = Infinity) { apply(moveCard(cards, id, column, index), { id }); },
        getElement: () => root,
        dispose() { root.remove(); },
      };
    });

    // ── the team chat: one group per shift, a presence list, and the thread of the selected group ──
    ctx.component('team-chat', (host, opts, emit) => {
      const members = opts.members ?? DEMO_MEMBERS;
      const shifts = opts.shifts ?? DEMO_SHIFTS;
      const me = opts.me ?? members[0].id;
      const byId = new Map(members.map((m) => [m.id, m]));
      const presence = new Map(members.map((m) => [m.id, opts.presence?.[m.id] ?? 'offline']));
      const logs = Object.fromEntries(shifts.map((s) => [s.id, [...(opts.messages?.[s.id] ?? DEMO_MESSAGES[s.id] ?? [])]]));
      const unread = new Map();
      const mine = shiftsFor(shifts, me);
      let active = mine[0]?.id ?? null;
      const nameOf = (id) => (id === me ? tr('chat.you', 'You') : byId.get(id)?.name ?? id);
      const stateLabel = (s) => tr(`chat.${s}`, { online: 'Online', away: 'Away', offline: 'Offline' }[s]);
      const tr = (key, fallback) => ctx.t(key, {}, fallback);

      const root = document.createElement('div');
      root.className = 'mud-chat';
      root.setAttribute('role', 'region');
      root.setAttribute('aria-label', opts.label ?? tr('chat.team', 'Team chat'));
      root.innerHTML = `
        <aside class="mud-chat__side">
          <h3>${esc(tr('chat.shifts', 'Shifts'))}</h3>
          <ul class="mud-chat__list" data-slot="groups" role="list"></ul>
          <h3 class="mud-chat__people-title">${esc(tr('chat.team', 'Team'))}</h3>
          <ul class="mud-chat__list mud-chat__people" data-slot="people" role="list"></ul>
        </aside>
        <section class="mud-chat__main">
          <header class="mud-chat__head" data-slot="head"></header>
          <ol class="mud-chat__log" data-slot="log" aria-live="polite"></ol>
          <form class="mud-chat__composer" data-slot="composer">
            <input name="text" autocomplete="off" aria-label="${esc(tr('chat.placeholder', 'Write a message to the shift'))}" placeholder="${esc(tr('chat.placeholder', 'Write a message to the shift'))}">
            <button type="submit">${esc(tr('chat.send', 'Send'))}</button>
          </form>
        </section>`;
      host.appendChild(root);
      const slot = (name) => root.querySelector(`[data-slot="${name}"]`);

      const renderGroups = () => {
        slot('groups').innerHTML = mine.map((s) => {
          const online = s.memberIds.filter((id) => presence.get(id) === 'online').length;
          const count = unread.get(s.id) ?? 0;
          return `<li><button type="button" class="mud-chat__group" data-shift="${esc(s.id)}" aria-pressed="${s.id === active}">
              <span class="mud-chat__name">${esc(s.name)}<small>${online}/${s.memberIds.length} ${esc(tr('chat.online', 'online'))}</small></span>
              ${count ? `<span class="mud-chat__unread" aria-label="${count} unread">${count}</span>` : ''}
            </button></li>`;
        }).join('');
      };

      const renderPeople = () => {
        slot('people').innerHTML = members.map((m) => {
          const state = presence.get(m.id);
          return `<li class="mud-chat__person" data-member="${esc(m.id)}" title="${esc(stateLabel(state))}">
              <span class="mud-chat__dot" data-state="${state}"></span>
              <span class="mud-chat__name">${esc(nameOf(m.id))}</span>
            </li>`;
        }).join('');
      };

      const renderHead = () => {
        const shift = shifts.find((s) => s.id === active);
        const head = slot('head');
        if (!shift) { head.innerHTML = `<h3>${esc(tr('chat.none', 'No shift'))}</h3>`; return; }
        const online = shift.memberIds.filter((id) => presence.get(id) === 'online').length;
        head.innerHTML = `<div style="flex:1;min-inline-size:0"><h3>${esc(shift.name)}</h3>
            <p>${shift.memberIds.map(nameOf).map(esc).join(', ')} · ${online} ${esc(tr('chat.online', 'online'))}</p></div>`;
      };

      const renderLog = () => {
        const log = slot('log');
        const list = logs[active] ?? [];
        if (!active) { log.innerHTML = `<li class="mud-chat__empty">${esc(tr('chat.none', 'No shift'))}</li>`; return; }
        log.innerHTML = list.length
          ? list.map((m) => `<li class="mud-chat__msg"${m.from === me ? ' data-mine' : ''}>
              <span class="mud-chat__author">${esc(nameOf(m.from))}</span>
              <p>${esc(m.text)}</p>
              <time datetime="${new Date(m.at).toISOString()}">${esc(timeOf(m.at))}</time>
            </li>`).join('')
          : `<li class="mud-chat__empty">${esc(tr('chat.empty', 'No messages yet.'))}</li>`;
        log.scrollTop = log.scrollHeight;
      };

      const renderAll = () => { renderGroups(); renderPeople(); renderHead(); renderLog(); };
      const select = (shiftId) => {
        active = shiftId;
        unread.delete(shiftId);
        renderGroups(); renderHead(); renderLog();
        emit('select', { shift: shiftId });
      };

      root.addEventListener('click', (e) => {
        const btn = e.target.closest('[data-shift]');
        if (btn && btn.dataset.shift !== active) select(btn.dataset.shift);
      });

      const composer = slot('composer');
      composer.addEventListener('submit', (e) => {
        e.preventDefault();
        const input = composer.elements.text;
        const text = input.value.trim();
        if (!text || !active) return;
        const message = { id: `msg-${Date.now().toString(36)}`, from: me, text, at: Date.now() };
        logs[active] = [...logs[active], message];
        input.value = '';
        renderLog();
        emit('send', { shift: active, message });
      });

      renderAll();

      return {
        /** Sets a member's state: 'online', 'away' or 'offline'. */
        setPresence(memberId, state) {
          if (!PRESENCE_STATES.includes(state) || !byId.has(memberId)) return;
          presence.set(memberId, state);
          renderGroups(); renderPeople(); renderHead();
          emit('presence', { member: memberId, state });
        },
        /** A message from the server for a shift; counted as unread unless the group is open. */
        receive(shiftId, from, text, at = Date.now()) {
          if (!logs[shiftId]) return;
          const message = { id: `msg-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 6)}`, from, text, at };
          logs[shiftId] = [...logs[shiftId], message];
          if (shiftId === active) renderLog(); else { unread.set(shiftId, (unread.get(shiftId) ?? 0) + 1); renderGroups(); }
        },
        select,
        messages: (shiftId) => (logs[shiftId] ?? []).map((m) => ({ ...m })),
        getElement: () => root,
        dispose() { root.remove(); },
      };
    });

    // ── the API: getPlugin('kanban') in JS; mud.InvokeAsync<IJSObjectReference>("plugin", "kanban") in C# ──
    return {
      normalizeCard, cardsIn, moveCard, addCard, wipOver, shiftsFor, appendMessage, dueState, initialsOf,
      defaultColumns: () => DEFAULT_COLUMNS.map((c) => ({ ...c })),
      demoCards: () => DEMO_CARDS.map((c) => ({ ...c })),
    };
  },
};
