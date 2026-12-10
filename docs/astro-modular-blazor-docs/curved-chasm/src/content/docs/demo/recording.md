---
title: "Record a video"
description: "The screen recorder in the demo console, and a Playwright script that plays the script and records it."
sidebar:
  order: 5
---


## Way 1: the recorder in the console

1. Open `http://localhost:5180/demo/index.html` (or `demo.ps1 console`) in Chrome or Edge.
2. Press **● Record** (or **● record this scene** on a scene card). The browser asks what to share: choose the app's **window** or
   **tab**, and tick "share tab audio" if you want sound.
3. Press **⧉ floating window** for a small always-on-top window with the current scene and Previous / Next / Record buttons, so you
   can present without going back to the console.
4. Press **■ Stop** (or the browser's "Stop sharing"). A file `fajr-demo-<scene>-<time>.webm` is saved to Downloads.

The file is WebM (VP9). Convert to MP4 with `ffmpeg -i in.webm -c:v libx264 -crf 22 out.mp4`. Nothing is uploaded; it all stays on
your machine. The microphone is not recorded: add narration with another tool, or share audio when picking the screen.

## Way 2: scripted run with Playwright

`walkthrough/walkthrough.mjs` plays the scenes in order in a real browser, shows an Arabic caption with the scene's title, saves a
screenshot per scene in `walkthrough/shots/` and, with `--video`, one WebM of the run:

```powershell
cd demo\arabic-newsroom\walkthrough
npm install
npx playwright install chromium
node walkthrough.mjs --video --only intro,org,newsroom
```

Options: `--only a,b` (scene ids from `scenes.json`), `--video`, `--headed`, `--hold 4000` (ms per scene) and `--channel msedge`.
The script signs in with the demo password from `.data/secrets.json`, once per scene's person; in a live demo use *Act as* instead.
