# MudTail: Image Editor (MudImageEditor), Recipes and the Media API

> Standalone knowledge file covering the Photoshop-style browser image editor: its non-destructive pipeline, output sizes and upload modes, the **recipe** format that regenerates byte-identical exports later, the Blazor stream interop, and the `Media` host module (EF Core + local disk) that stores originals, variants and recipes.

## 1. Architectural decisions and business logic

- **It is a separate component** in `src/image-editor/`:
  - `pipeline.js`: pure maths, testable in Node.
  - `render.js`: canvas.
  - `MudImageEditor.js`: the UI.
  - `recipe.js`: the recipe format and validation.
  - `outputs.js`: rendering shared by the editor and recipes.
- **Non-destructive editing.** The edit is a plain object: `{ quarter, angle, flipH, flipV, adjust, preset, crop, annotations, background, resize }`.
  - The preview renders at up to **1,600 px**. Exports always use **full resolution**.
- **Every output size comes from the full-resolution crop**, never from the resized image, so nothing is upscaled. Downscaling uses halving steps for quality.
- **Two upload modes:**
  - `multipart`: one request with every size, plus `meta` and `recipe` JSON parts.
  - `stream`: one request per size; the body is the raw bytes and the metadata is in headers. The server reads `Request.Body` without buffering.
- **Blazor gets bytes as streams** (`IJSStreamReference`; JS returns a `Uint8Array`). With `saveWith: "dotnet"`, Save raises `save` instead of uploading, so the component stores the files with its own authorised `HttpClient`.
- **Recipes** were added so the database can keep the **untouched original + a JSON recipe** and regenerate the same exported files later. Uses: adding a size to every stored image, or rebuilding a lost file.
  - Replay uses **the same function as export** (`renderOutputs`), which is why the bytes match.
  - Coordinates are pixels of the full-size original after rotation.
  - The original's **SHA-256** fingerprints it.
  - A higher-resolution master with the same proportions is scaled (coordinates, stroke widths, blur).
  - Stored recipes are **normalised**: values clamped, unknown fields and shapes dropped, only plain colours and safe font names accepted. A recipe from the DB can't inject anything.
  - A newer `version` than this MudTail understands is **refused** rather than half-applied.
- **Media host module** (`modules/host/Media`: Domain, Application, Infrastructure):
  - Stores the original, variants and the recipe **unchanged** (byte for byte).
  - Stream mode: the **client picks the image id** (`crypto.randomUUID()`), and the first write to a new id creates the image.

## 2. Working code

### Using the editor

```js
import { MudImageEditor } from 'mudtail';
const editor = new MudImageEditor({
  src: '/media/harbour.jpg',                     // URL (needs CORS if cross-site), File, Blob or <img>
  format: 'webp', quality: 0.86,
  sizes: [
    { name: 'thumbnail', width: 160, height: 160, fit: 'cover' },
    { name: 'article', width: 1200, fit: 'width' },
    { name: 'hero', width: 1920, height: 1080, fit: 'cover' },
  ],                                             // fit: cover | contain | width | height | inside (never upscale) | fill
  upload: { url: '/api/v1/media/images', mode: 'multipart', includeOriginal: true, headers: { Authorization: `Bearer ${token}` } },
  // onSave(files, editor, recipe) to save your own way; onExport(files, recipe)
});
host.appendChild(editor.getElement());
// crop(rect | '16:9'), rotate(±1), flip('h'|'v'), straighten(deg), adjust({ contrast: 15 }), applyPreset('warm'),
// resize({ width }), exportImage({ format, quality }) → Blob, exportSizes(), upload(), download(name),
// getState()/setState(), getRecipe(), applyRecipe(recipe)
```

**Features:**
- **Tools:** move, crop, brush, highlighter, text, rect, ellipse, arrow, eyedropper. Keys `V C B H T U O A I`, Ctrl+Z/Y, Enter/Esc for crop, `[ ]` for brush size.
- **Crop ratios:** original, 1:1, 4:3, 3:2, 16:9, 21:9, 4:5, 3:4, 9:16, with 8 handles, rule of thirds and a size label.
- **Transform:** 90° turns, straighten ±45°, flips, and a background colour for straightened corners.
- **Adjustments:**
  - Light: exposure, brightness, contrast, highlights, shadows.
  - Colour: temperature, tint, saturation, vibrance, hue.
  - Effects: vignette, grain, sharpen, blur, grayscale, sepia, invert.
  - 12 presets with live thumbnails.
- **Checking:** histogram, hold **Compare**, 60-step undo, zoom/pan/pinch, Space+drag.
- **Formats:** WebP (default), JPEG (flattened on the background colour), PNG. AVIF only where the browser encodes it.

The pure helpers are exported: `applyAdjustments`, `histogram`, `fitSize`, `centeredCrop`, `rotatedBounds`, `presetAdjustments`, `DEFAULT_ADJUSTMENTS`, `FILTER_PRESETS`, `ASPECT_RATIOS`, `SIZE_PRESETS`, `loadImage`, `renderSize`, `canvasToBlob`.

### Stream upload to the Media module

```js
const id = crypto.randomUUID();
upload: {
  mode: 'stream', includeOriginal: true, headers: { Authorization: `Bearer ${token}` },
  url: `/api/v1/media/images/${id}/variants/{name}`,  // {name} is replaced per size; headers X-File-Name, X-Image-Size, X-Image-Width, X-Image-Height
  originalUrl: `/api/v1/media/images/${id}/original`, // sent first, raw bytes + X-File-Name
  recipeUrl: `/api/v1/media/images/${id}/recipe`,     // JSON, with upload.method (PUT or POST)
}
```

### Media API (`modules/host/Media/Media.Infrastructure/Endpoints/MediaImageEndpoints.cs`)

| Method | Route | Purpose |
| --- | --- | --- |
| GET | `/api/v1/media/images` | List (`[AsParameters] PaginationFilter`) |
| GET | `/{id}` | Image with its variants (download URLs) and the recipe |
| POST | `/` | Multipart: `files` (one part per size), `meta` JSON, `recipe` JSON, optional `original` |
| POST/PUT | `/{id}/variants/{size}` | Stream one size; `X-Image-Size` must match `{size}` |
| POST/PUT | `/{id}/original` | Stream the untouched original |
| PUT/POST | `/{id}/recipe` | Store the recipe text exactly as sent |
| GET | `/{id}/recipe`, `/{id}/original`, `/{id}/variants/{size}` | Read back (the original is ready for `renderRecipe`) |
| DELETE | `/{id}` | Remove |

- **Domain:** `MediaImage` (an `AuditableAggregateRoot<Guid>`) has `Name`, `OriginalPath`, `ContentType`, `Width`, `Height`, `Bytes`, `Sha256`, `RecipeJson`, `RecipeVersion` and `Variants`, plus `SetOriginal`, `SetRecipe` and `SetVariant`. `MediaVariant` has `Name`, `Path`, `FileName`, `ContentType`, `Width`, `Height`, `Bytes`.
- **Storage:** `LocalDiskMediaStore` behind `IMediaStore`.
- **Options** (`"Media"` section):

```json
"Media": { "Path": "assets/media", "MaxVariantMb": 25, "MaxOriginalMb": 50, "MaxRecipeKb": 1024,
           "MaxVariants": 20, "MaxDimension": 20000, "AllowedContentTypes": [] }
```

`AllowedContentTypes` is empty by default, which means jpeg, png, webp, avif and gif.

> Raw-body endpoints deliberately have **no `.Accepts(...)`**: it made routing answer 415 with no detail before the handler ran. The handler checks the bytes and returns a problem response instead. Size limits use `RequestSizeLimitAttribute` per endpoint.

### Blazor

```csharp
_editor = await mud.InvokeAsync<IJSObjectReference>("create", "imageEditor", host,
    new { src = url, saveWith = "dotnet" }, DotNetObjectReference.Create(this));
// OnMudEvent: opened, change, exported ({ files, recipe }), uploaded, save ({ files, recipe }), error

await using var js = await _editor.InvokeAsync<IJSStreamReference>("getFile", "thumbnail");   // or ("exportImage", "jpeg", 0.9)
await using var stream = await js.OpenReadStreamAsync(maxAllowedSize: 20_000_000);
await Http.PostAsync($"api/v1/media/images/{id}/variants/thumbnail", new StreamContent(stream));

// regenerate later, without the UI:
await _editor.InvokeVoidAsync("renderRecipe", originalUrl, recipeJson);   // then getFile(name) per file
```

### Recipe format (`type: "mudtail.image-recipe"`, `version: 1`)

```json
{
  "type": "mudtail.image-recipe", "version": 1, "createdAt": "2026-11-10T09:30:00.000Z",
  "source": { "name": "harbour", "width": 2400, "height": 1600, "type": "image/jpeg", "bytes": 482113, "sha256": "…" },
  "pipeline": ["rotate", "flip", "straighten", "background", "blur", "adjust", "annotate", "crop", "resize", "sizes", "encode"],
  "edit": { "quarter": 0, "angle": 0, "flipH": false, "flipV": false, "background": null, "adjust": { "contrast": 15 },
            "preset": "custom", "annotations": [], "crop": { "x": 0, "y": 150, "width": 2400, "height": 1350 }, "resize": { "width": 1600 } },
  "output": { "format": "webp", "quality": 0.86, "includeOriginal": true, "fileName": "harbour",
              "sizes": [{ "name": "thumbnail", "width": 160, "height": 160, "fit": "cover" }] },
  "files": [{ "name": "thumbnail", "fileName": "harbour-thumbnail.webp", "width": 160, "height": 160, "type": "image/webp", "bytes": 5120 }]
}
```

```js
import { renderRecipe, normalizeRecipe, createRecipe, matchSource, fingerprint, RecipeError } from 'mudtail';
const { files, recipe, warnings } = await renderRecipe(originalBlobOrUrl, storedJson, { verify: 'strict', sizes: ['hero'] });
// warnings: 'different-file' | 'different-resolution' | 'different-proportions'; strict + different file → RecipeError
editor.applyRecipe(storedJson);    // reopens the edit as one undoable step
```

The Export panel's Recipe section can copy it, download it as `.json`, load it from a file, or show it and apply a pasted one.

## 3. Bugs fixed and edge cases to avoid

- **Every click inside the editor ran `setTool`,** because the root's `data-tool` matched the tool-button detection. It was renamed to `dataset.activeTool`.
- **`mapPoint` rotate/flip order was wrong.** Correct: undo the rotation, then unflip; apply the flip, then rotate. It is now tested.
- **Extra sizes were rendered from the resized image** (upscaled). They now come from the full crop.
- **`formatBytes`** produced Arabic digits from the machine locale. It now uses plain digits.
- **A README shell edit garbled the Recipes section.** It was rewritten with a node script and checked.
- **Brush and line width is measured on screen,** not in image pixels, so a stroke drawn zoomed out is thicker in the export.
- **Byte-identical only in the same browser engine.** Another engine's WebP/JPEG encoder or text antialiasing can differ by a few bytes.
- **Cross-site images without CORS** can't be exported or fingerprinted. `includeOriginal` uploads then fail.
- **AVIF** is only produced where the browser can encode it; otherwise the browser falls back to PNG.
- **Verification:** both upload modes were tested with a fake XHR that recorded the requests, not against a server. Replay was checked as byte-identical after rotate, flip, straighten, filter, adjust, crop, resize, arrow and text.

## 4. Pending tasks and next steps

- [ ] Use the editor and the Media API end to end in a real Blazor module, with an authenticated upload.
- [ ] Server-side regeneration in .NET would need a separate implementation and would **not** be byte-identical. Keep regeneration in the browser or Blazor WASM.
- [ ] Optional: measure annotation widths in image pixels, so strokes look the same at any zoom.
- [ ] Move `LocalDiskMediaStore` to blob storage for production.
