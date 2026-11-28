# MudTail: Architecture, Build and Tooling

> Standalone knowledge file. Covers how MudTail is organised as a library, how it is built and packaged, and the working rules learned along the way. Source: the MudTail development conversation (2026-11-09 → 2026-11-28) and `src/MudTail/README.md`.

## 1. What MudTail is, and the architectural decisions

MudTail is a Material-style UI framework: **Tailwind CSS v4 tokens + vanilla JavaScript + GSAP + SCSS**, with MudBlazor-style `--mud-palette-*` CSS variables. Google AI Studio generated it as a demo app. Claude took it over on 2026-11-09 to serve the **Blazor WASM Modular DLL client**: its layouts (`modules/client/Layouts.Default`) and the end-user sites, which are mostly **news, sports and art** sites.

### Decisions

| Decision | Why |
| --- | --- |
| **Split into a library (`src/`) and a showcase (`demo/`)** | The AI Studio app mixed framework code with demo screens. The demo now imports the library only through `mudtail` (a Vite alias), exactly like a consumer would. |
| **`src/index.js` is the only public API** | Anything not exported there is internal. The Blazor interop (`src/blazor.js`) re-exports it (`export * from './index.js'`) and adds handle-based functions. |
| **Framework-agnostic vanilla JS, callable from Blazor JS interop** | Blazor modules call it through `IJSObjectReference`. Components are classes or factories that return handles with `dispose()`. |
| **Markup-first for site components** | Editorial and site components are HTML + CSS that Razor can render with no interop. Interactivity comes from `data-mud` behaviours (see the behaviours file). |
| **Removed the AI Studio leftovers** | React, `@google/genai`, `motion`, `express`, `server.js`, `.aistudio/`, `public/`, and the bun/yarn lockfiles. npm is the package manager. |
| **Stable token names** | Layouts and other modules depend on `--mud-palette-*`. Don't rename them. |
| **One shared runtime in Blazor** | `Layouts.Default/node-app` bundles `mudtail/blazor`, so every module gets the same MudTail from `moduleHost.get('Layouts.Default')` instead of shipping its own copy. |

### Folder layout

```
src/                  the library (everything published)
  index.js            public JS API
  blazor.js           Blazor interop module (IJSObjectReference-friendly)
  core/               theme, theme-tokens.ts, form-validators.ts, animations (GSAP), icons, i18n, direction, plugins
  components/         MudButton, MudDialog, MudDrawer, MudTabs, MudAccordion, MudTooltip, MudAutocomplete,
                      MudLoading, MudProgress, MudEditForm, MudTreeView, MudStatCard
  behaviors/          autoInit + data-mud behaviours (ticker, score-strip, lightbox, mega-nav, reading-progress,
                      reveal, theme-toggle, password-toggle, stat-bars)
  dock/               MudDock (model.js = layout tree, MudDock.js = view)
  datatable/          MudDataTable + query engine (query.js)
  image-editor/       MudImageEditor, pipeline.js, render.js, recipe.js, outputs.js
  animator/           GSAP Animator Studio plugin (scene, player, studio/)
  locales/            ar.js (Arabic pack for MudTail's own UI)
  styles/             SCSS partials (mudtail.scss entry) + tailwind.css preset
demo/                 showcase: index.html (dashboard + component pages), site.html (public site), animator.html
  i18n/               demo localizer + Arabic catalog (ar/*.js)
  plugins/            countdown.plugin.js (sample plugin)
scripts/              plugin-tailwind.mjs (the mudtail-plugin-css CLI)
dist/                 build output (git-ignored)
```

## 2. Build, packaging and configuration

### Commands

| Command | What it does |
| --- | --- |
| `npm run dev` | Showcase at http://localhost:3000 (dashboard), `/site.html` (public site) and `/animator.html` (Studio) |
| `npm run build` | `clean`, then `build:lib`, `build:blazor`, `build:animator` and `build:css` |
| `npm run build:demo` | Showcase into `dist-demo/` |
| `npm test` | `node --import tsx --test "src/**/*.test.*"` |
| `npm run lint` | `tsc --noEmit` |

### Build outputs

| File | For |
| --- | --- |
| `dist/mudtail.js` | ES module for bundling apps (gsap and lucide stay external) |
| `dist/mudtail.blazor.js` | Self-contained ES module (gsap bundled) for `JS.InvokeAsync("import", …)` |
| `dist/mudtail.animator.js` | Animator plugin with the Studio (about 552 KB, 170 KB gzipped) |
| `dist/mudtail.animator.player.js` | Animator player only (about 322 KB, 107 KB gzipped) |
| `dist/mudtail.css` | Component styles and tokens, light and dark (sass, compressed) |
| `dist/tailwind.css` | Tailwind v4 preset (copied from `src/styles/tailwind.css`) |

### `vite.config.ts`: one config, several modes

```ts
// --mode lib     -> dist/mudtail.js         (external: /^gsap/, /^lucide/)
// --mode blazor  -> dist/mudtail.blazor.js  (everything bundled)
// --mode animator / animator-player -> the two Animator plugin files
// (no mode)      -> the demo app (root: demo/, @tailwindcss/vite, alias mudtail -> src/index.js)
if (mode === 'lib' || mode === 'blazor') {
  return {
    publicDir: false,
    build: {
      outDir: 'dist', emptyOutDir: false,          // the library builds share dist/
      sourcemap: true, target: 'es2022',
      lib: { entry: isBlazor ? 'src/blazor.js' : 'src/index.js', formats: ['es'],
             fileName: () => (isBlazor ? 'mudtail.blazor.js' : 'mudtail.js') },
      rolldownOptions: { external: isBlazor ? [] : [/^gsap($|\/)/, /^lucide($|\/)/] },
    },
  };
}
// demo: rolldownOptions.input = { index: demo/index.html, site: demo/site.html, animator: demo/animator.html }
// demo aliases: mudtail -> src/index.js, mudtail/animator -> src/animator/index.js, mudtail/animator/player -> player-index.js
```

### `package.json` (key parts)

```json
{
  "name": "mudtail", "type": "module", "version": "0.1.0",
  "exports": {
    ".": "./dist/mudtail.js",
    "./blazor": "./dist/mudtail.blazor.js",
    "./animator": "./dist/mudtail.animator.js",
    "./animator/player": "./dist/mudtail.animator.player.js",
    "./mudtail.css": "./dist/mudtail.css",
    "./tailwind.css": "./dist/tailwind.css",
    "./scss/*": "./src/styles/*"
  },
  "bin": { "mudtail-plugin-css": "./scripts/plugin-tailwind.mjs" },
  "files": ["dist", "src/styles", "src/core/plugin-tokens.js", "scripts"],
  "dependencies": { "gsap": "^3.15.1", "lucide": "^1.70.0" },
  "devDependencies": { "@tailwindcss/vite": "^4.3.3", "tailwindcss": "^4.3.3", "sass": "^1.108.1",
                       "tsx": "^4.21.0", "typescript": "^7.0.2", "vite": "^8.3.0", "@types/node": "^22.14.0" }
}
```

`MUDTAIL_VERSION` in `src/core/plugins.js` must equal `package.json`'s version. A test checks it.

### Visual Studio solution entry

MudTail is a Node.js project in `ModularBlazor.slnx` under `/src/`:

```xml
<!-- src/MudTail/MudTail.esproj : Microsoft.VisualStudio.JavaScript.Sdk/1.0.7204101 -->
<!-- Build: npm run build · Start/F5: npm run dev · Test: npm test · runs npm install if node_modules is missing -->
<Project Path="src/MudTail/MudTail.esproj" />
```

`dotnet build` on the solution runs `npm run build` and adds a few seconds. Set `ShouldRunBuildScript=false` in the `.esproj` to build it only on demand.

### Tests

- Unit tests run with `node --test` through tsx (`*.test.js` / `*.test.ts` next to the code).
- **Covered:** i18n, theme, theme tokens, form validators, dock model (15+ tests), datatable query (21), progress colours, EditForm, image pipeline (7), recipes (3), plugins (12), Animator scene and plugin.
- **Counts over time:** 11 → 27 → 48 → 54 → 56 → 58 → 65 → 68 → 80 (plugins), then 100 with the Animator.
- **Not covered:** DOM behaviours have no automated tests, because they need a browser-like environment. They were checked in the browser pane.

## 3. Bugs fixed and edge cases to avoid

- **Root `.gitignore` `*.json` rule:** it kept `package.json`, `package-lock.json` and `tsconfig.json` out of git, so a fresh clone couldn't build.
  - MudTail's own files are now tracked (commit `69cd0c1`, "Fix Package.json files").
  - `modules/client/Layouts.Default/node-app/package.json` is **still untracked** (see Pending).
- **Fixed during the library restructure:**
  - The autocomplete crashed on input like `(`: the text was used in a regex unescaped.
  - The autocomplete used fixed `id`s (two on one page clashed) and leaked a document click listener.
  - `attachTooltip` now returns a remover. Every component has `dispose()`.
  - The demo's `dark:` styles followed the OS. The preset now points them at `[data-theme="dark"]`.
- **`preserveEntrySignatures: 'exports-only'`:** without it, the Layouts.Default app build tree-shook `module.js` to nothing, because moduleHost calls the entry's exports.
- **Lightning CSS rewrites `:dir(rtl)`** into a list of `:lang()` selectors. Always write `[dir="rtl"]`.
- **The demo started twice on page load.** It now starts once.
- **Environment gotchas** (Windows + Git Bash):
  - Heredocs with complex quoting, backticks inside `node -e`, and regex escapes all break or lose characters. Write scripts to the scratchpad and run them with `node`, or use the Edit tool.
  - A full C: drive made bash output fail. Free space first.
  - A stale dev server can hold port 3000. The demo then ran on 3001.
  - A hidden browser pane pauses `requestAnimationFrame`, so GSAP animations don't advance. Verify through the DOM, or step GSAP forward by hand.
- **Unescaped HTML:** component options (titles, labels, tab content) are inserted as HTML. Never pass unescaped user or CMS content to them. The lightbox caption is the exception: it is inserted as text.

## 4. Pending tasks and next steps

- [ ] Track `modules/client/Layouts.Default/node-app/package.json`: add an exception to the root `.gitignore` `*.json` rule.
- [ ] Escape, or offer a text-only option for, component options that take HTML (titles, labels, tab content) before CMS content goes through them.
- [ ] Add DOM tests for behaviours (jsdom or happy-dom, or Playwright).
- [ ] Get a native-speaker review of the Arabic translations.
- [ ] Note: later sessions, outside this conversation, moved MudTail into the new Platform repo as part of the Layouts.Default redesign: a `UI.MudTail` runtime module, a code-splitting PR and the "MudTail V2 contract". Check the Platform repo and its notes before changing MudTail there.
