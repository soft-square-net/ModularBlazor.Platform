# The XR scene document

The XR plugin (`src/xr/`) reads and writes one JSON document. `normalizeProject()` in `schema.js` is the authority: it
completes missing values, drops unknown properties, clamps numbers, and refuses another `type` or a newer `version`.
`validateProject()` lists what is still wrong (a missing file, a link to a scene that does not exist) for the Designer.

```json
{
  "type": "mudtail-xr-scene",
  "version": 1,
  "title": "Gallery",
  "start": "hall",
  "assets": [{ "id": "statue", "kind": "model", "format": "glb", "name": "statue.glb", "src": "/files/statue.glb" }],
  "scenes": [{
    "id": "hall",
    "title": "Hall",
    "environment": { "background": "#1d2b45", "ground": { "size": 30 }, "sun": { "azimuth": 35, "elevation": 50 } },
    "camera": { "mode": "orbit", "position": [4, 2, 6], "target": [0, 1, 0] },
    "nodes": [
      { "id": "n1", "type": "model", "src": "asset:statue", "fit": 2, "position": [0, 0, 0] },
      { "id": "n2", "type": "hotspot", "label": "Garden", "position": [2, 1.5, 0], "action": { "type": "scene", "target": "garden" } }
    ]
  }]
}
```

Units are metres, `y` is up, the camera looks toward `-z` at yaw 0, rotations are in degrees.

## Document

| Field | Meaning |
| --- | --- |
| `title`, `start` | The document's name and the id of the scene that opens first |
| `assets[]` | `{ id, kind: model \| image \| panorama \| html, name, src, format? }`. A node or environment refers to one as `asset:<id>`; a plain address works too |
| `scenes[]` | `{ id, title, environment, camera, nodes }` |

`environment`: `background` (colour), `panorama` (an equirectangular 2:1 picture), `panoramaRotation`, `exposure`,
`ground { visible, size, color, grid }`, `ambient { color, intensity }`,
`sun { color, intensity, azimuth, elevation, shadows }`.

`camera`: `mode` (`orbit`, `walk`, `fly`, `look`), `position`, `target`, `eyeHeight`, `speed` (metres per second).

## Nodes

Common: `id`, `name`, `type`, `parent` (a group or any node), `position`, `rotation`, `scale`, `visible`, `action`.

| `type` | Own properties |
| --- | --- |
| `model` | `src`, `format` (`glb`, `gltf`, `obj`, `stl`), `fit` (largest side in metres; 0 keeps the model's own size) |
| `image` | `src`, `width`, `doubleSided` |
| `box`, `sphere`, `plane`, `cylinder` | `color`, `metalness`, `roughness`, `opacity` |
| `text` | `text`, `color`, `background` (empty = none), `size` (letter height), `billboard` |
| `panel` | `html`, `width`, `height`, `background`, `color`, `billboard` |
| `hotspot` | `label`, `color`, `size` |
| `group` | none |

`action`: `{ type: none }`, `{ type: "scene", target }`, `{ type: "info", title, text }`, `{ type: "url", url }`
(`http`, `https`, `mailto`, `tel` or relative) or `{ type: "teleport", position: [x, y, z] }`.

## Buildings

A scene may carry a `building`, made with the Designer's floor-plan editor. Lengths are metres; a plan point is
`[x, z]`, seen from above with `-z` up the page.

```json
{
  "apartments": [{ "id": "ap-1", "name": "Flat 1", "color": "#5c9ded" }],
  "levels": [{
    "id": "l-1", "name": "Ground floor", "height": 2.8,
    "walls": [{ "id": "w-1", "a": [0, 0], "b": [5, 0], "thickness": 0.15 }],
    "openings": [{ "id": "o-1", "wall": "w-1", "type": "window", "offset": 2.5, "width": 1.2, "height": 1.2, "sill": 0.9 }],
    "rooms": [{ "id": "r-1", "name": "Living", "apartment": "ap-1", "anchor": [2.5, 2] }],
    "furniture": [{ "id": "f-1", "item": "sofa", "position": [1.2, 0.55], "rotation": 0, "width": 2.1, "depth": 0.9, "height": 0.85 }],
    "underlay": { "src": "asset:a-1", "position": [0, 0], "width": 20, "aspect": 0.7, "opacity": 0.6, "visible": true }
  }]
}
```

- Rooms are not stored as outlines. They are the closed spaces the walls leave; a `rooms` entry gives the space that
  holds its `anchor` a name and an apartment.
- An opening's `offset` is the distance from the wall's `a` end to the opening's middle.
- `furniture` pieces come from the built-in catalogue (`src/xr/building/furniture.js`), drawn in code, so there are no
  model files to ship. `position` is the middle of the piece, `rotation` is in degrees clockwise seen from above (0 puts
  its back towards `-z`), sizes default to the catalogue's and `color` is optional. Unknown items are dropped.
- Levels stack in order, with a 0.2 m slab between them.
- `underlay` is the drawing being traced. It is kept in saved documents and left out of exported players.
- Areas shown in the editor are between the wall faces. They are a drafting aid, not a legal or sales measurement.
- Not there yet: stairs, curved walls, your own models in the plan, reading DWG directly (save it as DXF), keeping the 360° photo a room was
  traced from, and walking is not stopped by walls or
  furniture.

## Files and safety

- Asset addresses may be relative (to the scene file when it is loaded with `sceneSrc`), `http(s)`, `blob:` or `data:`
  for images and models. Anything else is not read. Files on another origin need CORS headers.
- Panel HTML is cleaned against an allow-list of elements and attributes before it is shown: no scripts, no event
  handlers, no frames, no forms.
- The Designer puts imported files inside the document as `data:` URLs, so a saved scene is self-contained but can be
  large (it warns when an imported file is over 20 MB). With `mediaPicker: true` the host supplies addresses instead.

## Exported player

**Export player** writes one HTML file: the standalone player script, the document and every file it could read,
as `data:` URLs. It needs no server and no network. Files that could not be fetched (CORS, 404) stay as addresses and are
reported. A `.gltf` must be imported together with its `.bin` and textures.

## Limits

- Models compressed with Draco, and KTX2 textures, are not supported (Meshopt is). Export without them.
- Pictures inside an HTML panel must be `data:` URLs. A panel is drawn to a texture: it is not interactive, and some
  browsers (Safari) may not allow the drawing, in which case the panel shows its text only.
- VR and AR need WebXR, a secure page (https or localhost) and supporting hardware. **Not tested on a real headset or
  an AR phone.**
