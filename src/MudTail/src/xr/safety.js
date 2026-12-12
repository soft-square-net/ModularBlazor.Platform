// MudTail XR: scene documents can come from anywhere, so their URLs and HTML are checked before use.

const SCHEME = /^([a-z][a-z0-9+.-]*):/i;
const clean = (url) => String(url ?? '').replace(/[\u0000- ]+/g, '');

/** A URL a file may be read from: relative, http(s), blob, or data that is not a page or a script. */
export function isSafeAssetUrl(url) {
  const value = clean(url);
  if (!value) return false;
  const scheme = SCHEME.exec(value)?.[1].toLowerCase();
  if (!scheme) return true;
  if (scheme === 'http' || scheme === 'https' || scheme === 'blob') return true;
  return scheme === 'data' && /^data:(image\/|model\/|application\/(octet-stream|gltf|sla|vnd\.ms-pki\.stl)|text\/plain|;|,)/i.test(value);
}

/** A URL a person may be sent to from a hotspot. */
export function isSafeLinkUrl(url) {
  const value = clean(url);
  if (!value) return false;
  const scheme = SCHEME.exec(value)?.[1].toLowerCase();
  return !scheme || ['http', 'https', 'mailto', 'tel'].includes(scheme);
}

const TAGS = new Set(('a abbr article aside b bdi bdo blockquote br caption cite code col colgroup dd del dfn div dl dt em figcaption figure ' +
  'footer h1 h2 h3 h4 h5 h6 header hr i img ins kbd li main mark nav ol p pre q s samp section small span strong sub sup table tbody ' +
  'td tfoot th thead time tr u ul var').split(' '));
const DROP = new Set(['script', 'style', 'template', 'iframe', 'object', 'embed', 'form', 'svg', 'math', 'noscript', 'link', 'meta', 'title', 'head']);
const ATTRIBUTES = new Set(['class', 'dir', 'lang', 'title', 'alt', 'width', 'height', 'colspan', 'rowspan', 'datetime', 'style', 'href', 'src']);

/**
 * Panel HTML reduced to text, layout and images: an allow list of elements and attributes. Uses an inert document, so
 * nothing runs or loads while it is read. Returns markup ready for innerHTML.
 */
export function sanitizeHtml(html, parser = new globalThis.DOMParser()) {
  const doc = parser.parseFromString(String(html ?? ''), 'text/html');
  const walk = (node) => {
    for (const child of [...node.childNodes]) {
      if (child.nodeType === 3) continue;
      if (child.nodeType !== 1) { child.remove(); continue; }
      const tag = child.localName;
      if (DROP.has(tag)) { child.remove(); continue; }
      walk(child);
      if (!TAGS.has(tag)) { child.replaceWith(...child.childNodes); continue; }
      for (const { name, value } of [...child.attributes]) {
        const bad = !ATTRIBUTES.has(name)
          || (name === 'href' && !isSafeLinkUrl(value))
          || (name === 'src' && !isSafeAssetUrl(value))
          || (name === 'style' && /url\s*\(|expression|@import|position\s*:\s*fixed|\\/i.test(value));
        if (bad) child.removeAttribute(name);
      }
      if (tag === 'a') { child.setAttribute('target', '_blank'); child.setAttribute('rel', 'noopener noreferrer'); }
    }
  };
  walk(doc.body);
  return doc.body.innerHTML;
}
