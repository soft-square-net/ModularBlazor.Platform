# MudTail: GSAP Animator Studio and Player (the `animator` Plugin)

> Standalone knowledge file for the Animator (`src/animator/`): a browser animation studio built on GSAP and shipped as a MudTail **plugin**, with a responsive scene format, a timeline, and a player that runs scenes on news, sport and art sites, in Razor markup and in Blazor. It comes in two builds: full (Studio + player) and player-only.

## 1. Architectural decisions and business logic

- **It is a plugin, not core.** Plugin `animator` registers:
  - the components `animator-studio` and `animator-player`;
  - the behaviour `data-mud="animator-scene"`;
  - its icons, its Arabic messages (`messages.ar.js`) and its styles.
  - It depends on the plugin system (file 10).
- **Two builds from shared pieces:**
  - **`plugin-core.js`:** what both builds share (`depsFor`, `playerComponentFactory`, the scene behaviour, `PLAYER_ICONS`, `ANIMATOR_VERSION = '1.0.0'`).
  - **`plugin.js`:** the full build (Studio, templates, presets, Studio styles, GSDevTools), `dist/mudtail.animator.js`, **552 KB / 170 KB gzipped**.
  - **`player-plugin.js`:** the player only, `dist/mudtail.animator.player.js`, **322 KB / 107 KB gzipped**.
  - **Same plugin name, same API,** so a scene plays the same in both. Only **one build per page**, because MudTail refuses a second plugin with the same name.
  - `plugin.test.js` keeps them in sync (same name and version, player without the Studio).
  - **Which build to use:** editor pages use the full build; public sites use the player.
- **The scene format** (`scene.js`), `type: 'mudtail-animator-scene'`, `version: 1`:
  - **Layers** of the kinds `group, shape, text, image, svg, icon, video, audio, html, canvas`, plus **clips** (timeline entries), labels, assets and settings.
  - **Views:** Desktop, Tablet and Mobile by default, plus custom views. Each view **inherits the base design**, and any layer property can be overridden per view (`setLayerProps`, `isOverridden`, `resetOverrides`). Clips resolve per view too (`resolveClip`).
  - `pickView(scene, containerWidth)` chooses the view; `viewScale` scales the stage.
  - Every layer has an "In other views" setting (for example, stretch a full-screen background).
  - **Scenes are normalised and sanitised** (`normalizeScene`, `validateScene`, `sanitize.js` `isSafeUrl`), because they come from a database or CMS.
- **Animations:**
  - 16 clip types and about 90 one-click presets (`presets.js`).
  - Eases come from `eases.js`, including a CustomEase bézier editor.
  - Effects come from `effects.js`, and canvas effects from `canvas-effects.js`.
- **GSAP plugins** (`gsap-plugins.js`, `registerAnimatorPlugins`): MorphSVG, DrawSVG, MotionPath (points dragged on the Stage), SplitText, Text, ScrambleText, Physics2D, PhysicsProps, CustomEase, CustomBounce, CustomWiggle, EasePack, Draggable, Inertia, Flip, ScrollTrigger, Observer, ScrollTo, and GSDevTools (full build only).
  - **Left out:** PixiPlugin and EaselPlugin (they need other libraries), ScrollSmoother (it takes over the whole page's scrolling) and CSSRulePlugin (deprecated).
- **Studio** (`studio/`: `Studio.js`, `stage.js`, `timeline-panel.js`, `inspector.js`, `library.js`, `ease-editor.js`, `io.js`):
  - **Stage:** select, drag with snap guides, resize and rotate handles, double-click to edit text, drop media files.
  - **Timeline:** move and stretch clips; drag labels and the playhead.
  - **Library:** shapes, text, icons, images, SVG, video, audio, HTML and canvas effects.
  - **Inspector:** per-view layer settings, the animation editor, interactions and scene settings.
  - **Undo.**
  - **Saving:** save in the browser, export and import JSON, copy embed code (MudTail, JS or Blazor), download a standalone HTML page. The `save` event hands the JSON to the host, so Blazor stores it through its API.
- **Player** (`player.js`), the thing that runs on sites:
  - **Triggers:** `load`, `visible`, scroll scrub (optionally pinned), `click`, `hover`.
  - **Slideshows:** labels become slides, with buttons, dots, swipe, wheel and arrow keys.
  - **In the scene:** layer interactions and draggable or throwable layers.
  - **Responsive:** picks the view from the container width and animates the switch.
  - **Reduced motion** is respected by default.
- **Five templates** (`templates.js`, `sceneFromTemplate`): slideshow, cartoon, logo reveal, stats board, interactive playground.

## 2. Working code

### Bundler

```js
import { use, createComponent } from 'mudtail';
import animator from 'mudtail/animator/player';      // editor pages: 'mudtail/animator'
use(animator);
const player = createComponent('animator-player', host, {
  src: '/scenes/match-intro.mudscene.json',           // or scene: object | JSON string
  view: 'auto', trigger: 'visible', controls: true, loop: false, reducedMotion: 'respect', height: 'auto', label: 'Match intro',
}, (name, payload) => {});                            // ready, play, pause, complete, view, slide, interaction, error
player.play(); player.next(); player.goTo('goal'); player.setView('mobile');
// pause, toggle, restart, reverse, seek, progress, timeScale, prev, load; duration / time / view getters
// Calls made while options.src is still loading are queued and replayed once it is ready.
```

### Razor / plain markup (behaviour)

```html
<div data-mud="animator-scene" data-src="/scenes/x.mudscene.json" data-trigger="visible" data-controls="true"></div>
<!-- or an inline <script type="application/json"> child; also data-view, data-fit, data-loop -->
<script> document.querySelector('[data-mud=animator-scene]').mudAnimator.next(); </script>
```

### Blazor

```csharp
await mud.InvokeAsync<PluginInfo>("loadPlugin", "./_content/MudTail/mudtail.animator.player.js");   // Studio pages: mudtail.animator.js
_player = await mud.InvokeAsync<IJSObjectReference>("create", "animator-player", host,
    new { scene = sceneJson, trigger = "load" }, DotNetObjectReference.Create(this));
// Studio: create("animator-studio", host, new { scene }, ref) → OnMudEvent("save", sceneJson) → PUT to your API
```

### Build

```bash
npm run build:animator    # both dist/mudtail.animator.js and dist/mudtail.animator.player.js (vite modes animator, animator-player)
npm run dev               # Studio at /animator.html?template=slideshow|cartoon|logo|stats|interactive
```

`package.json` exports `./animator` and `./animator/player`, and `build` includes `build:animator`. The demo has an Animator page in the Plugins sidebar group, and the showcase site (`demo/site`) plays a slideshow with the player build.

## 3. Bugs fixed and edge cases to avoid

- **Infinite repeat made the timeline about 10 billion seconds long.** Clips set to repeat forever now repeat until the scene ends, and again on each scene loop.
- **Full-screen backgrounds left empty bands** in the Tablet and Mobile views. They now stretch per view, and the "In other views" setting was added.
- **The slideshow froze after a view switch,** and the stage went empty while a slide was holding. Both are fixed.
- **Gradient text showed a box** when split into letters (SplitText plus `background-clip: text`). Fixed.
- **GSDevTools in the player build:** the `devtools` option needs the full build. The player build logs a warning instead.
- **Loading both builds** on one page fails (same plugin name). Pick one.
- **A hidden browser pane pauses animation,** so the site slideshow advancing was confirmed by stepping GSAP by hand. Watch it once in a visible browser.
- **Scenes are untrusted input.** Keep URLs passing `isSafeUrl`, and keep HTML layers sanitised.

## 4. Pending tasks and next steps

- [ ] **Smaller player:** most of the 322 KB is GSAP plugins. Load each GSAP plugin only when a scene uses it (dynamic imports keyed by clip type).
- [ ] Store scenes through a backend API (a Scenes or Media module), and add a Blazor Studio page that saves on `save`.
- [ ] Watch the site slideshow in a visible browser, and run the player inside the real Blazor host.
- [ ] Arabic and RTL review of the Studio UI.
