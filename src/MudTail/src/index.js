// MudTail Material UI Framework: public JavaScript API.
// Everything a consumer may use is exported from here; anything else in src/ is internal.
// The core (core-api.js) and the large components (areas/*.js); the Blazor build (blazor.js) loads the areas on demand.

export * from './core-api.js';
export * from './areas/dock.js';
export * from './areas/tree.js';
export * from './areas/image-editor.js';
export * from './areas/explorer.js';
export * from './areas/designer.js';
export * from './areas/monaco.js';

// The Journal Entry Grid: a plugin, so use(journalEntryGrid) installs it. Its styles are in mudtail.css.
export { journalEntryGrid } from './journal-entry-grid/plugin-core.js';
// The calendars, the same way: use(calendar), use(taskCalendar).
export { calendar } from './calendar/plugin-core.js';
export { taskCalendar } from './task-calendar/plugin-core.js';

import { setPluginHost } from './core/plugins.js';
import * as mudtail from './index.js';
setPluginHost(mudtail); // runtime-loaded plugins get the whole API as ctx.mudtail
