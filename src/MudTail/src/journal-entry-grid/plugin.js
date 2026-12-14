// MudTail Journal Entry Grid: the plugin with its styles inside, for pages that load it as one file. It adds
//   component   journal-entry-grid   the grid
//   API         getPlugin('journal-entry-grid'): create, validate, totals, parseAmount
//
//   import { use } from 'mudtail';  import journal from 'mudtail/journal-entry-grid';  use(journal);
//   Blazor:  await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.journal-entry-grid.js");

import css from '../styles/packs/journal-entry-grid.scss?inline';
import { journalEntryGrid } from './plugin-core.js';

export default { ...journalEntryGrid, styles: css };
