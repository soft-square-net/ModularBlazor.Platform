// Registry of the component pages: the sidebar's "Components" group and the router both read it.
import { CORE_PAGES } from './core.js';
import { EDITORIAL_PAGES } from './editorial.js';
import { FORM_PAGES as BASE_FORM_PAGES } from './forms.js';
import { LOOKUPS_PAGE } from './lookups.js';
import { DATATABLE_PAGE } from './datatable.js';
import { LOADING_PAGE, PROGRESS_PAGE } from './feedback.js';
import { TREE_PAGE } from './tree.js';
import { IMAGE_EDITOR_PAGE } from './imageEditor.js';
import { EXPLORER_PAGE } from './explorer.js';
import { DESIGNER_PAGES } from './designer.js';
import { PLUGINS_PAGE } from './plugins.js';
import { COUNTDOWN_PAGE } from './countdown.js';
import { ANIMATOR_PAGE } from './animator.js';
import { WINDOWS_PAGE } from './windows.js';
import { KANBAN_PAGE } from './kanban.js';
import { TASK_CALENDAR_PAGE } from './taskCalendar.js';
import { CALENDAR_PAGE } from './calendar.js';
import { JOURNAL_ENTRY_GRID_PAGE } from './journalEntryGrid.js';
import { ADS_PAGE } from './ads.js';
import { VIDEO_PAGE } from './video.js';
import { XR_PAGE } from './xr.js';
import { RICHTEXT_PAGE } from './richtext.js';
import { LITE_PAGES } from './lite.js';

export const COMPONENT_PAGES = [...CORE_PAGES.slice(0, 5), DATATABLE_PAGE, LOADING_PAGE, PROGRESS_PAGE, TREE_PAGE, EXPLORER_PAGE, IMAGE_EDITOR_PAGE, ...DESIGNER_PAGES, ...CORE_PAGES.slice(5, 6), WINDOWS_PAGE, ...CORE_PAGES.slice(6), ...EDITORIAL_PAGES];
// Plugins ▸ the plugin system, then one page per sample plugin.
export const PLUGIN_PAGES = [{ ...PLUGINS_PAGE, navLabel: 'Overview' }, COUNTDOWN_PAGE, KANBAN_PAGE, TASK_CALENDAR_PAGE, CALENDAR_PAGE, JOURNAL_ENTRY_GRID_PAGE, ANIMATOR_PAGE, VIDEO_PAGE, XR_PAGE, RICHTEXT_PAGE, ADS_PAGE];
// Forms ▸ Lookups goes right after the autocomplete it builds on.
const FORM_PAGES = BASE_FORM_PAGES.flatMap((p) => (p.id === 'autocomplete' ? [p, LOOKUPS_PAGE] : [p]));
export { FORM_PAGES };

const ALL = new Map([...COMPONENT_PAGES, ...FORM_PAGES, ...PLUGIN_PAGES, ...LITE_PAGES].map((p) => [p.id, p]));

/** The page for an id, or null. */
export function findComponentPage(id) {
  return ALL.get(id) ?? null;
}

const item = (p) => ({ id: `cmp-${p.id}`, label: p.navLabel ?? p.label, icon: p.icon, view: `component:${p.id}` });

/** Sidebar entries of the Tutorials section: one group per tutorial, its steps in order. */
export function tutorialNavItems() {
  return [{ id: 'tut-lite', label: 'MudTail Lite', icon: 'docs', children: LITE_PAGES.map(item) }];
}

/** Sidebar entries: the components, then the Forms and Plugins sub-groups. */
export function componentNavItems() {
  return [
    ...COMPONENT_PAGES.map(item),
    { id: 'cmp-forms', label: 'Forms', icon: 'sliders', children: FORM_PAGES.map(item) },
    { id: 'cmp-plugins', label: 'Plugins', icon: 'plugin', children: PLUGIN_PAGES.map(item) },
  ];
}
