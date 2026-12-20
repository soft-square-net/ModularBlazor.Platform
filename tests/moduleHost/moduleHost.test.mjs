// moduleHost.js (BlzWebClient) running modules from memory, as the host does offline from the cached packages: in a
// real headless browser, because that is where blob: modules and import cycles behave as they do for users.
//
//   node --test tests/moduleHost/moduleHost.test.mjs        (plain Node, no npm install)
//
// Needs Chrome, Chromium or Edge: CHROME_PATH, or a usual install path. Without one the tests are skipped, but fail on
// CI. The page below gets the module files as JSON and the server knows no other url, so a chunk that loads can only
// have come from memory. UI.MudTail is tested as committed (its wwwroot): rebuild it before running this after a change.
import test, { before } from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const repo = fileURLToPath(new URL('../../', import.meta.url));
const moduleHost = join(repo, 'src/apps/blazor/ModularBlazor.BlzWebClient/wwwroot/moduleHost.js');
const mudtail = join(repo, 'modules/client/UI.MudTail/wwwroot');

const browser = [
  process.env.CHROME_PATH,
  '/usr/bin/google-chrome', '/usr/bin/chromium', '/usr/bin/chromium-browser',
  '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
].find((p) => p && existsSync(p));

// The script spec ActiveModuleService.ActivateAsync sends when a module has no served urls: the entry's code, and
// every other .js file of the package by its path (OtherScripts).
function offlineSpec(root, entry = 'js/module.js') {
  const files = {};
  for (const p of readdirSync(root, { recursive: true })) {
    const path = p.replaceAll('\\', '/');
    if (path.endsWith('.js') && path !== entry) files[path] = readFileSync(join(root, path), 'utf8');
  }
  return { styles: [], scripts: [{ id: 'test#js0', code: readFileSync(join(root, entry), 'utf8'), path: entry, files }] };
}

// Runs in the page. Each scenario returns plain data; the assertions are in the tests below.
async function scenarios(mudtailSpec) {
  const host = window.moduleHost;
  const out = {};
  const attempt = async (f) => { try { return { ok: await f() }; } catch (e) { return { error: String(e?.message ?? e) }; } };
  const within = (ms, f) => Promise.race([f(), new Promise((_, no) => setTimeout(() => no(new Error(`nothing after ${ms} ms`)), ms))]);
  const spec = (code, files) => ({ scripts: [{ id: 't', code, path: 'js/module.js', files }] });
  const scenario = async (name, f) => { out[name] = await attempt(() => within(60000, f)); };

  // runtime -> import(lang) -> runtime, the shape of Monaco's chunks.
  await scenario('lazyCycle', async () => {
    const errors = await host.activate('Cycle', spec(
      'import { early } from "./chunks/early.js"; export default () => ({ early, open: () => import(`./chunks/runtime.js`) });',
      {
        'js/chunks/early.js': 'export const early = "early";',
        'js/chunks/runtime.js': 'window.evaluated = (window.evaluated ?? 0) + 1; export const token = {}; export const language = () => import("./lang.js");',
        'js/chunks/lang.js': 'import { token } from "./runtime.js"; export const seen = token;',
      }));
    const api = host.get('Cycle');
    if (!api) return { errors };
    const runtime = await api.open();
    const lang = await runtime.language();
    const sameRuntime = lang.seen === runtime.token && (await api.open()) === runtime;
    host.deactivate('Cycle');
    return { errors, early: api.early, sameRuntime, evaluated: window.evaluated, afterDeactivate: await attempt(api.open) };
  });

  // Two chunks that import each other statically cannot be blobs; only the part that needs them may fail.
  await scenario('staticCycle', async () => {
    const errors = await host.activate('Static', spec(
      'export default () => ({ bad: () => import("./bad.js"), good: () => import("./good.js") });',
      {
        'js/bad.js': 'import "./shared.js"; import "./a.js";',
        'js/a.js': 'import "./b.js";',
        'js/b.js': 'import "./a.js";',
        'js/shared.js': 'export const s = 1;',
        'js/good.js': 'export { s } from "./shared.js";',
      }));
    const api = host.get('Static');
    if (!api) return { errors };
    const bad = await attempt(api.bad);
    const badAgain = await attempt(api.bad);
    const good = await attempt(async () => (await api.good()).s);
    host.deactivate('Static');
    return { errors, bad, badAgain, good };
  });

  await scenario('mudtail', async () => {
    const errors = await host.activate('UI.MudTail', mudtailSpec);
    const api = host.get('UI.MudTail');
    const result = { errors, active: !!api, areas: {}, languages: {} };
    if (!api) return result;

    for (const area of api.areaNames()) result.areas[area] = await attempt(async () => Object.keys(await api.load(area)).length);

    // A plugin the module ships: its own chunk, installed before its component is created.
    result.journalGrid = await attempt(async () => {
      await api.ensurePlugin('journal-entry-grid');
      const el = document.body.appendChild(document.createElement('div'));
      const grid = await api.create('journal-entry-grid', el, {});
      const drawn = el.querySelectorAll('input, [role=grid], table').length > 0 && Array.isArray(await grid.getRows());
      grid.dispose();
      el.remove();
      return drawn;
    });

    result.calendars = await attempt(async () => {
      const drawn = [];
      for (const [name, part] of [['calendar', '.mud-calendar__grid td'], ['task-calendar', '.mud-tcal__month']]) {
        await api.ensurePlugin(name);
        const el = document.body.appendChild(document.createElement('div'));
        const calendar = await api.create(name, el, {});
        drawn.push(!!el.querySelector(part));
        calendar.dispose();
        el.remove();
      }
      return drawn.every(Boolean);
    });

    // The code editor, then a language of each kind: their chunks import the runtime chunk back.
    const el = document.body.appendChild(document.createElement('div'));
    el.style.cssText = 'width:600px;height:300px';
    const samples = { json: '{"a": 1}', css: 'a { color: red }', html: '<p class="x">a</p>', javascript: 'const a = "b";', typescript: 'const a: string = "b";', razor: '<p>@a</p>', xml: '<a b="c"/>', yaml: 'a: "b"', sql: "select 'a' from b" };
    for (const [language, value] of Object.entries(samples)) {
      result.languages[language] = await attempt(async () => {
        const editor = await api.create('monaco', el, { language, value });
        // Coloured by the language's own chunk: more than one kind of token (plain text has only mtk1).
        const kinds = () => new Set([...el.querySelectorAll('.view-line span[class*=mtk]')].map((s) => s.className)).size;
        for (let i = 0; kinds() < 2 && i < 100; i++) await new Promise((r) => setTimeout(r, 50));
        const coloured = kinds() > 1;
        editor.dispose();
        el.replaceChildren();
        return coloured;
      });
    }
    host.deactivate('UI.MudTail');
    return result;
  });

  return out;
}

const page = `<!doctype html><meta charset="utf-8"><link rel="icon" href="data:,"><body><script src="/moduleHost.js"></script><script type="module">
const problems = [];
addEventListener('error', (e) => problems.push(String(e.message)));
addEventListener('unhandledrejection', (e) => problems.push(String(e.reason?.message ?? e.reason)));
const spec = await (await fetch('/mudtail.json')).json();
const results = await (${scenarios})(spec).catch((e) => ({ crashed: String(e) }));
await fetch('/report', { method: 'POST', body: JSON.stringify({ results, problems }) });
</script>`;

async function runInBrowser() {
  const requests = [];
  const profile = mkdtempSync(join(tmpdir(), 'module-host-'));
  let server, child, timer;
  try {
    return await new Promise((done, fail) => {
      server = createServer(async (req, res) => {
        const send = (type, body) => res.writeHead(200, { 'content-type': type }).end(body);
        if (req.url === '/') return send('text/html', page);
        if (req.url === '/moduleHost.js') return send('text/javascript', readFileSync(moduleHost));
        if (req.url === '/mudtail.json') return send('application/json', JSON.stringify(offlineSpec(mudtail)));
        if (req.url === '/report') {
          const parts = [];
          for await (const part of req) parts.push(part);
          res.end();
          return done({ ...JSON.parse(Buffer.concat(parts).toString('utf8')), requests });
        }
        requests.push(req.url);
        res.writeHead(404).end();
      });
      server.listen(0, '127.0.0.1', () => {
        child = spawn(browser, ['--headless=new', '--no-sandbox', '--disable-gpu', '--no-first-run', '--window-size=1200,800',
          `--user-data-dir=${profile}`, `http://127.0.0.1:${server.address().port}/`], { stdio: 'ignore' });
        child.on('error', fail);
      });
      timer = setTimeout(() => fail(new Error('The browser did not report back in 3 minutes')), 180000);
    });
  } finally {
    clearTimeout(timer);
    if (child && child.exitCode === null) await new Promise((r) => { child.once('exit', r); child.kill(); });
    server?.closeAllConnections();
    server?.close();
    try { rmSync(profile, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 }); } catch { /* still locked: the OS's temp cleanup */ }
  }
}

const skip = !browser && !process.env.CI ? 'no Chrome, Chromium or Edge found (set CHROME_PATH)' : false;
let run;
before(async () => {
  if (skip) return;
  assert.ok(browser, 'no Chrome, Chromium or Edge found (set CHROME_PATH)');
  run = await runInBrowser();
});

const ran = (name) => {
  assert.equal(run.results[name]?.error, undefined, `${name} did not finish`);
  return run.results[name].ok;
};

test('chunks that import each other through import() load from memory, once', { skip }, () => {
  const r = ran('lazyCycle');
  assert.deepEqual(r.errors, []);
  assert.equal(r.early, 'early');
  assert.equal(r.sameRuntime, true, 'the chunk and the one importing it back share one instance');
  assert.equal(r.evaluated, 1);
  assert.match(r.afterDeactivate.error, /no longer active/);
});

test('a static import cycle fails the import that needs it, not the module', { skip }, () => {
  const r = ran('staticCycle');
  assert.deepEqual(r.errors, []);
  assert.match(r.bad.error, /import cycle/);
  assert.match(r.badAgain.error, /import cycle/);
  assert.equal(r.good.ok, 1);
});

test('UI.MudTail activates from memory', { skip }, () => {
  const r = ran('mudtail');
  assert.deepEqual(r.errors, []);
  assert.equal(r.active, true);
});

test("UI.MudTail's components load on first use from memory", { skip }, () => {
  const { areas = {}, languages = {}, journalGrid, calendars } = ran('mudtail');
  assert.ok(Object.keys(areas).length >= 7, 'areas');
  for (const [area, r] of Object.entries(areas)) assert.ok(r.ok > 0, `load('${area}'): ${r.error}`);
  assert.deepEqual(journalGrid, { ok: true });
  assert.deepEqual(calendars, { ok: true });
  assert.ok(Object.keys(languages).length > 0, 'languages');
  for (const [language, r] of Object.entries(languages)) assert.equal(r.ok, true, `the code editor colours ${language}: ${r.error ?? 'it does not'}`);
});

test('nothing was requested from the server, and nothing went wrong unnoticed', { skip }, () => {
  assert.deepEqual(run.requests, []);
  // Monaco's workers do not run from memory (see UI.MudTail/node-app/README.md): its language services say so this way.
  const noWorker = "Cannot read properties of null (reading 'postMessage')";
  assert.deepEqual(run.problems.filter((p) => p !== noWorker), []);
});
