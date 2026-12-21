// The 'journal-entry-grid' plugin without its stylesheet (plugin.js adds it), so a page that links the stylesheet
// itself (MudTail's full sheet, or the Lite part) and the tests can import it. It takes nothing from MudTail's
// modules: everything comes from the plugin context, so the same code works bundled or through loadPlugin.

import { createJournalGrid } from './grid.js';
import { createLinesGrid } from './lines-grid.js';
import { JOURNAL_AR, LINES_AR } from './messages.js';
import { validateEntry, totals, parseAmount, normalizeRow } from './model.js';
import { normalizeColumns, normalizeLine, validateDocument, documentTotals } from './lines-model.js';

export const JOURNAL_VERSION = '1.1.0';

const normalized = (rows, options) => (rows ?? []).map((row) => normalizeRow(row, options));

export const journalEntryGrid = {
  name: 'journal-entry-grid',
  version: JOURNAL_VERSION,
  description: 'Journal entry form for accounting (debit and credit lines with an account list, checks and a balance) and the document lines grid for invoices, bills and orders (columns the page defines, exact sums).',
  requires: { mudtail: '^0.1.0' },
  // The sizes a theme may change. Colours come straight from the palette, so the grid follows the theme and dark mode.
  tokens: {
    'journal-unit': { value: '4px', tailwind: false },
    'journal-row-height': { value: '2.25rem', tailwind: false },
  },
  icons: {
    'journal-insert': '<path d="M5 12h14"/><path d="M12 5v14"/>',
    'journal-delete': '<path d="M3 6h18"/><path d="M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6"/><path d="M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2"/>',
    'journal-lookup': '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M7 9h10"/><path d="M7 13h10"/><path d="M7 17h6"/>',
    'journal-save': '<path d="M5 3h11l5 5v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z"/><path d="M7 3v5h8V3"/><path d="M7 21v-7h10v7"/>',
    'journal-post': '<rect x="4" y="4" width="16" height="16" rx="2"/><path d="m8 12 3 3 5-6"/>',
    'journal-lock': '<rect x="4" y="11" width="16" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 8 0v4"/>',
    'journal-balanced': '<circle cx="12" cy="12" r="9"/><path d="m8 12 3 3 5-6"/>',
    'journal-unbalanced': '<path d="M12 3 2 20h20z"/><path d="M12 10v4"/><path d="M12 17h.01"/>',
  },
  messages: { ar: { ...JOURNAL_AR, ...LINES_AR } },
  components: { 'journal-entry-grid': createJournalGrid, 'document-lines-grid': createLinesGrid },
  setup: (ctx) => ({
    version: JOURNAL_VERSION,
    create: (host, options = {}, onEvent = null) => ctx.handle(createJournalGrid(host, options ?? {}, ctx.emitter(onEvent), ctx)),
    /** The grid's posting checks on plain rows: { valid, errors, totals, canPost }. options: { accounts, decimals, posting }. */
    validate: (rows, options = {}) => validateEntry(normalized(rows, options), { posting: true, ...options }),
    totals: (rows, options = {}) => totals(normalized(rows, options), options),
    parseAmount,
    /** The document lines grid's checks on plain lines: { valid, errors, totals, canPost }. options: { columns, lists, decimals, posting }. */
    validateLines: (rows, options = {}) => {
      const columns = normalizeColumns(options.columns, options);
      return validateDocument((rows ?? []).map((row) => normalizeLine(row, columns)), columns, { posting: true, ...options });
    },
    totalLines: (rows, options = {}) => {
      const columns = normalizeColumns(options.columns, options);
      return documentTotals((rows ?? []).map((row) => normalizeLine(row, columns)), columns, options);
    },
  }),
};
