---
title: 3D, VR and AR (XR)
description: "MudTail's XR plugin: a 3D, VR and AR scene player, a scene Designer, floor plans, DXF, PDF and RoomPlan import, 360° photo rooms and AR measuring."
sidebar:
  order: 19
---

The `xr` plugin (`src/MudTail/src/xr/`) has two components: `xr-player` shows a scene and `xr-designer` makes scenes
and exports them as one HTML page. It uses Three.js, bundled in chunks that load when a player nears the screen.

:::caution[Not tested on real hardware]
WebXR (VR sessions, controllers, teleport, AR placement and measuring) has **never run on a headset or a phone**; the
AR flows were tested with a stand-in session. Touch hardware, gamepads, Safari and Firefox are untested too, and the
plugin has not been loaded from a Blazor app. See [What was not tested](#what-was-not-tested).
:::

## Player and Designer

| Import | Built file (`npm run build:xr`) | Holds |
| --- | --- | --- |
| `mudtail/xr/player` | `mudtail.xr.player.js` | The player, for public pages |
| `mudtail/xr` | `mudtail.xr.js` | The player and the Designer |

`mudtail.xr.embed.js` is the standalone player that **Export player** writes into its page. Install one edition per
page.

```js
import { use, createComponent } from 'mudtail';
import xr from 'mudtail/xr';

use(xr);
createComponent('xr-player', host, { sceneSrc: '/scenes/hall.json' });
const designer = createComponent('xr-designer', other, {}, { save: ({ json }) => store(json) });
```

Markup works too, with `autoInit()`: `<div data-mud="xr" data-scene-src="/scenes/hall.json"></div>`.

The player shows glTF/GLB, OBJ and STL models, images, 360° panoramas, text, cleaned HTML panels, hotspots and links
between scenes, with orbit, walk, fly and look controls.

- **Player options:** `scene` or `sceneSrc`, `sceneId`, and `controls`, `xr`, `openLinks`, `lazy` (all `true`).
- **Player methods:** `gotoScene`, `setMode`, `resetView`, `setLevel`, `activate`, `load`, `getScene`, `enterVR`,
  `enterAR`, `exitXR`, `dispose`. **Events:** `ready`, `scenechange`, `activate`, `link`, `xr`, `error`.
- **Designer options:** `scene` or `sceneSrc`, `sceneId`, `mediaPicker`, `download` (default `true`),
  `embedScript` or `embedUrl`.
- **Designer methods:** `getScene`, `getSceneJson`, `setScene`, `save`, `exportEmbed`, `importFiles`, `addNode`,
  `floorPlan`, `preview`, `undo`, `redo`, `isDirty`, `completePick`. **Events:** `ready`, `change`, `save`, `export`,
  `pickmedia`, `error`.

## The scene document

One JSON document (`"type": "mudtail-xr-scene"`, `"version": 1`): assets, and scenes with their environment, camera
and nodes. Units are metres and `y` is up. `normalizeScene` and `validateScene` are on `getPlugin('xr')`. The full
format is in `src/MudTail/docs/xr-scene-format.md`.

```json
{
  "type": "mudtail-xr-scene", "version": 1, "title": "Gallery", "start": "hall",
  "assets": [{ "id": "statue", "kind": "model", "format": "glb", "name": "statue.glb", "src": "/files/statue.glb" }],
  "scenes": [{
    "id": "hall", "title": "Hall",
    "environment": { "background": "#1d2b45", "ground": { "size": 30 } },
    "camera": { "mode": "orbit", "position": [4, 2, 6], "target": [0, 1, 0] },
    "nodes": [{ "id": "n1", "type": "model", "src": "asset:statue", "fit": 2, "position": [0, 0, 0] }]
  }]
}
```

## Floor plans

The Designer's **Floor plan** button draws a building: trace a picture or a PDF page (two clicks on a known length set
the scale), draw walls, add doors and windows, name rooms, group them into apartments and stack floors. The 3D view
follows each change. A **Furniture** tool places pieces from a built-in catalogue. The tools have the keys V (select),
W (wall), D (door), N (window), F (furniture) and K (set scale).

## Import

| Source | How | Notes |
| --- | --- | --- |
| DXF | **Open drawing**; assign each layer to walls, doors, windows, drawing only or hide | ASCII DXF only. DWG and binary DXF are refused; save as DXF |
| Vector PDF | Open the page, then **Find walls in this PDF** | Uses the sheet's layers if kept, else line width and colour; reads the written scale, else 1:100. Scans have no lines: trace them |
| RoomPlan | **Open drawing** with a `CapturedRoom` saved as JSON | Apple does not document the layout; see below |

Check walls and scale before you import. `demo/xr/flat.dxf` is a sample.

## A room from a 360° photo

**Room from 360° photo** opens an equirectangular (2:1) photo. Click the corners where walls meet the floor, a ceiling
corner if you want the height, and two opposite corners of each door or window. Sizes come from the camera's height, so
enter it as measured and keep the camera level. They are estimates, not a survey.

The photo is only traced and is not stored, unless you tick **Keep the photo on the walls** (off by default), which
saves those parts of the photo in the scene and in exported players.

## AR on a phone

On a WebXR phone (Android, Chrome with ARCore), **Measure with AR** builds a room from tapped corners, and **See it in
my room** puts a furniture piece on the real floor. Neither is offered on iOS. Both need HTTPS or `localhost`; for a
dev server over USB use Chrome's port forwarding.

## Limits

- No Draco or KTX2 (Meshopt works). No stairs or curved walls, and walking is not stopped by walls.
- HTML panels are drawn to a texture: not interactive, and Safari may show only the text.
- The Designer stores imported files as `data:` URLs, so a saved scene can be large.
- Files from another origin need CORS headers.
- `UI.MudTail` does not ship these files: a Blazor host serves the built files and `chunks/` itself, then uses
  `loadPlugin` and `create("xr-player", …)`.

## What was not tested

| Area | State |
| --- | --- |
| VR headsets, AR phones | Never tried. AR logic was tested with a stand-in session only |
| AR measuring accuracy | Unverified |
| DXF | Only drawings written for the tests, no real architect's file; expect tuning |
| PDF walls | Only a generated sheet; the guess for files without layers is a heuristic |
| RoomPlan | Only a file written by us; expect fixes on a real export |
| 360° photo, photo on walls | Only a drawn test photo, never a real one |
| Touch, gamepad, Safari, Firefox | Untested |

Try it with `npm run dev` in `src/MudTail`: `/xr.html` (`?tab=designer`), or **Components ▸ Plugins ▸ 3D & XR**.
