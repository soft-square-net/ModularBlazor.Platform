// MudRichText's ProseMirror schema: the full tag set (html.js), whatever the level. imageSchema adds <img src alt> for
// editors with options.images. A basic caller still opens values
// with headings, lists, quotes and links, and must keep them as they are, so the schema can hold them; the level decides
// what the toolbar, the keys and paste offer, and the editor refuses a basic change that would alter them (MudRichText).
//
// Parsing is what keeps foreign markup out: anything not below (spans, styles, classes, scripts, images, tables…) is
// dropped by ProseMirror's DOMParser, its text kept; a link without a safe href loses the link. In the editor's own DOM
// each block has dir="auto", so Arabic and English paragraphs each take their own direction; the HTML it writes
// (html.js) has no attributes but href.

import { Schema } from 'prosemirror-model';
import { isSafeHref, isSafeSrc } from './html.js';

const headingLevel = (tag) => Math.min(4, Math.max(2, Number(tag.slice(1)) || 2));

export const schema = new Schema({
  nodes: {
    doc: { content: 'block+' },
    paragraph: {
      group: 'block',
      content: 'inline*',
      parseDOM: [{ tag: 'p' }, { tag: 'div', priority: 10 }],
      toDOM: () => ['p', { dir: 'auto' }, 0],
    },
    heading: {
      group: 'block',
      content: 'inline*',
      attrs: { level: { default: 2 } },
      defining: true,
      parseDOM: ['h1', 'h2', 'h3', 'h4', 'h5', 'h6'].map((tag) => ({ tag, getAttrs: () => ({ level: headingLevel(tag) }) })),
      toDOM: (node) => [`h${node.attrs.level}`, { dir: 'auto' }, 0],
    },
    blockquote: {
      group: 'block',
      content: 'block+',
      defining: true,
      parseDOM: [{ tag: 'blockquote' }],
      toDOM: () => ['blockquote', { dir: 'auto' }, 0],
    },
    bullet_list: {
      group: 'block',
      content: 'list_item+',
      parseDOM: [{ tag: 'ul' }],
      toDOM: () => ['ul', { dir: 'auto' }, 0],
    },
    ordered_list: {
      group: 'block',
      content: 'list_item+',
      parseDOM: [{ tag: 'ol' }],
      toDOM: () => ['ol', { dir: 'auto' }, 0],
    },
    list_item: {
      content: 'paragraph block*',
      defining: true,
      parseDOM: [{ tag: 'li' }],
      toDOM: () => ['li', 0],
    },
    text: { group: 'inline' },
    hard_break: {
      inline: true,
      group: 'inline',
      selectable: false,
      parseDOM: [{ tag: 'br' }],
      toDOM: () => ['br'],
    },
  },
  marks: {
    link: {
      attrs: { href: {} },
      inclusive: false,
      parseDOM: [{
        tag: 'a[href]',
        getAttrs: (dom) => {
          const href = dom.getAttribute('href')?.trim() ?? '';
          return isSafeHref(href) ? { href } : false;
        },
      }],
      // In the editor a link is not followed on click (it is being edited); the address shows as its title.
      toDOM: (mark) => ['a', { href: mark.attrs.href, title: mark.attrs.href, rel: 'noopener noreferrer nofollow' }, 0],
    },
    strong: {
      parseDOM: [
        { tag: 'strong' },
        // Google Docs wraps everything in <b style="font-weight:normal">.
        { tag: 'b', getAttrs: (dom) => dom.style.fontWeight !== 'normal' && null },
        { style: 'font-weight=400', clearMark: (m) => m.type.name === 'strong' },
        { style: 'font-weight', getAttrs: (v) => /^(bold(er)?|[5-9]\d{2,})$/.test(v) && null },
      ],
      toDOM: () => ['strong', 0],
    },
    em: {
      parseDOM: [{ tag: 'em' }, { tag: 'i' }, { style: 'font-style=italic' }, { style: 'font-style=normal', clearMark: (m) => m.type.name === 'em' }],
      toDOM: () => ['em', 0],
    },
    u: {
      parseDOM: [{ tag: 'u' }, { style: 'text-decoration=underline' }, { style: 'text-decoration-line=underline' }],
      toDOM: () => ['u', 0],
    },
  },
});

/** The same schema with an inline image: a safe address and its description, nothing else. */
export const imageSchema = new Schema({
  nodes: schema.spec.nodes.addBefore('hard_break', 'image', {
    inline: true,
    group: 'inline',
    draggable: true,
    attrs: { src: {}, alt: { default: '' } },
    parseDOM: [{
      tag: 'img[src]',
      getAttrs: (dom) => {
        const src = dom.getAttribute('src')?.trim() ?? '';
        return isSafeSrc(src) ? { src, alt: dom.getAttribute('alt') ?? '' } : false;
      },
    }],
    toDOM: (node) => ['img', { src: node.attrs.src, alt: node.attrs.alt }],
  }),
  marks: schema.spec.marks,
});
