// Tutorials ▸ MudTail Lite: four steps, each a page. The live examples are iframes that load only Lite's files
// (demo/lite/liveExample.js); the code beside each one is the code that runs in it.
import { componentPage } from './page.js';
import { cssExample, jsExample } from '../../lite/liveExample.js';

const TRAIL = ['Tutorials', 'MudTail Lite'];

/** A step with only code: no preview box. */
const codeOnly = (example) => ({ ...example, mount: (el) => { el.hidden = true; } });

const table = (head, rows) => `
  <div class="cp-api__scroll"><table class="cp-api__table cp-table">
    <thead><tr>${head.map((h) => `<th scope="col">${h}</th>`).join('')}</tr></thead>
    <tbody>${rows.map(([first, ...cells]) => `<tr><th scope="row">${first}</th>${cells.map((c) => `<td>${c}</td>`).join('')}</tr>`).join('')}</tbody>
  </table></div>`;

const START = {
  title: 'MudTail Lite: start here', kinds: ['CSS', 'JS'],
  lead: 'MudTail Lite is the core of MudTail in two small files: one stylesheet and one script. Everything else, such as tabs, dialogs and the data table, is a separate part that you add when a page needs it.',
  examples: [
    {
      title: 'Is Lite right for your site?',
      code: false,
      html: table(['What you are building', 'Use'], [
        ['A public site, a landing page or a form that needs buttons, fields and cards', 'Lite'],
        ['The same, with one or two larger parts such as tabs or a data table', 'Lite, plus those parts'],
        ['An admin application with tables, dialogs and docked panels on most pages', 'The full version'],
        ['A Blazor application on the platform\'s layouts', 'The full version. The layouts load it already, and Lite has no Blazor build.'],
      ]),
    },
    {
      title: 'What it saves',
      description: 'Sizes of the built files, in kilobytes, before and after gzip. GSAP and Lucide are not included: both versions need them.',
      code: false,
      html: table(['Files', 'Size', 'Gzipped'], [
        ['<code>mudtail.lite.css</code>', '25 KB', '5 KB'],
        ['<code>mudtail.css</code>', '231 KB', '35 KB'],
        ['<code>mudtail.lite.js</code> and its shared files', '94 KB', '31 KB'],
        ['<code>mudtail.js</code>', '491 KB', '131 KB'],
      ]),
    },
    codeOnly({
      title: 'Get the files',
      description: 'MudTail is not on the npm registry. Build it in this repository, then point your project at its folder. The build writes Lite to <code>dist/mudtail.lite.css</code>, <code>dist/mudtail.lite.js</code> and <code>dist/lite/</code>.',
      language: 'Shell / JSON',
      code: `
        # once, and again after MudTail changes
        npm --prefix path/to/src/MudTail install
        npm --prefix path/to/src/MudTail run build

        # in your project's package.json
        "dependencies": { "mudtail": "file:path/to/src/MudTail" }`,
    }),
    jsExample({
      id: 'js-core',
      title: 'Your first page',
      description: 'Two imports: the stylesheet, then what you use from the script. A bundler such as Vite resolves the names. Press Save: the ripple, the icon and the message are all in the Lite core.',
    }),
  ],
};

const STYLES = {
  title: 'The Lite stylesheet', kinds: ['CSS'],
  lead: 'The stylesheet works without any script: link one file and write the classes. The examples on this page prove it, because scripts are switched off inside them.',
  examples: [
    codeOnly({
      title: 'Link the file',
      description: 'Copy <code>dist/mudtail.lite.css</code> to your site and link it. In a bundler, import <code>mudtail/mudtail.lite.css</code> instead.',
      language: 'HTML / Razor',
      code: '<link rel="stylesheet" href="/css/mudtail.lite.css">',
    }),
    cssExample({
      id: 'css-buttons',
      title: 'Buttons',
      description: 'Start with <code>mud-button-root</code>, then choose a style (filled, outlined, text), a colour (primary, secondary, surface, error) and, if you like, a size.',
    }),
    cssExample({
      id: 'css-cards',
      title: 'Cards on the grid',
      description: 'The grid has 12 columns. <code>mud-col-12</code> is the full width on a phone; <code>mud-col-sm-6</code> is half of it from 640 pixels up.',
    }),
    cssExample({
      id: 'css-form',
      title: 'A form',
      description: 'Native fields inside a <code>mud-input-wrapper</code>. The switch is a real checkbox, so it works without a script.',
    }),
    cssExample({
      id: 'css-appbar',
      title: 'Add one part',
      description: 'The app bar is not in the core. Link its file after the core one, which holds the colours it uses.',
      styles: ['mudtail/mudtail.lite.css', 'mudtail/lite/plugins/appbar.css'],
    }),
    codeOnly({
      title: 'Or build the parts into one file',
      description: 'If every page needs the same parts, put them inside <code>mudtail.lite.css</code>: take the slashes off their lines at the end of <code>src/styles/lite/mudtail.lite.scss</code> and build again. Every site that uses this copy of MudTail gets them.',
      language: 'SCSS / Shell',
      code: `
        // Plugins (uncomment to add one back):
        @use "plugins/datatable";
        // @use "plugins/dialogs";
        @use "plugins/tabs";

        // then, in src/MudTail:
        // npm run build:css:lite`,
    }),
  ],
  api: [
    { title: 'In the core stylesheet', rows: [
      ['mud-button-*', 'Buttons and the ripple.'],
      ['mud-input-*, mud-switch, mud-checkbox, mud-radio, mud-slider', 'Form fields, with their states and groups.'],
      ['mud-card, mud-paper', 'Cards and surfaces.'],
      ['mud-container, mud-row, mud-col-*', 'The grid.'],
      ['mud-typography-*, mud-elevation-*, mud-rounded-*', 'Text styles, shadows and corners.'],
      ['--mud-palette-*, --mb-color-*, --mb-font-*', 'The theme tokens, light and dark.'],
    ] },
    { title: 'Parts with a stylesheet of their own', rows: [
      ['mudtail/lite/plugins/<name>.css', '<code>accordion</code>, <code>appbar</code>, <code>datatable</code>, <code>df-blocks</code>, <code>dialogs</code>, <code>drawers</code>, <code>edit-form</code>, <code>journal-entry-grid</code>, <code>loading</code>, <code>lookups</code>, <code>progress</code>, <code>stat-hero</code>, <code>tabs</code>, <code>windows</code>'],
      ['mudtail/packs/<name>.css', '<code>designer</code>, <code>dock</code>, <code>editorial</code>, <code>explorer</code>, <code>image-editor</code>, <code>monaco</code>, <code>richtext</code>, <code>site</code>, <code>tree</code>'],
    ] },
  ],
};

const SCRIPT = {
  title: 'The Lite script', kinds: ['JS', 'Behaviour'],
  lead: 'The core script holds the theme, languages, icons, buttons, tooltips, messages, form checks and the <code>data-mud</code> behaviours. Each larger component is one more import.',
  examples: [
    jsExample({
      id: 'js-form',
      title: 'Give your markup behaviour',
      description: '<code>autoInit()</code> finds <code>data-mud</code> attributes and starts them. Here it runs the show-password button; <code>validateEmail()</code> checks the address when you press Sign up.',
    }),
    jsExample({
      id: 'js-tabs',
      title: 'Add a part: tabs',
      description: 'A part is a script and a stylesheet with the same name. Import both.',
    }),
    jsExample({
      id: 'js-table',
      title: 'Add a part: the data table',
      description: 'Sort a column or search: it all runs in the browser.',
    }),
    jsExample({
      id: 'js-confirm',
      title: 'When a part needs another stylesheet',
      description: '<code>confirmDialog()</code> is in the <code>edit-form</code> script, but it opens a dialog, so it needs <code>dialogs.css</code>. So does <code>attachTooltip()</code>, although its script is in the core: without that file the tooltip is plain text at the end of the page. The table below lists the stylesheets for every part.',
      minHeight: 320,
    }),
    codeOnly({
      title: 'Load a part only when it is needed',
      description: 'A large part does not have to slow down the first view. Import it when the visitor asks for it.',
      code: `
        button.addEventListener('click', async () => {
          const [{ MudDataTable }] = await Promise.all([
            import('mudtail/lite/datatable'),
            import('mudtail/lite/plugins/datatable.css'),
          ]);
          host.append(new MudDataTable(options).getElement());
        });`,
    }),
    codeOnly({
      title: 'Without a bundler',
      description: 'Lite\'s script imports <code>gsap</code> and <code>lucide</code> by name, and a browser cannot resolve a name by itself. Add an import map before the first module script, and copy <code>dist/lite/</code> next to <code>mudtail.lite.js</code>. Lucide\'s module version is one file per icon, which means well over a thousand requests, so a bundler is the better choice for a live site.',
      language: 'HTML',
      code: `
        <link rel="stylesheet" href="/mudtail/mudtail.lite.css">
        <script type="importmap">
        {
          "imports": {
            "gsap": "/vendor/gsap/index.js",
            "lucide": "/vendor/lucide/dist/esm/lucide.mjs",
            "mudtail/lite": "/mudtail/mudtail.lite.js",
            "mudtail/lite/": "/mudtail/lite/plugins/"
          }
        }
        </script>
        <script type="module">
          import { initTheme } from 'mudtail/lite';
          import { MudTabs } from 'mudtail/lite/tabs.js';
          initTheme();
        </script>`,
    }),
  ],
  api: [
    { title: 'In the core script', rows: [
      ['initTheme, updateTheme, getTheme, PALETTE_PRESETS', 'The theme.'],
      ['setLocale, t, addMessages, formatNumber, formatDate, translateElement', 'Languages. MudTail\'s own texts are included in English and Arabic.'],
      ['createMudButton, attachTooltip, showToast, getIconSvg', 'Button, tooltip, message and icons.'],
      ['autoInit, attachBehavior, registerBehavior', 'The <code>data-mud</code> behaviours.'],
      ['validateEmail, validateNumericRange, evaluatePasswordStrength', 'Form checks. Their messages are in English.'],
      ['use, definePlugin, loadPlugin, createComponent', 'MudTail\'s plugin system, for your own components. It is separate from the parts on this page, which need only an import.'],
    ] },
    { title: 'Behaviours in the core, and the stylesheet each one needs', rows: [
      ['password-toggle', 'Nothing more.'],
      ['theme-toggle', 'Nothing more. The sun and moon icons that follow the theme are styled in <code>mudtail/packs/site.css</code>.'],
      ['stat-bars', '<code>mudtail/lite/plugins/stat-hero.css</code>'],
      ['ticker, score-strip, mega-nav, lightbox, reading-progress', '<code>mudtail/packs/site.css</code>'],
    ] },
    { title: 'Parts, and the stylesheets to import with each', rows: [
      ['mudtail/lite/accordion', '<code>MudAccordion</code>: accordion'],
      ['mudtail/lite/datatable', '<code>MudDataTable</code>: datatable. To add, edit or delete rows: also edit-form, dialogs and loading'],
      ['mudtail/lite/dialogs', '<code>MudDialog</code>: dialogs'],
      ['mudtail/lite/drawers', '<code>MudDrawer</code>: drawers'],
      ['mudtail/lite/edit-form', '<code>MudEditForm</code>, <code>openEditDialog</code>, <code>confirmDialog</code>: edit-form, dialogs and loading'],
      ['mudtail/lite/loading', '<code>showLoading</code>, <code>createSpinner</code>, <code>setButtonLoading</code>, <code>pageLoader</code>: loading. To show progress: also progress'],
      ['mudtail/lite/lookups', '<code>createAutocomplete</code>: accordion, which holds the styles of its list'],
      ['mudtail/lite/progress', '<code>MudProgressLinear</code>, <code>MudProgressCircular</code>: progress'],
      ['mudtail/lite/stat-hero', '<code>createStatCard</code>: stat-hero'],
      ['mudtail/lite/tabs', '<code>MudTabs</code>: tabs'],
      ['mudtail/lite/windows', '<code>openWindow</code>, <code>MudWindow</code>: windows and loading'],
      ['mudtail/lite/journal-entry-grid', '<code>journalEntryGrid</code>: journal-entry-grid'],
      ['mudtail/lite/dock', '<code>MudDock</code>: the dock pack'],
      ['mudtail/lite/tree', '<code>MudTreeView</code>: the tree pack and loading'],
      ['mudtail/lite/explorer', '<code>MudExplorer</code>: the explorer and tree packs, and loading'],
      ['mudtail/lite/image-editor', '<code>MudImageEditor</code>: the image-editor pack, loading and progress'],
      ['mudtail/lite/designer', '<code>MudCanvas</code>: the designer pack'],
      ['mudtail/lite/richtext', '<code>MudRichText</code>: the richtext pack'],
      ['mudtail/lite/monaco', '<code>MudMonaco</code>: the monaco pack. It also needs the <code>monaco-editor</code> package'],
    ] },
  ],
};

const THEME = {
  title: 'Theme, languages and the full version', kinds: ['CSS', 'JS'],
  lead: 'Lite has the same theme and the same right-to-left support as the full version. That is also why moving to the full version later changes only your imports.',
  examples: [
    cssExample({
      id: 'css-theme',
      title: 'Theme with CSS only',
      description: 'Every colour and corner is a variable. Set them on <code>:root</code> for the whole site or on a class for one section. <code>data-theme="dark"</code> works on <code>&lt;html&gt;</code> or on any element.',
    }),
    jsExample({
      id: 'js-theme',
      title: 'Let the visitor choose',
      description: '<code>updateTheme()</code> changes the page at once and remembers the choice in the browser; <code>initTheme()</code> restores it on the next visit. In this example the choice stays inside the frame.',
    }),
    jsExample({
      id: 'js-locale',
      title: 'Arabic and right to left',
      description: '<code>setLocale(\'ar\')</code> sets <code>lang</code> and <code>dir</code> on the page. The layout mirrors by itself because the styles use start and end, not left and right. Without the script, write <code>&lt;html lang="ar" dir="rtl"&gt;</code> and you get the same layout.',
    }),
    codeOnly({
      title: 'Move to the full version',
      description: 'The functions, classes and markup stay the same. Replace the imports; the core stylesheet is enough unless you use a pack.',
      code: `
        // before: Lite and its parts
        import 'mudtail/mudtail.lite.css';
        import 'mudtail/lite/plugins/tabs.css';
        import { initTheme } from 'mudtail/lite';
        import { MudTabs } from 'mudtail/lite/tabs';

        // after: the full version
        import 'mudtail/mudtail.core.css';        // or mudtail/mudtail.css: that and the packs
        import { initTheme, MudTabs } from 'mudtail';`,
    }),
    {
      title: 'Before you switch',
      code: false,
      html: table(['What to check', 'Why'], [
      ['One or the other', 'Do not import <code>mudtail</code> and <code>mudtail/lite</code> on the same page: each has its own theme and language state, so a change in one is not seen by the other.'],
      ['The saved theme', 'Both versions use the same saved settings, so your visitors keep their choice.'],
      ['<code>MudRichText</code>', 'The one exception: <code>mudtail</code> does not export the rich text editor.'],
      ['Stylesheets', 'Replace the stylesheet of each part too. The full ones already contain them.'],
      ]),
    },
  ],
};

const STEPS = [
  { id: 'lite', navLabel: '1. Start here', icon: 'home', page: START },
  { id: 'lite-css', navLabel: '2. The stylesheet', icon: 'brush', page: STYLES },
  { id: 'lite-js', navLabel: '3. The script', icon: 'code', page: SCRIPT },
  { id: 'lite-theme', navLabel: '4. Theme and RTL', icon: 'palette', page: THEME },
];

/** The step before and the step after, at the end of each page. */
function pager(index) {
  const nav = document.createElement('nav');
  nav.className = 'cp-pager';
  nav.setAttribute('aria-label', 'Tutorial steps');
  const link = (step, rel, label) => (step ? `<a href="#/components/${step.id}" rel="${rel}"><small>${label}</small><span>${step.navLabel}</span></a>` : '<span></span>');
  nav.innerHTML = link(STEPS[index - 1], 'prev', 'Previous') + link(STEPS[index + 1], 'next', 'Next');
  return nav;
}

export const LITE_PAGES = STEPS.map(({ id, navLabel, icon, page }, i) => ({
  id, label: page.title, navLabel, icon,
  render() {
    const built = componentPage({ ...page, trail: TRAIL });
    built.element.append(pager(i));
    return built;
  },
}));
