// Components ▸ Plugins ▸ XR: the XR plugin. A 3D / VR / AR scene player, and the Designer that makes the scenes.
import { use, hasPlugin, createComponent } from 'mudtail';
import xr from 'mudtail/xr';
import { componentPage } from './page.js';
import { sampleScene } from '../../xr/sample.js';
import { embedScript } from '../../xr/embed.js';

const ensure = () => { if (!hasPlugin('xr')) use(xr); };

const mountPlayer = (options) => (el) => {
  ensure();
  const host = document.createElement('div');
  host.setAttribute('data-no-i18n', '');
  host.style.maxWidth = '960px';
  const status = document.createElement('p');
  status.className = 'cp-tree-log';
  status.setAttribute('role', 'status');
  const handle = createComponent('xr-player', host, { scene: sampleScene(), ...options }, (name, p) => {
    if (name === 'scenechange') status.textContent = `scenechange: ${p.title}`;
    else if (name === 'activate') status.textContent = `activate: ${p.nodeId} (${p.action.type})`;
    else if (name === 'error') status.textContent = `error: ${p.message}`;
  });
  el.append(host, status);
  return () => handle.dispose();
};

export const XR_PAGE = {
  id: 'xr', label: '3D & XR', icon: 'plugin',
  render: () => componentPage({
    title: '3D, VR and AR scenes', trail: ['Components', 'Plugins'], kinds: ['Plugin', 'JS', 'Behaviour', 'Blazor'],
    lead: 'A plugin with two components. <strong>xr-player</strong> shows a scene of 3D models (glTF/GLB, OBJ, STL), pictures, 360° panoramas, text and HTML panels, with orbit, walk, fly and look controls (mouse, keyboard, touch and gamepad), hotspots that link scenes, and VR and AR where the browser has WebXR. <strong>xr-designer</strong> makes those scenes and exports them as one HTML file. Three.js loads only when a player comes near the screen. The Designer also has a <a href="./xr.html?tab=designer" target="_blank" rel="noopener"><strong>full-screen page</strong></a>.',
    examples: [
      {
        title: 'Player',
        description: 'Two linked scenes: a courtyard with a model, shapes, a picture and an HTML panel, and a 360° panorama. Without WebXR (most desktops) it is a plain 3D view and the VR and AR buttons stay hidden.',
        mount: mountPlayer({}),
        code: `import { use, createComponent } from 'mudtail';
          import xr from 'mudtail/xr/player';   // public pages: the player-only edition

          use(xr);
          createComponent('xr-player', document.querySelector('#view'), { sceneSrc: '/scenes/hall.json' }, {
            scenechange: (e) => console.log(e.sceneId),
            activate: (e) => console.log(e.nodeId, e.action),
          });`,
      },
      {
        title: 'Designer',
        description: 'Add objects from the toolbar or drop files on the view (glTF with its .bin and textures, OBJ, STL, images, HTML). Move, rotate and scale with the handles (T, R, S), link scenes with hotspots, then <strong>Save</strong> the JSON or <strong>Export player</strong>.',
        mount: (el) => {
          ensure();
          const host = document.createElement('div');
          host.setAttribute('data-no-i18n', '');
          host.style.height = '620px';
          host.style.border = '1px solid var(--mud-palette-lines-default)';
          host.style.borderRadius = '8px';
          host.style.overflow = 'hidden';
          const designer = createComponent('xr-designer', host, { scene: sampleScene(), embedScript });
          el.append(host);
          return () => designer.dispose();
        },
        code: `import xr from 'mudtail/xr';   // admin pages: player + Designer
          use(xr);
          const designer = createComponent('xr-designer', host, { sceneSrc: '/api/scenes/7', mediaPicker: true, download: false }, {
            save: ({ json }) => fetch('/api/scenes/7', { method: 'PUT', body: json, headers: { 'Content-Type': 'application/json' } }),
            pickmedia: ({ requestId, kind }) => openMediaLibrary(kind).then((m) => designer.completePick(requestId, m)),
          });
          // designer.getScene(), .setScene(doc), .save(), .exportEmbed(), .undo(), .redo(), .isDirty(), .preview()`,
      },
      {
        title: 'Markup and Razor',
        description: 'Server-rendered pages need no script of their own: the <code>data-mud="xr"</code> behaviour creates the player. Events bubble from the element as <code>xr:ready</code>, <code>xr:scenechange</code> …',
        html: `<div data-mud="xr" data-scene-src="/scenes/hall.json" data-scene-id="lobby"></div>`,
        mount: (el) => { el.innerHTML = '<p class="cp-tree-log">(markup sample: see the code below)</p>'; },
        language: 'HTML / Razor',
      },
      {
        title: 'Blazor',
        description: 'Load the plugin once, then create the player (or the Designer) like any MudTail component. Both editions register the same <code>xr</code> plugin, so load one per page.',
        code: `var mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
          await mud.InvokeAsync<JsonElement>("loadPlugin", "./_content/MudTail/mudtail.xr.player.js");
          _player = await mud.InvokeAsync<IJSObjectReference>("create", "xr-player", host,
              new { sceneSrc = $"/api/scenes/{SceneId}" }, DotNetObjectReference.Create(this));   // OnMudEvent
          // DisposeAsync: await _player.InvokeVoidAsync("dispose");`,
        language: 'Razor',
      },
    ],
    api: [
      { title: 'xr-player options', rows: [
        ['scene | sceneSrc, sceneId', 'The scene document (object or JSON) or the URL that serves it, and the scene to open.'],
        ['controls, xr, openLinks, lazy', 'All <code>true</code> by default: the toolbar, the VR/AR buttons, opening link hotspots, and loading only when near the screen.'],
      ] },
      { title: 'Player methods and events', rows: [
        ['gotoScene(id), setMode(mode), resetView(), activate(nodeId)', 'Modes: <code>orbit</code>, <code>walk</code>, <code>fly</code>, <code>look</code>.'],
        ['load({ scene | sceneSrc }), getScene(), enterVR(), enterAR(), exitXR()', 'VR and AR need a secure page (https or localhost) and a supporting browser.'],
        ['events', '<code>ready</code>, <code>scenechange</code>, <code>activate</code>, <code>link</code>, <code>xr</code>, <code>error</code>.'],
      ] },
      { title: 'xr-designer', rows: [
        ['options', '<code>scene | sceneSrc</code>, <code>sceneId</code>, <code>mediaPicker</code>, <code>download</code>, <code>embedScript | embedUrl</code>.'],
        ['methods', '<code>getScene()</code>, <code>getSceneJson()</code>, <code>setScene()</code>, <code>save()</code>, <code>exportEmbed()</code>, <code>importFiles(files)</code>, <code>addNode(type)</code>, <code>select(id)</code>, <code>openScene(id)</code>, <code>preview()</code>, <code>undo()</code>, <code>redo()</code>, <code>isDirty()</code>, <code>completePick(requestId, media)</code>.'],
        ['events', '<code>ready</code>, <code>change</code>, <code>save</code> (<code>{ json }</code>), <code>export</code> (<code>{ html, failed }</code>), <code>pickmedia</code> (<code>{ requestId, kind }</code>), <code>error</code>.'],
      ] },
      { title: 'Keyboard', rows: [
        ['Player', 'Walk/fly: W A S D or arrows, Q/E down/up, Shift faster. <kbd>R</kbd> reset, <kbd>F</kbd> full screen, <kbd>Enter</kbd> activates what is in the middle, <kbd>[</kbd> <kbd>]</kbd> previous / next scene.'],
        ['Designer', '<kbd>T</kbd> <kbd>R</kbd> <kbd>S</kbd> move / rotate / scale, <kbd>F</kbd> frame, <kbd>Delete</kbd>, <kbd>Ctrl+D</kbd>, <kbd>Ctrl+Z</kbd>, <kbd>Ctrl+Y</kbd>, <kbd>Ctrl+S</kbd>, <kbd>Esc</kbd>.'],
      ] },
    ],
  }),
};
