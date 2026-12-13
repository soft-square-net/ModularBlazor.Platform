// MudRichText's HTML: what the editor writes, and the checks it makes before a change. Pure functions over ProseMirror's
// JSON (node.toJSON()), no DOM, so they run in tests and on any thread.
//
// The tag set is Content's (WebApi.Modules.Content.Core/Common/RichTextHtml.cs), in two levels:
//   basic: p, br, strong, em, u                      words, bold, italic, underline, line breaks
//   full:  basic + a[href], h2, h3, h4, ul, ol, li, blockquote
// The editor writes only these, with no other attribute than a safe href. The server's sanitizer stays the security
// boundary: this only keeps the editor from offering, or writing, what the caller may not. An editor with
// options.images also writes <img src alt>, which Content's sanitizer does not keep.

/** The tags each level may write. */
export const LEVEL_TAGS = Object.freeze({
  basic: Object.freeze(['p', 'br', 'strong', 'em', 'u']),
  full: Object.freeze(['p', 'br', 'strong', 'em', 'u', 'a', 'h2', 'h3', 'h4', 'ul', 'ol', 'li', 'blockquote']),
});

/** 'none' | 'basic' | 'full' from anything (unknown: 'none', so a mistake never widens what is offered). */
export function normalizeLevel(level) {
  const value = String(level ?? '').trim().toLowerCase();
  return value === 'full' || value === 'basic' ? value : 'none';
}

/** The tags Content counts as basic (b and i are spellings of strong and em). */
const BASIC = new Set(['p', 'br', 'strong', 'b', 'em', 'i', 'u']);
const VOID = new Set(['br', 'hr', 'img', 'wbr']);

/**
 * Whether an address may be a link: http(s), mailto, a path on the site or a fragment. The same rule as Content's
 * (SafeHrefPattern), so a link the editor accepts is one the server keeps.
 */
export function isSafeHref(href) {
  return typeof href === 'string' && href.length <= 2048 && /^(?:https?:\/\/[^\s"<>]+|mailto:[^\s"<>]+|\/(?!\/)[^\s"<>]*|#[^\s"<>]*)$/i.test(href);
}

/** Whether an address may be an image's: http(s) or a path on the site. No data:, blob: or protocol-relative ones. */
export function isSafeSrc(src) {
  return typeof src === 'string' && src.length <= 2048 && /^(?:https?:\/\/[^\s"<>]+|\/(?!\/)[^\s"<>]*)$/i.test(src);
}

/** What a person typed as an image address, made into one (example.com/a.png -> https://…), or null. */
export function normalizeSrc(input) {
  const text = String(input ?? '').trim();
  if (isSafeSrc(text)) return text;
  return /^[\w-]+(\.[\w-]+)+\/[^\s"<>]*$/.test(text) ? `https://${text}` : null;
}

/** What a person typed as a link address, made into one (example.com -> https://example.com), or null. */
export function normalizeHref(input) {
  const text = String(input ?? '').trim();
  if (!text) return null;
  if (isSafeHref(text)) return text;
  if (/^[\w-]+(\.[\w-]+)+([/?#][^\s"<>]*)?$/.test(text)) return `https://${text}`;
  if (/^[^\s@"<>]+@[^\s@"<>]+\.[^\s@"<>]+$/.test(text)) return `mailto:${text}`;
  return null;
}

const escapeText = (s) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const escapeAttr = (s) => escapeText(s).replace(/"/g, '&quot;');

// Marks in the order they nest (outermost first), so the same text always comes out spelled the same way.
const MARK_ORDER = ['link', 'strong', 'em', 'u'];
const sameMark = (a, b) => a.type === b.type && (a.type !== 'link' || a.attrs?.href === b.attrs?.href);

function openMark(mark) {
  switch (mark.type) {
    case 'link': return `<a href="${escapeAttr(mark.attrs?.href ?? '')}">`;
    case 'strong': return '<strong>';
    case 'em': return '<em>';
    case 'u': return '<u>';
    default: return '';
  }
}

function closeMark(mark) {
  switch (mark.type) {
    case 'link': return '</a>';
    case 'strong': return '</strong>';
    case 'em': return '</em>';
    case 'u': return '</u>';
    default: return '';
  }
}

function inlineHtml(nodes) {
  let out = '';
  const open = [];
  for (const node of nodes ?? []) {
    const marks = (node.marks ?? [])
      .filter((m) => MARK_ORDER.includes(m.type))
      .sort((a, b) => MARK_ORDER.indexOf(a.type) - MARK_ORDER.indexOf(b.type));
    let keep = 0;
    while (keep < open.length && keep < marks.length && sameMark(open[keep], marks[keep])) keep++;
    for (let i = open.length - 1; i >= keep; i--) out += closeMark(open.pop());
    for (let i = keep; i < marks.length; i++) {
      out += openMark(marks[i]);
      open.push(marks[i]);
    }
    if (node.type === 'text') out += escapeText(node.text ?? '');
    else if (node.type === 'hard_break') out += '<br>';
    else if (node.type === 'image' && isSafeSrc(node.attrs?.src)) out += `<img src="${escapeAttr(node.attrs.src)}" alt="${escapeAttr(node.attrs.alt ?? '')}">`;
  }
  for (let i = open.length - 1; i >= 0; i--) out += closeMark(open[i]);
  return out;
}

function blockHtml(node) {
  switch (node.type) {
    case 'paragraph': return `<p>${inlineHtml(node.content)}</p>`;
    case 'heading': {
      const level = Math.min(4, Math.max(2, Number(node.attrs?.level) || 2));
      return `<h${level}>${inlineHtml(node.content)}</h${level}>`;
    }
    case 'blockquote': return `<blockquote>${blocksHtml(node.content)}</blockquote>`;
    case 'bullet_list': return `<ul>${blocksHtml(node.content)}</ul>`;
    case 'ordered_list': return `<ol>${blocksHtml(node.content)}</ol>`;
    case 'list_item': {
      const content = node.content ?? [];
      // A one-paragraph item is written tight (<li>words</li>); more than that keeps its paragraphs.
      const tight = content.length === 1 && content[0].type === 'paragraph';
      return `<li>${tight ? inlineHtml(content[0].content) : blocksHtml(content)}</li>`;
    }
    default: return '';
  }
}

function blocksHtml(nodes) {
  return (nodes ?? []).map(blockHtml).join('');
}

/** The document (ProseMirror JSON) as HTML. An empty document (one empty paragraph) is "". */
export function toHtml(doc) {
  const blocks = doc?.content ?? [];
  if (blocks.length === 0 || (blocks.length === 1 && blocks[0].type === 'paragraph' && !(blocks[0].content?.length))) return '';
  return blocksHtml(blocks);
}

/** HTML's tags and text, in order: { text } or { name, closing, href }. Comments and the like are skipped. */
function* pieces(html) {
  const pattern = /<!--[\s\S]*?(?:-->|$)|<![^>]*>|<\?[^>]*>|<(\/?)([a-zA-Z][a-zA-Z0-9-]*)((?:"[^"]*"|'[^']*'|[^'">])*?)(\/?)>/g;
  let at = 0;
  for (let m = pattern.exec(html); m; m = pattern.exec(html)) {
    if (m.index > at) yield { text: html.slice(at, m.index) };
    at = m.index + m[0].length;
    if (!m[2]) continue;
    const name = m[2].toLowerCase();
    const closing = m[1] === '/';
    let href = null;
    if (name === 'a' && !closing) {
      const h = /(?<![\w-])href\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s"'>]+))/i.exec(m[3]);
      const value = h ? decodeEntities(h[1] ?? h[2] ?? h[3] ?? '') : null;
      const trimmed = value?.trim() ?? '';
      href = trimmed.length > 0 && trimmed.length <= 2048 && isSafeHref(trimmed) ? trimmed : null;
    }
    yield { name, closing, href };
  }
  if (at < html.length) yield { text: html.slice(at) };
}

function decodeEntities(s) {
  return s.replace(/&(#x[0-9a-f]+|#\d+|amp|lt|gt|quot|apos|nbsp);/gi, (all, e) => {
    const k = e.toLowerCase();
    if (k === 'amp') return '&';
    if (k === 'lt') return '<';
    if (k === 'gt') return '>';
    if (k === 'quot') return '"';
    if (k === 'apos') return "'";
    if (k === 'nbsp') return ' ';
    const code = k.startsWith('#x') ? parseInt(k.slice(2), 16) : parseInt(k.slice(1), 10);
    return Number.isFinite(code) ? String.fromCodePoint(code) : all;
  });
}

/**
 * The formatting above the basic marks, in order: each element's name (a link with its address), " (empty)" when it
 * held no text. Content's RichTextHtml.Formatting, ported: two values with equal lists differ only in words and basic
 * marks, which is all a basic caller may change. The editor checks it before each change at the basic level.
 */
export function formatting(html) {
  const found = [];
  const open = [];
  for (const piece of pieces(String(html ?? ''))) {
    if (piece.text !== undefined) {
      if (decodeEntities(piece.text).trim().length > 0) for (const o of open) o.text = true;
      continue;
    }
    if (BASIC.has(piece.name)) continue;
    if (VOID.has(piece.name)) {
      found.push(piece.name);
      continue;
    }
    if (!piece.closing) {
      open.push({ name: piece.name, at: found.length, text: false });
      found.push(piece.name === 'a' ? `a ${piece.href ?? ''}` : piece.name);
      continue;
    }
    let match = -1;
    for (let i = open.length - 1; i >= 0; i--) if (open[i].name === piece.name) { match = i; break; }
    if (match < 0) continue;
    if (!open[match].text) found[open[match].at] += ' (empty)';
    open.splice(match, 1);
    found.push(`/${piece.name}`);
  }
  for (const o of open) if (!o.text) found[o.at] += ' (empty)';
  return found;
}

/** Whether two formatting lists (formatting()) are the same. */
export function sameFormatting(a, b) {
  return a.length === b.length && a.every((x, i) => x === b[i]);
}
