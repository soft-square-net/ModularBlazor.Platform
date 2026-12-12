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
