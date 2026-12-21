// MudTail Bootstrapper: the component manifest.
//
// Every part of MudTail that a bundle can leave out, with the files that make it up:
//   css      stylesheet partials, relative to src/styles/ (without .scss). Compiled by sass into the bundle's CSS.
//   js       JavaScript entries, relative to src/. Each is a lite plugin entry (src/lite/plugins/<name>.js) or a
//            re-export of the part's own module. Exported from the bundle's JavaScript entry.
//   modules  the implementation files the part owns, relative to src/. The dependency test uses them to check that
//            a part's JavaScript imports only what its declared `requires` provide.
//   requires the other components this one needs (its CSS and JS draw their markup or call their functions).
//            The resolver adds them to a selection, transitively.
//   markers  { css, js }: class names or data attributes that only this part's stylesheet (css) or script (js) contains.
//            The generator tests check that they are in a bundle that selects the part, and absent from one that does not.
//            Checked per channel: the core's script carries some utility rules of its own (generateExportableCss), so a
//            stylesheet marker is only ever looked for in the CSS.
//
// The core is not a component: every bundle has it (the lite core: theme tokens, base, layout, typography, buttons,
// forms, cards, tooltip, the i18n, icon, behaviour and plugin systems). It is listed here only so the build knows its
// files. Lite plugins and packs are the same units as the lite build's, so a component added to the lite build needs
// a line here too (the completeness test in manifest.test.mjs fails until it has one).
//
// Not in the manifest: the animator, video and ads plugins (separate builds).

export const CORE = {
  css: ['lite/mudtail.lite'],
  js: ['lite/index.js'],
};

/** @type {Array<{id: string, title: string, css: string[], js: string[], modules: string[], requires: string[], markers: {css: string[], js: string[]}, note?: string}>} */
export const COMPONENTS = [
  {
    id: 'accordion', title: 'Accordion (expansion panels)',
    css: ['lite/plugins/accordion'], js: ['lite/plugins/accordion.js'],
    modules: ['components/MudAccordion.js'], requires: [],
    markers: { css: ['mud-expansion-panel-header'], js: ['mud-expansion-panel-header'] },
  },
  {
    id: 'appbar', title: 'App bar and toolbar (CSS only)',
    css: ['lite/plugins/appbar'], js: [],
    modules: [], requires: [],
    markers: { css: ['mud-appbar'], js: [] },
    note: 'Styles only: the app bar is markup, so there is no script to include.',
  },
  {
    id: 'datatable', title: 'Data table (client or server paging, editing)',
    css: ['lite/plugins/datatable'], js: ['lite/plugins/datatable.js'],
    modules: ['datatable/MudDataTable.js', 'datatable/query.js'],
    requires: ['edit-form', 'dialogs', 'loading'],
    markers: { css: ['mud-datatable'], js: ['mud-datatable'] },
  },
  {
    id: 'dialogs', title: 'Dialogs (modal)',
    css: ['lite/plugins/dialogs'], js: ['lite/plugins/dialogs.js'],
    modules: ['components/MudDialog.js'], requires: [],
    markers: { css: ['mud-dialog-overlay'], js: ['mud-dialog-container'] },
  },
  {
    id: 'drawers', title: 'Drawers (side panels)',
    css: ['lite/plugins/drawers'], js: ['lite/plugins/drawers.js'],
    modules: ['components/MudDrawer.js'], requires: [],
    markers: { css: ['mud-drawer-overlay'], js: ['mud-drawer-overlay'] },
  },
  {
    id: 'windows', title: 'Windows (draggable, taskbar)',
    css: ['lite/plugins/windows'], js: ['lite/plugins/windows.js'],
    modules: ['windows/MudWindowManager.js', 'windows/model.js'], requires: [],
    markers: { css: ['mud-window-layer'], js: ['mud-taskbar'] },
  },
  {
    id: 'loading', title: 'Loading (spinners, overlay, skeletons)',
    css: ['lite/plugins/loading'], js: ['lite/plugins/loading.js'],
    modules: ['components/MudLoading.js'], requires: ['progress'],
    markers: { css: ['mud-spinner-dots'], js: ['mud-page-loader-value'] },
  },
  {
    id: 'progress', title: 'Progress (linear and circular)',
    css: ['lite/plugins/progress'], js: ['lite/plugins/progress.js'],
    modules: ['components/MudProgress.js'], requires: [],
    markers: { css: ['mud-progress-circular'], js: ['mud-progress-circular'] },
  },
  {
    id: 'edit-form', title: 'Edit form (fields, validation, dialog form)',
    css: ['lite/plugins/edit-form'], js: ['lite/plugins/edit-form.js'],
    modules: ['components/MudEditForm.js'], requires: ['dialogs', 'loading'],
    markers: { css: ['mud-edit-form'], js: ['mud-edit-form'] },
  },
  {
    id: 'stat-hero', title: 'Stat hero (how-we-compare bars)',
    css: ['lite/plugins/stat-hero'], js: ['lite/plugins/stat-hero.js'],
    modules: ['components/MudStatCard.js'], requires: [],
    markers: { css: ['mud-stat-hero'], js: ['mud-stat-hero'] },
  },
  {
    id: 'tabs', title: 'Tabs (tab bar with sliding indicator, panels)',
    css: ['lite/plugins/tabs'], js: ['lite/plugins/tabs.js'],
    modules: ['components/MudTabs.js'], requires: [],
    markers: { css: ['mud-tabs-tabbar'], js: ['mud-tabs-tabbar'] },
  },
  {
    id: 'lookups', title: 'Lookups (autocomplete, lookup picker, user picker)',
    css: ['lite/plugins/lookups'], js: ['lite/plugins/lookups.js'],
    modules: ['components/MudAutocomplete.js'], requires: [],
    markers: { css: ['mud-lookup-picker'], js: ['mud-autocomplete-item'] },
  },
  {
    id: 'journal-entry-grid', title: 'Journal entry grid (accounting debit and credit lines)',
    css: ['lite/plugins/journal-entry-grid', 'packs/journal-entry-grid'], js: ['lite/plugins/journal-entry-grid.js'],
    modules: ['journal-entry-grid/plugin-core.js', 'journal-entry-grid/grid.js', 'journal-entry-grid/lines-grid.js', 'journal-entry-grid/lines-model.js', 'journal-entry-grid/lov.js', 'journal-entry-grid/model.js', 'journal-entry-grid/messages.js'],
    requires: [],
    markers: { css: ['mud-journal__lov'], js: ['mud-journal__lov'] },
    note: 'Exports the plugin: install it with use(journalEntryGrid). The lite part and the pack hold the same rules, which sass emits once.',
  },
 {
    id: 'calendar', title: 'Calendar (pick a date or a date range)',
    css: ['lite/plugins/calendar', 'packs/calendar'], js: ['lite/plugins/calendar.js'],
    modules: ['calendar/plugin-core.js', 'calendar/calendar.js', 'calendar/model.js', 'calendar/messages.js'],
    requires: [],
    markers: { css: ['mud-calendar__grid'], js: ['mud-calendar__grid'] },
    note: 'Exports the plugin: install it with use(calendar).',
  },
  {
    id: 'task-calendar', title: 'Task calendar (tasks and shifts, month and week)',
    css: ['lite/plugins/task-calendar', 'packs/task-calendar'], js: ['lite/plugins/task-calendar.js'],
    modules: ['task-calendar/plugin-core.js', 'task-calendar/task-calendar.js', 'task-calendar/model.js', 'task-calendar/messages.js'],
    requires: [],
    markers: { css: ['mud-tcal__timegrid'], js: ['mud-tcal__timegrid'] },
    note: 'Exports the plugin: install it with use(taskCalendar).',
  },
  {
    id: 'df-blocks', title: 'DynamicFields blocks (embed, factbox, correction)',
    css: ['lite/plugins/df-blocks'], js: [],
    modules: [], requires: [],
    markers: { css: ['data-df-preview-card'], js: [] },
    note: 'Styles only: the blocks are markup that the DynamicFields module renders.',
  },
  {
    id: 'tree', title: 'Tree view (levels, drag and drop, keyboard)',
    css: ['packs/tree'], js: ['lite/plugins/tree.js'],
    modules: ['components/MudTreeView.js'], requires: [],
    markers: { css: ['mud-tree--lines'], js: ['mud-tree--lines'] },
  },
  {
    id: 'explorer', title: 'File explorer (navigation pane, list, details)',
    css: ['packs/explorer'], js: ['lite/plugins/explorer.js'],
    modules: ['areas/explorer.js'], requires: ['tree'],
    markers: { css: ['mud-explorer'], js: ['mud-explorer'] },
  },
  {
    id: 'dock', title: 'Dock (IDE-style tab groups, splits, docking)',
    css: ['packs/dock'], js: ['lite/plugins/dock.js'],
    modules: ['dock/MudDock.js', 'dock/model.js'], requires: [],
    markers: { css: ['mud-dock-menu'], js: ['mud-dock-menu'] },
  },
  {
    id: 'image-editor', title: 'Image editor (crop, adjust, draw, recipes)',
    css: ['packs/image-editor'], js: ['lite/plugins/image-editor.js'],
    modules: ['areas/image-editor.js', 'image-editor/MudImageEditor.js', 'image-editor/outputs.js', 'image-editor/pipeline.js', 'image-editor/recipe.js', 'image-editor/render.js'],
    requires: ['loading', 'progress'],
    markers: { css: ['mud-image-editor'], js: ['mud-ie'] },
  },
  {
    id: 'richtext', title: 'Rich text editor',
    css: ['packs/richtext'], js: ['lite/plugins/richtext.js'],
    modules: ['areas/richtext.js'], requires: [],
    markers: { css: ['mud-richtext'], js: ['mud-richtext'] },
  },
  {
    id: 'monaco', title: 'Code editor and diff (Monaco)',
    css: ['packs/monaco'], js: ['lite/plugins/monaco.js'],
    modules: ['areas/monaco.js'], requires: [],
    markers: { css: ['mud-monaco-diff'], js: ['mud-monaco-diff'] },
    note: 'Monaco itself is an external dependency (monaco-editor); its workers are served by the host.',
  },
  {
    id: 'designer', title: 'Designer canvas (content designer blocks)',
    css: ['packs/designer'], js: ['lite/plugins/designer.js'],
    modules: ['areas/designer.js'], requires: [],
    markers: { css: ['mud-canvas-resizing-x'], js: ['mud-canvas-resizing-x'] },
  },
  {
    id: 'site', title: 'Public site (editorial, sports, gallery, site shell)',
    css: ['packs/site', 'packs/editorial'], js: [],
    modules: [], requires: [],
    markers: { css: ['mud-site-footer', 'mud-league-table'], js: [] },
    note: 'Styles only: the site pack. Its scripts (lightbox, ticker, mega nav, reveal) are in the core.',
  },
];

