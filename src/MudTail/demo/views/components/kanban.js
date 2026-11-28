// Components ▸ Plugins ▸ Kanban: the sample plugin's board and team chat, live, in a dock, and its API.
import { use, hasPlugin, createComponent, createMudButton, MudDock, t } from 'mudtail';
import kanban, { DEFAULT_COLUMNS, DEMO_CARDS, DEMO_MEMBERS, DEMO_SHIFTS } from '../../plugins/kanban.plugin.js';
import { componentPage, esc } from './page.js';

const ensure = () => { if (!hasPlugin('kanban')) use(kanban); };

const log = (text) => {
  const p = document.createElement('p');
  p.className = 'cp-tree-log';
  p.setAttribute('role', 'status');
  p.textContent = text;
  return p;
};

/** The board on its own, with the events it raises. */
function mountBoard(el) {
  ensure();
  const host = document.createElement('div');
  const status = log(t('demo.kb.hint', {}, 'Drag a card, use the arrows, or add one. Alt + ← / → moves the focused card.'));
  const handle = createComponent('kanban', host, { columns: DEFAULT_COLUMNS, cards: DEMO_CARDS }, {
    move: (e) => { status.textContent = t('demo.kb.moved', { title: e.card.title, from: e.from, to: e.to }, '"{title}": {from} → {to}'); },
    add: (e) => { status.textContent = t('demo.kb.added', { title: e.card.title }, 'Added "{title}".'); },
  });
  el.append(host, status);
  return () => handle.dispose();
}

/** The team chat: one group per shift, presence, and messages from the server. */
function mountChat(el) {
  ensure();
  const host = document.createElement('div');
  const status = log(t('demo.kb.chatHint', {}, 'Layla is in two shifts, so she sees two groups. Each group is its own conversation.'));
  const handle = createComponent('team-chat', host, { members: DEMO_MEMBERS, shifts: DEMO_SHIFTS, me: 'layla', presence: { layla: 'online', omar: 'online', sara: 'away' } }, {
    send: (e) => { status.textContent = t('demo.kb.sent', { shift: e.shift }, 'send → {shift}: your server would store this message.'); },
    select: (e) => { status.textContent = t('demo.kb.selected', { shift: e.shift }, 'select → {shift}'); },
  });
  // Simulated live logins: a random member changes state every few seconds. A real page gets these from the server.
  const states = ['online', 'away', 'offline'];
  const timer = setInterval(() => {
    const member = DEMO_MEMBERS[Math.floor(Math.random() * DEMO_MEMBERS.length)];
    const state = states[Math.floor(Math.random() * states.length)];
    handle.setPresence(member.id, state);
  }, 4000);
  const bar = document.createElement('div');
  bar.className = 'cp-row';
  bar.append(
    createMudButton({ variant: 'outlined', size: 'small', text: t('demo.kb.receive', {}, 'Receive a message'), onClick: () => {
      handle.receive('night', 'dalia', t('demo.kb.incoming', {}, 'Night shift starts at 22:00, cover the east dock.'));
      status.textContent = t('demo.kb.unread', {}, 'Night shift has a new message; it shows as unread until you open it.');
    } }),
  );
  el.append(bar, host, status);
  return () => { clearInterval(timer); handle.dispose(); };
}

/** Both as dock panels: the board in the centre, the chat beside it. */
function mountDock(el) {
  ensure();
  el.style.height = '34rem';
  el.style.position = 'relative';
  const instances = [];
  const dock = new MudDock({
    definitions: [
      {
        key: 'board', title: t('demo.kb.boardTitle', {}, 'Holiday sale'), icon: '', allowMultiple: false,
        render() {
          const host = document.createElement('div');
          host.style.height = '100%';
          host.style.overflow = 'auto';
          const handle = createComponent('kanban', host, { columns: DEFAULT_COLUMNS, cards: DEMO_CARDS });
          instances.push(handle);
          return { element: host, dispose: () => handle.dispose() };
        },
      },
      {
        key: 'chat', title: t('demo.kb.chatTitle', {}, 'Team chat'), icon: '', allowMultiple: false,
        render() {
          const host = document.createElement('div');
          host.style.height = '100%';
          const handle = createComponent('team-chat', host, { members: DEMO_MEMBERS, shifts: DEMO_SHIFTS, me: 'layla', presence: { layla: 'online', omar: 'online' } });
          instances.push(handle);
          return { element: host, dispose: () => handle.dispose() };
        },
      },
    ],
    defaultLayout: (m) => ({
      root: m.newSplit('row', [
        m.newGroup([m.createPanel('board')], { weight: 3, tabsAtBottom: false }),
        m.newGroup([m.createPanel('chat')], { weight: 1.7, tabsAtBottom: false }),
      ]),
      left: [],
      right: [],
    }),
    storageKey: null,
  });
  el.appendChild(dock.getElement());
  return () => { dock.dispose(); instances.length = 0; };
}

export const KANBAN_PAGE = {
  id: 'kanban', label: 'Kanban', icon: 'dashboard',
  render: () => componentPage({
    title: 'Kanban', trail: ['Components', 'Plugins'], kinds: ['Plugin', 'JS', 'Dock', 'Blazor'],
    lead: 'A board of columns and cards, and a team chat with one group per shift and live presence, from the sample <code>kanban</code> plugin (<code>demo/plugins/kanban.plugin.js</code>). Both are components, so they run in any page, in a MudDock panel, or from Blazor. The data is local here: your server supplies the cards, the members and the messages through options, and receives the events.',
    examples: [
      {
        title: 'Board',
        description: 'Columns with a count, an optional work-in-progress limit (the header turns red past it), cards with labels, due dates and assignees. Drag cards between columns, move them with the arrows, or add one.',
        code: `
          import { use, createComponent } from 'mudtail';
          import kanban from './plugins/kanban.plugin.js';

          use(kanban);
          const board = createComponent('kanban', host, {
            columns: [{ id: 'ideas', title: 'Ideas', color: '#2fb8d6' }, { id: 'progress', title: 'In progress', color: '#7bd33b', wip: 4 }],
            cards: [{ id: 'c1', column: 'ideas', title: 'Holiday sale landing page', assignees: [{ name: 'Layla Hassan' }] }],
          }, {
            move: ({ card, from, to, index }) => …,   // save the new order on the server
            add: ({ card }) => …,
          });
          board.dispose();`,
        mount: mountBoard,
      },
      {
        title: 'Team chat, one group per shift',
        description: 'Each shift the member belongs to is its own group, with its own messages and unread count. The team list shows who is online, away or offline. The presence here is simulated: call <code>setPresence</code> from your live connection.',
        code: `
          const chat = createComponent('team-chat', host, {
            members: [{ id: 'layla', name: 'Layla Hassan' }, { id: 'omar', name: 'Omar Adel' }],
            shifts: [{ id: 'morning', name: 'Morning shift', memberIds: ['layla', 'omar'] }],
            me: 'layla',
            presence: { omar: 'online' },
          }, {
            send: ({ shift, message }) => …,     // store and broadcast to the shift
            select: ({ shift }) => …,
          });
          chat.setPresence('omar', 'away');       // from the live connection
          chat.receive('morning', 'omar', 'Stock count is done.');`,
        mount: mountChat,
      },
      {
        title: 'In a dock',
        description: 'Both as panels of <code>MudDock</code>: each definition\'s <code>render</code> creates the component and returns <code>{ element, dispose }</code>. Drag the tabs to rearrange them.',
        code: `
          import { MudDock } from 'mudtail';

          const dock = new MudDock({
            definitions: [
              { key: 'board', title: 'Holiday sale', render() {
                  const host = document.createElement('div');
                  const handle = createComponent('kanban', host, { columns, cards });
                  return { element: host, dispose: () => handle.dispose() };
              } },
              { key: 'chat', title: 'Team chat', render() { … createComponent('team-chat', host, { members, shifts, me }) … } },
            ],
            defaultLayout: (m) => ({ root: m.newSplit('row', [m.newGroup([m.createPanel('board')], { weight: 3 }), m.newGroup([m.createPanel('chat')])]), left: [], right: [] }),
          });
          container.appendChild(dock.getElement());`,
        mount: mountDock,
      },
      {
        title: 'Blazor',
        description: 'Load the plugin once, then create the board or the chat from C#. Events come back through <code>OnMudEvent</code>.',
        language: 'Razor / C#',
        code: `
          @code {
              ElementReference host;
              IJSObjectReference? board;

              protected override async Task OnAfterRenderAsync(bool firstRender)
              {
                  if (!firstRender) return;
                  var mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
                  await mud.InvokeAsync<JsonElement>("loadPlugin", "./_content/MyCompany.Plugins/kanban.plugin.js");
                  board = await mud.InvokeAsync<IJSObjectReference>("create", "kanban", host,
                      new { columns = Columns, cards = Cards }, DotNetObjectReference.Create(this));
              }

              [JSInvokable] public Task OnMudEvent(string name, JsonElement payload)
                  => name == "move" ? SaveMoveAsync(payload) : Task.CompletedTask;

              public async ValueTask DisposeAsync() { if (board is not null) await board.InvokeVoidAsync("dispose"); }
          }`,
      },
    ],
    api: [
      { title: 'Board options', rows: [
        ['columns', '<code>{ id, title, color, wip? }</code> in order. <code>wip</code> is the work-in-progress limit; the header turns red when a column is over it.'],
        ['cards', '<code>{ id, column, title, description?, labels?, assignees?, due?, done? }</code>. <code>labels</code> take a <code>tone</code>: primary, success, warning or info.'],
        ['editable', '<code>false</code> makes the board read-only.'],
      ] },
      { title: 'Board events and methods', rows: [
        ['move', '<code>{ card, from, to, index }</code> after a drag, an arrow or Alt + arrow. Save the new order here.'],
        ['add', '<code>{ card }</code> when a new card is submitted.'],
        ['getCards(), setCards(list), addCard(column, title), moveCard(id, column, index?)', 'Read or change the board from your code. <code>moveCard</code> raises <code>move</code> too.'],
      ] },
      { title: 'Team chat options', rows: [
        ['members', '<code>{ id, name }</code> for everyone in the team.'],
        ['shifts', '<code>{ id, name, memberIds }</code>. Each shift is one group; a member sees the groups they are in.'],
        ['me', 'The signed-in member\'s id: their messages are on the right, and their groups are listed.'],
        ['presence', 'A map of member id to <code>\'online\'</code>, <code>\'away\'</code> or <code>\'offline\'</code>.'],
        ['messages', 'A map of shift id to its existing messages (<code>{ id, from, text, at }</code>).'],
      ] },
      { title: 'Team chat events and methods', rows: [
        ['send', '<code>{ shift, message }</code> when the member sends. The message is shown at once; your server should store and broadcast it.'],
        ['select', '<code>{ shift }</code> when a group is opened.'],
        ['setPresence(member, state), receive(shift, from, text)', 'Your live connection calls these: a member logs in or out, or a message arrives. A message to a group that is not open counts as unread.'],
        ['messages(shift), select(shift)', 'Read a group\'s log, or open one from code.'],
      ] },
      { title: 'Plugin', rows: [
        ['use(kanban)', 'Registers <code>kanban</code> and <code>team-chat</code>, their styles, tokens and icons.'],
        ['getPlugin(\'kanban\')', '<code>moveCard(cards, id, column, index)</code>, <code>addCard</code>, <code>wipOver(cards, column, wip)</code>, <code>shiftsFor(shifts, member)</code>, <code>dueState(due)</code>, <code>defaultColumns()</code>, <code>demoCards()</code>. Pure functions, with no DOM.'],
        ['Tokens', '<code>--mud-kanban-column-bg</code>, <code>--mud-kanban-card-bg</code>, <code>--mud-kanban-card-border</code>, <code>--mud-kanban-muted</code>, <code>--mud-kanban-accent</code>, <code>--mud-kanban-danger</code>. They follow the light and dark themes.'],
      ] },
    ],
  }),
};
