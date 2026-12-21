// A very small DOM and window for the ads runtime tests (node --test has no browser): just what the runtime and
// house.js touch. Listeners are counted so a test can prove dispose() leaves none behind.

export class FakeNode extends EventTarget {
  constructor(tagName, doc) {
    super();
    this.tagName = tagName.toUpperCase();
    this.doc = doc;
    this.children = [];
    this.parent = null;
    this.attrs = new Map();
    this.className = '';
    this.id = '';
    this.dataset = {};
    this._text = '';
    this.listeners = 0;
    this.removedProps = [];
    this.styleProps = new Map();
    this.style = {
      setProperty: (k, v) => this.styleProps.set(k, v),
      removeProperty: (k) => this.styleProps.delete(k),
    };
    const classes = new Set();
    this.classes = classes;
    this.classList = {
      add: (...c) => c.forEach((x) => classes.add(x)),
      remove: (...c) => c.forEach((x) => classes.delete(x)),
      contains: (c) => classes.has(c),
    };
  }
  addEventListener(name, fn, opts) { this.listeners++; super.addEventListener(name, fn, opts); }
  removeEventListener(name, fn, opts) { this.listeners--; super.removeEventListener(name, fn, opts); }
  get textContent() { return this.children.length ? this.children.map((c) => c.textContent).join('') : this._text; }
  set textContent(v) { this.children = []; this._text = String(v); }
  setAttribute(k, v) { this.attrs.set(k, String(v)); }
  getAttribute(k) { return this.attrs.has(k) ? this.attrs.get(k) : null; }
  removeAttribute(k) { this.attrs.delete(k); if (k === 'id') this.id = ''; }
  appendChild(child) { child.remove(); child.parent = this; this.children.push(child); return child; }
  remove() {
    if (!this.parent) return;
    this.parent.children = this.parent.children.filter((c) => c !== this);
    this.parent = null;
  }
  get isConnected() { return this.parent !== null || this === this.doc.body; }
  closest(selector) {
    if (selector !== '[lang]') throw new Error(`fake closest: ${selector}`);
    for (let n = this; n; n = n.parent) if (n.attrs.has('lang')) return n;
    return null;
  }
  find(tag) { return this.children.flatMap((c) => (c.tagName === tag.toUpperCase() ? [c] : []).concat(c.find(tag))); }
  count() { return 1 + this.children.reduce((n, c) => n + c.count(), 0); }
  totalListeners() { return this.listeners + this.children.reduce((n, c) => n + c.totalListeners(), 0); }
}

export function fakeDoc({ lang = 'en' } = {}) {
  const doc = {
    documentElement: { lang },
    createdTags: [],
    createElement(tag) { doc.createdTags.push(tag); return new FakeNode(tag, doc); },
    getElementById: () => null,
    querySelector: () => null,
  };
  doc.body = new FakeNode('body', doc);
  doc.head = new FakeNode('head', doc);
  return doc;
}

/** A page slot element inside the body (optionally inside a lang wrapper). */
export function slotElement(doc, adId, { parent = doc.body } = {}) {
  const el = new FakeNode('div', doc);
  el.dataset.adId = adId;
  parent.appendChild(el);
  return el;
}

export class FakeIntersectionObserver {
  static instances = [];
  constructor(cb, options) { this.cb = cb; this.options = options; this.targets = []; this.disconnected = false; FakeIntersectionObserver.instances.push(this); }
  observe(el) { this.targets.push(el); }
  disconnect() { this.disconnected = true; }
  fire(ratio) { this.cb([{ isIntersecting: ratio > 0, intersectionRatio: ratio }], this); }
}

/**
 * A window with a manual clock, a scripted fetch and an optional beacon.
 *   fetch(handler)  handler(url, init) → Response-like | Promise | 'hang' (never settles; honours abort)
 */
export function fakeWin({ width = 1024, height = 800, fetchHandler = () => 'hang', beacon = true, intersection = true, tcf = undefined } = {}) {
  const timers = new Map();
  let nextTimer = 1;
  let clock = 0;
  const fetches = [];
  const beacons = [];
  const win = {
    innerWidth: width,
    innerHeight: height,
    AbortController,
    Blob,
    setTimeout: (fn, ms) => { const id = nextTimer++; timers.set(id, { fn, at: clock + ms }); return id; },
    clearTimeout: (id) => { timers.delete(id); },
    setInterval: () => 0,
    clearInterval: () => {},
    fetch: (url, init) => {
      const record = { url, init, body: init?.body ? JSON.parse(init.body) : null };
      fetches.push(record);
      const result = fetchHandler(url, init, record);
      if (result === 'hang') {
        return new Promise((_, reject) => init?.signal?.addEventListener('abort', () => reject(new Error('aborted'))));
      }
      return Promise.resolve(result);
    },
    navigator: beacon ? { sendBeacon: (url, blob) => { beacons.push({ url, blob }); return beacon === 'refuse' ? false : true; } } : {},
  };
  if (intersection) win.IntersectionObserver = FakeIntersectionObserver;
  if (tcf) win.__tcfapi = tcf;
  return {
    win, fetches, beacons,
    tick(ms) { clock += ms; for (const [id, t] of [...timers]) if (t.at <= clock) { timers.delete(id); t.fn(); } },
    pendingTimers: () => timers.size,
  };
}

export const jsonResponse = (body, { ok = true, status = 200 } = {}) => ({ ok, status, json: async () => body });
export const flush = async (n = 6) => { for (let i = 0; i < n; i++) await new Promise((r) => setImmediate(r)); };
