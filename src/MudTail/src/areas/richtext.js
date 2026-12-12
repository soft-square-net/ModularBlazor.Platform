// MudTail area 'richtext': MudRichText, the rich text editor (ProseMirror), loaded on first use (blazor.js,
// load('richtext')) with the 'richtext' stylesheet pack. ProseMirror is in this chunk only: pages without a rich text
// field never download it.

export { MudRichText, parseHtml } from '../richtext/MudRichText.js';
export { toHtml, formatting, sameFormatting, normalizeLevel, normalizeHref, isSafeHref, normalizeSrc, isSafeSrc, LEVEL_TAGS } from '../richtext/html.js';
