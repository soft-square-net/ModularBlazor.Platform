// Demo page: Windows (openWindow, the window manager, the taskbar) — several non-modal windows at once, each usable
// while the others are open, with the keyboard, in Arabic (RTL) and in dark mode.
import { openWindow, getWindowManager, createMudButton, MudMonaco, MudMonacoDiff, t, showToast } from 'mudtail';
import { componentPage } from './page.js';

const NOTE = () => `
  <div class="mud-dialog-content">
    <p>${t('This window is non-modal: the page and the other windows stay usable. Drag it by its title bar, resize it from any edge, double-click the bar to maximise it.')}</p>
    <label class="cp-win__field">${t('Your note')}
      <textarea rows="4" class="cp-win__textarea" placeholder="${t('Type here, then click another window')}"></textarea>
    </label>
  </div>`;

const ORIGINAL = `{
  "title": "Budget approved",
  "summary": "The council approved the budget.",
  "tags": ["council", "budget"],
  "status": "draft"
}`;

const MODIFIED = `{
  "title": "Budget approved after a late vote",
  "summary": "The council approved the budget.",
  "tags": ["council", "budget", "city"],
  "status": "published",
  "titleAr": "إقرار الميزانية بعد تصويت متأخر"
}`;

function button(label, onClick, variant = 'outlined') {
  return createMudButton({ text: label, variant, color: 'primary', size: 'small', onClick });
}

let count = 0;

function openNotes() {
  count++;
  return openWindow({ title: t('Notes {n}', { n: count }), content: NOTE(), width: 420, height: 300 });
}

function openCode() {
  const editor = new MudMonaco({ value: ORIGINAL, language: 'json', languages: ['json', 'plaintext'] });
  const body = document.createElement('div');
  body.className = 'cp-win__editor';
  body.appendChild(editor.getElement());
  return openWindow({ title: t('Code editor'), content: { getElement: () => body, dispose: () => editor.dispose() }, width: 560, height: 380 });
}

function openDiff() {
  const diff = new MudMonacoDiff({ original: ORIGINAL, modified: MODIFIED, language: 'json', originalLabel: t('Version 3'), modifiedLabel: t('Version 4') });
  return openWindow({ title: t('Compare versions'), content: diff, width: 820, height: 420 });
}

function mountDesktop(preview) {
  const row = document.createElement('div');
  row.className = 'cp-win__row';
  row.append(
    button(t('Open a notes window'), openNotes, 'filled'),
    button(t('Open a code editor window'), openCode),
    button(t('Open a diff window'), openDiff),
    button(t('Close all'), () => getWindowManager().closeAll(), 'text'),
  );
  const status = document.createElement('p');
  status.className = 'cp-win__status';
  status.setAttribute('aria-live', 'polite');
  const show = () => {
    const list = getWindowManager().list();
    status.textContent = list.length
      ? t('{count} open: {titles}', { count: list.length, titles: list.map((w) => `${w.getTitle()} (${t(w.getState())})`).join(', ') })
      : t('No windows open.');
  };
  const off = getWindowManager().onChange(show);
  const timer = setInterval(show, 1000);
  show();
  preview.append(row, status);
  return () => { off(); clearInterval(timer); };
}

// The markup Blazor's ModuleDialogHost renders for a module dialog shown as a window; attach() adds the behaviour
// without touching the children (Blazor owns them).
const EDGES = ['n', 's', 'e', 'w', 'ne', 'nw', 'se', 'sw'];
let adopted = 0;

function frameMarkup(id, title) {
  return `
    <header class="mud-window__bar" data-window-drag tabindex="0">
      <span class="mud-window__title" data-window-title id="${id}-title">${title}</span>
      <div class="mud-window__actions">
        <button type="button" class="mud-window__action" data-window-action="minimize" aria-label="${t('window.minimize', {}, 'Minimise')}">–</button>
        <button type="button" class="mud-window__action" data-window-action="maximize" aria-label="${t('window.maximize', {}, 'Maximise')}">□</button>
        <button type="button" class="mud-window__action" data-window-close aria-label="${t('common.close', {}, 'Close')}">✕</button>
      </div>
    </header>
    <div class="mud-window__body">
      <div class="mud-dialog-content"><p>${t('A frame rendered by the host (as Blazor does), adopted by the window manager.')}</p></div>
      <div class="mud-dialog-actions"><button type="button" class="mud-button-root mud-button-filled mud-button-primary mud-button-medium" data-close>${t('Done')}</button></div>
    </div>
    ${EDGES.map((e) => `<div class="mud-window__resize mud-window__resize--${e}" data-window-resize="${e}" aria-hidden="true"></div>`).join('')}`;
}

function openAdopted() {
  adopted++;
  const id = `adopted-${adopted}`;
  const frame = document.createElement('section');
  frame.className = 'mud-window module-window';
  frame.setAttribute('role', 'dialog');
  frame.setAttribute('aria-modal', 'false');
  frame.setAttribute('aria-labelledby', `${id}-title`);
  frame.tabIndex = -1;
  const title = t('Module window {n}', { n: adopted });
  frame.innerHTML = frameMarkup(id, title);
  document.body.appendChild(frame);
  // What the host does on first render: runtime.attachWindow(frame, options, dotNetRef).
  const win = getWindowManager().attach(frame, { id, title, width: '480px', height: '260px', onClose: () => remove() });
  const remove = () => { win.dispose(); frame.remove(); }; // Blazor removes the frame, then disposes the handle
  frame.querySelectorAll('[data-window-close], [data-close]').forEach((b) => b.addEventListener('click', remove));
}

function mountAdopted(preview) {
  const row = document.createElement('div');
  row.className = 'cp-win__row';
  row.append(button(t('Open a module window'), openAdopted, 'filled'));
  preview.append(row);
}

function mountSlot(preview) {
  const slot = document.createElement('div');
  slot.className = 'cp-win__slot';
  let inSlot = false;
  const toggle = button(t('Show the taskbar in this slot'), () => {
    inSlot = !inSlot;
    getWindowManager().setTaskbar(inSlot ? slot : null);
    toggle.querySelector('span')?.replaceChildren(document.createTextNode(inSlot ? t('Back to the floating taskbar') : t('Show the taskbar in this slot')));
    if (!getWindowManager().list().length) showToast(t('Open a window to see its button here.'), 'info');
  });
  preview.append(toggle, slot);
  return () => { if (inSlot) getWindowManager().setTaskbar(null); };
}

export const WINDOWS_PAGE = {
  id: 'windows', label: 'Windows', icon: 'dock',
  render: () => componentPage({
    title: 'Windows',
    kinds: ['JS', 'Blazor'],
    lead: '<code>openWindow</code> opens a non-modal window: drag it by its title bar, resize it from any edge or corner, minimise it to the taskbar, maximise and restore it. Any number can be open, and a click brings one to the front. <code>MudDialog</code> stays the modal dialog. Module dialogs open as windows from Blazor with <code>DialogOptions.Window</code>.',
    examples: [{
      title: 'Several windows at once',
      description: 'Open two or three, type in one, click another: each stays usable. Switch the page to Arabic: new windows cascade from the right, open ones mirror, and the buttons sit on the left of the title bar. Switch to dark mode: windows follow the theme.',
      mount: mountDesktop,
      code: `
        import { openWindow, getWindowManager } from 'mudtail';

        const win = openWindow({
          title: 'Notes', content: element,      // an element, HTML, or { getElement(), dispose() }
          width: 420, height: 300,                // px or a CSS length ('60vw')
          onClose: () => save(),                  // return false to keep it open
          onStateChange: (state) => …,            // 'normal' | 'minimized' | 'maximized'
        });
        win.minimize(); win.restore(); win.maximize(); win.focus(); win.close();
        getWindowManager().list();                // back to front`,
    }, {
      title: 'The taskbar in a slot of the shell',
      description: 'Without a slot the taskbar floats at the bottom of the page while a window is open. A layout gives it a place with <code>setTaskbar(element)</code>, e.g. in its footer.',
      mount: mountSlot,
      code: `getWindowManager().setTaskbar(document.querySelector('#taskbar-slot'));   // null: back to floating`,
    }, {
      title: 'Frames the host renders (Blazor)',
      description: 'Blazor renders its own frame (title bar, body, resize handles) and hands it to <code>getWindowManager().attach(frame, options)</code>, which sets only inline styles and <code>data-state</code> on it. Open two: both stay usable beside the windows above.',
      mount: mountAdopted,
      code: `
        <section class="mud-window" role="dialog" aria-modal="false" aria-labelledby="t1">
          <header class="mud-window__bar" data-window-drag tabindex="0">
            <span class="mud-window__title" data-window-title id="t1">Title</span>
            <div class="mud-window__actions">
              <button data-window-action="minimize">…</button> <button data-window-action="maximize">…</button>
              <button @onclick="Dialog.Cancel">✕</button>
            </div>
          </header>
          <div class="mud-window__body">…</div>
          <div class="mud-window__resize" data-window-resize="se"></div>   <!-- n s e w ne nw se sw -->
        </section>

        var handle = await runtime.InvokeAsync<IJSObjectReference>("attachWindow", frame,
            new { title, width = "640px", height = "480px" }, DotNetObjectReference.Create(this));`,
    }, {
      title: 'From Blazor: a module dialog as a window',
      language: 'C#',
      code: `
        // A dialog stays a dialog unless the caller asks for a window:
        var result = await Dialogs.ShowAsync("Module.DynamicFields/preview", new { kind = "post.news" },
            new DialogOptions { Window = new WindowOptions { Width = "900px", Height = "70vh" } });

        // Or don't wait for it: the window stays open while the page goes on.
        _ = Dialogs.ShowAsync("Module.Storage/file-browser", null, new() { Window = new() });`,
    }],
    api: [{
      title: 'Keyboard',
      rows: [
        ['Tab', 'Moves through the window and on to the page: windows never trap the focus (modal dialogs do)'],
        ['Arrow keys (title bar focused)', 'Move the window 10 px; with Ctrl, 50 px'],
        ['Shift + arrow keys', 'Resize it (from the bottom corner opposite the title)'],
        ['Enter / Space (title bar)', 'Maximise or restore'],
        ['Escape', 'Puts a keyboard move back; closes the window only with <code>closeOnEscape</code> (its content keeps Escape)'],
        ['Alt + F6', 'The next window'],
        ['Taskbar: ← → Home End', 'Between buttons; Enter restores a window, or minimises the active one'],
      ],
    }, {
      title: 'Screen readers',
      rows: [
        ['role="dialog" aria-modal="false"', 'Named by its title; the title bar describes its keys'],
        ['Taskbar', '<code>role="toolbar"</code>, buttons with <code>aria-pressed</code> for the active window'],
        ['Announcements', 'Minimised, maximised and restored, in a polite live region'],
      ],
    }, {
      title: 'Options',
      rows: [
        ['id, title, content', 'content: an element, HTML, or { getElement(), dispose() }'],
        ['width, height, x, y, minWidth, minHeight', 'Pixels or CSS lengths; without x / y, windows cascade from the inline-start corner'],
        ['resizable, minimizable, maximizable, maximized', 'Default true, true, true, false'],
        ['closeOnEscape', 'Default false'],
        ['onClose, onFocus, onStateChange', 'onClose returning false keeps the window open'],
      ],
    }, {
      title: 'Manager',
      rows: [
        ['getWindowManager()', 'list(), active(), get(id), cycle(), closeAll(), setTaskbar(el), onChange(fn)'],
        ['attach(frame, options)', 'Adds the behaviour to a frame the caller rendered (Blazor); never touches its children'],
        ['trapFocus(el)', 'Keeps Tab inside a modal dialog; returns release()'],
      ],
    }],
  }),
};
