import tailwindcss from '@tailwindcss/vite';
import { readdirSync } from 'fs';
import path from 'path';
import { defineConfig, type Plugin } from 'vite';

const root = import.meta.dirname;
const lib = path.resolve(root, 'src');

// The outputs of one config, picked with --mode:
//   lib    -> dist/mudtail.js         ES module for bundler consumers (gsap and lucide stay external)
//   blazor -> dist/mudtail.blazor.js  ES module for Blazor's JS.InvokeAsync("import", ...), with the large components
//             (dock, tree, image editor, explorer) in dist/chunks/, loaded on first use
//   monaco-workers -> dist/monaco/*.worker.js  Monaco's web workers (editor, json, css, html), which the 'monaco' area
//             starts from setMonacoBase(url); the host serves them next to its chunks
//   animator -> dist/mudtail.animator.js  the Animator Studio plugin (GSAP plugins inside, GSAP core from MudTail)
//   animator-player -> dist/mudtail.animator.player.js  the same plugin without the Studio, for sites that only play scenes
//   video  -> dist/mudtail.video.js     the Video plugin: player with self-served ads + the ad-break editor
//   video-player -> dist/mudtail.video.player.js  the same plugin without the editor, for public sites
//   lite   -> dist/mudtail.lite.js      the core JavaScript only (src/lite); every other part is a plugin entry in
//             dist/lite/plugins/<name>.js (one per file in src/lite/plugins), sharing the core's chunks in dist/lite/chunks/
//   xr     -> dist/mudtail.xr.js         the XR plugin: 3D / VR / AR player + scene Designer (Three.js in chunks)
//   xr-player -> dist/mudtail.xr.player.js  the same plugin without the Designer
//   xr-embed -> dist/mudtail.xr.embed.js   the standalone player the Designer puts into exported pages
//   richtext -> dist/mudtail.richtext.js  the RichText plugin: the WYSIWYG editor (ProseMirror inside)
//   json-diagram -> dist/mudtail.json-diagram.js  the JSON Diagram Viewer plugin, styles included
//   journal-entry-grid -> dist/mudtail.journal-entry-grid.js  the Journal Entry Grid plugin, styles included
//   calendar -> dist/mudtail.calendar.js            the Calendar plugin (a date or a date range), styles included
//   task-calendar -> dist/mudtail.task-calendar.js  the Task Calendar plugin (tasks and shifts), styles included
//   ads    -> dist/mudtail.ads.js       the Ads plugin (Google Ad Manager slots)
//   ads-site -> dist/mudtail.ads.site.js  the Ads site edition: standalone, for server-rendered public pages
//   slider-site -> dist/mudtail.slider.site.js  the page slider, standalone, for server-rendered public pages
//   video-site -> dist/mudtail.video.site.js  the video player, standalone, for server-rendered public pages
//   (none) -> the demo/showcase app in demo/ (dev server, or `build:demo` into dist-demo/)

// The Blazor build serves Monaco's stylesheet as the 'monaco' pack and its workers from dist/monaco/, so the stylesheets
// Monaco's modules import and the worker URLs they build for bundlers (`new URL('x.worker.js', import.meta.url)`) are
// left out: those would be inlined into the chunk as base64 in a library build, and a worker URL on the WebApi's
// origin could not be started from the app's origin anyway (MudMonaco starts them through a same-origin blob).
function monacoForBlazor(): Plugin {
  const isMonaco = (id: string) => /[\\/]node_modules[\\/]monaco-editor[\\/]/.test(id);
  return {
    name: 'mudtail-monaco-for-blazor',
    enforce: 'pre',
    resolveId(source, importer) {
      if (importer && isMonaco(importer) && source.endsWith('.css')) return '\0mudtail-empty-css';
      return null;
    },
    load(id) {
      return id === '\0mudtail-empty-css' ? 'export default undefined;' : null;
    },
    transform(code, id) {
      if (!isMonaco(id) || !code.includes('import.meta.url')) return null;
      // Each replacement stays on its line, so the source's own mapping still holds (map: null).
      const out = code
        .replace(/new Worker\(new URL\([^)]*\.worker\.js['"], import\.meta\.url\),\s*\{[^}]*\}\)/g, 'null')
        .replace(/new URL\(['"][^'"]+\.js['"], import\.meta\.url\)/g, 'undefined');
      return { code: out, map: null };
    },
  };
}

// package.json's sideEffects lists the library's files only, so the demo build would drop the demo modules that only run
// code: the bodies of the MudTail Lite examples. A transform hook's answer wins over package.json. (The library's own
// files that run code on import belong in that list, not here: src/bundle.test.js checks them.)
function keepDemoSideEffects(): Plugin {
  return {
    name: 'mudtail-keep-demo-side-effects',
    apply: 'build',
    transform(_code, id) {
      const file = path.relative(root, id.split('?')[0]).replace(/\\/g, '/');
      return /^demo\/.*\.js$/.test(file) ? { moduleSideEffects: true } : null;
    },
  };
}

export default defineConfig(({ mode }) => {
  if (mode === 'monaco-workers') {
    const vs = path.resolve(root, 'node_modules/monaco-editor/esm/vs');
    return {
      publicDir: false,
      build: {
        outDir: 'dist/monaco',
        emptyOutDir: true,
        sourcemap: false,
        target: 'es2022',
        lib: {
          entry: {
            editor: path.resolve(vs, 'editor/editor.worker.js'),
            json: path.resolve(vs, 'languages/features/json/json.worker.js'),
            css: path.resolve(vs, 'languages/features/css/css.worker.js'),
            html: path.resolve(vs, 'languages/features/html/html.worker.js'),
          },
          formats: ['es'],
          fileName: (_format, name) => `${name}.worker.js`,
        },
        rolldownOptions: { output: { chunkFileNames: 'shared-[hash].js' } },
      },
    };
  }

  if (mode === 'lite') {
    // One build, many entries: the core (src/lite/index.js) and one entry per file in src/lite/plugins. Rollup
    // splits the modules the entries share into dist/lite/chunks/, so the core and a plugin never hold two copies of
    // the same state (the theme, the locale, the icons, the behaviours). gsap, lucide and monaco stay external.
    const pluginsDir = path.resolve(lib, 'lite/plugins');
    const plugins = readdirSync(pluginsDir).filter((f) => f.endsWith('.js')).map((f) => f.slice(0, -3));
    const entry: Record<string, string> = { 'mudtail.lite': path.resolve(lib, 'lite/index.js') };
    for (const name of plugins) entry[`lite/plugins/${name}`] = path.resolve(pluginsDir, `${name}.js`);
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        lib: {
          entry,
          formats: ['es'],
          fileName: (_format, name) => `${name}.js`,
        },
        rolldownOptions: {
          external: [/^gsap($|\/)/, /^lucide($|\/)/, /^monaco-editor($|\/)/],
          output: { chunkFileNames: 'lite/chunks/[name]-[hash].js' },
        },
      },
    };
  }

  if (mode === 'animator' || mode === 'animator-player') {
    const playerOnly = mode === 'animator-player';
    // A plugin module: loadPlugin('./mudtail.animator.js') at runtime, or import 'mudtail/animator' in a bundler.
    // It never imports GSAP's core (it uses ctx.gsap), so only the GSAP plugins it registers are bundled.
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        lib: {
          entry: path.resolve(lib, playerOnly ? 'animator/player-index.js' : 'animator/index.js'),
          formats: ['es'],
          fileName: () => (playerOnly ? 'mudtail.animator.player.js' : 'mudtail.animator.js'),
        },
        rolldownOptions: { external: [/^gsap$/] },
      },
    };
  }

  if (mode === 'slider-site') {
    // slider-site -> dist/mudtail.slider.site.js  the standalone page slider for server-rendered pages: GSAP core bundled,
    //                its plugins as chunks beside it (UI.MudTail serves them from js/plugins/)
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        lib: {
          entry: path.resolve(lib, 'animator/site.js'),
          formats: ['es'],
          fileName: () => 'mudtail.slider.site.js',
        },
        rolldownOptions: { output: { minify: true, chunkFileNames: 'chunks/slider-site-[name]-[hash].js' } },
      },
    };
  }

  if (mode === 'video-site') {
    // video-site -> dist/mudtail.video.site.js  the standalone player for server-rendered pages: no MudTail runtime
    //               (UI.MudTail serves it, with the hls.js and dash.js chunks, from js/plugins/)
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        lib: {
          entry: path.resolve(lib, 'video/site.js'),
          formats: ['es'],
          fileName: () => 'mudtail.video.site.js',
        },
        rolldownOptions: { output: { minify: true, chunkFileNames: 'chunks/video-site-[name]-[hash].js' } },
      },
    };
  }

  if (mode === 'video' || mode === 'video-player') {
    const playerOnly = mode === 'video-player';
    // video        -> dist/mudtail.video.js         player + ad-break editor (admin pages)
    // video-player -> dist/mudtail.video.player.js  player only (public sites)
    // hls.js and dash.js stay dynamic imports: chunks next to the plugin, fetched only for .m3u8 / .mpd sources.
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        lib: {
          entry: path.resolve(lib, playerOnly ? 'video/player-index.js' : 'video/index.js'),
          formats: ['es'],
          fileName: () => (playerOnly ? 'mudtail.video.player.js' : 'mudtail.video.js'),
        },
        rolldownOptions: { output: { chunkFileNames: 'chunks/video-[name]-[hash].js' } },
      },
    };
  }

  if (mode === 'xr' || mode === 'xr-player') {
    const playerOnly = mode === 'xr-player';
    // xr        -> dist/mudtail.xr.js         3D / VR / AR player + scene Designer
    // xr-player -> dist/mudtail.xr.player.js  player only (public sites)
    // Three.js stays a dynamic import: chunks next to the plugin, fetched when a player first comes on screen.
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        lib: {
          entry: path.resolve(lib, playerOnly ? 'xr/player-index.js' : 'xr/index.js'),
          formats: ['es'],
          fileName: () => (playerOnly ? 'mudtail.xr.player.js' : 'mudtail.xr.js'),
        },
        rolldownOptions: { output: { chunkFileNames: 'chunks/xr-[name]-[hash].js' } },
      },
    };
  }

  if (mode === 'xr-embed') {
    // The standalone player that the Designer's "Export player" puts into a page: one minified classic script with
    // Three.js inside, so the exported file needs no server and no network.
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: false,
        target: 'es2022',
        minify: true,
        lib: {
          entry: path.resolve(lib, 'xr/embed.js'),
          formats: ['iife'],
          name: 'mudXrEmbed',
          fileName: () => 'mudtail.xr.embed.js',
        },
        rolldownOptions: { output: { codeSplitting: false, minify: true } },
      },
    };
  }

  if (mode === 'richtext') {
    // A plugin module like the video's: loadPlugin('./mudtail.richtext.js'), or import 'mudtail/richtext' in a bundler.
    // ProseMirror is inside it and nowhere else in the core bundles; it imports nothing from MudTail.
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        lib: { entry: path.resolve(lib, 'richtext/index.js'), formats: ['es'], fileName: () => 'mudtail.richtext.js' },
      },
    };
  }

  if (mode === 'json-diagram') {
    // A plugin module: loadPlugin('./mudtail.json-diagram.js'), or import 'mudtail/json-diagram' in a bundler.
    // Its stylesheet is inside it, and it imports nothing from MudTail.
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        lib: { entry: path.resolve(lib, 'json-diagram/index.js'), formats: ['es'], fileName: () => 'mudtail.json-diagram.js' },
      },
    };
  }

  if (mode === 'journal-entry-grid') {
    // A plugin module: loadPlugin('./mudtail.journal-entry-grid.js'), or import 'mudtail/journal-entry-grid' in a bundler.
    // Its stylesheet is inside it, and it imports nothing from MudTail.
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        lib: { entry: path.resolve(lib, 'journal-entry-grid/index.js'), formats: ['es'], fileName: () => 'mudtail.journal-entry-grid.js' },
      },
    };
  }

  if (mode === 'calendar' || mode === 'task-calendar') {
    // Plugin modules like the Journal Entry Grid's: stylesheet inside, nothing imported from MudTail.
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        lib: { entry: path.resolve(lib, `${mode}/index.js`), formats: ['es'], fileName: () => `mudtail.${mode}.js` },
      },
    };
  }

  if (mode === 'ads' || mode === 'ads-site') {
    const site = mode === 'ads-site';
    // ads      -> dist/mudtail.ads.js       the plugin (loadPlugin / import 'mudtail/ads'); imports nothing from MudTail
    // ads-site -> dist/mudtail.ads.site.js  the standalone site edition for server-rendered pages: one small minified
    //             file, no MudTail runtime (UI.MudTail serves it from js/plugins/)
    return {
      publicDir: false,
      build: {
        outDir: 'dist',
        emptyOutDir: false,
        sourcemap: true,
        target: 'es2022',
        minify: site,
        lib: {
          entry: path.resolve(lib, site ? 'ads/site.js' : 'ads/index.js'),
          formats: ['es'],
          fileName: () => (site ? 'mudtail.ads.site.js' : 'mudtail.ads.js'),
        },
        // A library build keeps whitespace in ES output; the site edition is for page speed, so minify it fully.
        rolldownOptions: site ? { output: { minify: true } } : {},
      },
    };
  }

  if (mode === 'lib' || mode === 'blazor') {
    const isBlazor = mode === 'blazor';
    return {
      publicDir: false,
      plugins: isBlazor ? [monacoForBlazor()] : [],
      build: {
        outDir: 'dist',
        emptyOutDir: false, // the two library builds and the CSS build share dist/
        sourcemap: true,
        target: 'es2022',
        lib: {
          entry: isBlazor ? path.resolve(lib, 'blazor.js') : path.resolve(lib, 'index.js'),
          formats: ['es'],
          fileName: () => (isBlazor ? 'mudtail.blazor.js' : 'mudtail.js'),
        },
        rolldownOptions: {
          // Bundler consumers resolve gsap, lucide and monaco-editor themselves (and Monaco's workers and CSS with them).
          external: isBlazor ? [] : [/^gsap($|\/)/, /^lucide($|\/)/, /^monaco-editor($|\/)/],
          // The Blazor build loads the large components (src/areas) on first use: each is a chunk next to it.
          output: { chunkFileNames: 'chunks/[name]-[hash].js' },
        },
      },
    };
  }

  return {
    root: path.resolve(root, 'demo'),
    plugins: [tailwindcss(), keepDemoSideEffects()],
    resolve: {
      // The demo uses the library only through its public entry, like any consumer would.
      alias: [
        // MudTail Lite (the tutorial's frames): the same names as package.json's exports, from Lite's own entries.
        { find: /^mudtail\/lite$/, replacement: path.resolve(lib, 'lite/index.js') },
        { find: /^mudtail\/lite\/([\w-]+)$/, replacement: `${lib.replace(/\\/g, '/')}/lite/plugins/$1.js` },
        { find: /^mudtail\/mudtail\.lite\.css/, replacement: path.resolve(lib, 'styles/lite/mudtail.lite.scss') },
        { find: /^mudtail\/lite\/plugins\/([\w-]+)\.css/, replacement: `${lib.replace(/\\/g, '/')}/styles/lite/plugins/$1.scss` },
        { find: /^mudtail\/xr\/player$/, replacement: path.resolve(lib, 'xr/player-index.js') },
        { find: /^mudtail\/xr$/, replacement: path.resolve(lib, 'xr/index.js') },
        { find: /^mudtail\/richtext$/, replacement: path.resolve(lib, 'richtext/index.js') },
        { find: /^mudtail\/json-diagram$/, replacement: path.resolve(lib, 'json-diagram/index.js') },
        { find: /^mudtail\/journal-entry-grid$/, replacement: path.resolve(lib, 'journal-entry-grid/index.js') },
        { find: /^mudtail\/calendar$/, replacement: path.resolve(lib, 'calendar/index.js') },
        { find: /^mudtail\/task-calendar$/, replacement: path.resolve(lib, 'task-calendar/index.js') },
        { find: /^mudtail\/ads$/, replacement: path.resolve(lib, 'ads/index.js') },
        { find: /^mudtail\/video\/player$/, replacement: path.resolve(lib, 'video/player-index.js') },
        { find: /^mudtail\/video$/, replacement: path.resolve(lib, 'video/index.js') },
        { find: /^mudtail\/animator\/player$/, replacement: path.resolve(lib, 'animator/player-index.js') },
        { find: /^mudtail\/animator$/, replacement: path.resolve(lib, 'animator/index.js') },
        { find: /^mudtail$/, replacement: path.resolve(lib, 'index.js') },
      ],
    },
    build: {
      outDir: path.resolve(root, 'dist-demo'),
      emptyOutDir: true,
      rolldownOptions: {
        input: {
          index: path.resolve(root, 'demo/index.html'), // framework dashboard
          site: path.resolve(root, 'demo/site.html'), // public-site showcase
          news: path.resolve(root, 'demo/news.html'), // news home page (MudTail components, Arabic RTL)
          animator: path.resolve(root, 'demo/animator.html'), // GSAP Animator Studio (full screen)
          slider: path.resolve(root, 'demo/slider.html'), // Page slider: RTL, accessibility and no-JS check page
          video: path.resolve(root, 'demo/video.html'), // video player with ads + the ad-break editor
          xr: path.resolve(root, 'demo/xr.html'), // XR scene player and Designer
          'json-diagram': path.resolve(root, 'demo/json-diagram.html'), // JSON Diagram Viewer
          'lite-frame': path.resolve(root, 'demo/lite-frame.html'), // one live example of the MudTail Lite tutorial
        },
      },
    },
    server: {
      port: 3000,
      fs: { allow: [root] },
    },
  };
});
