---
title: "Tutorial 5: record a video of the demo"
description: "From a ten-second test to a WebM file ready to send."
sidebar:
  order: 11
---


**Time:** 15 minutes · **Level:** intermediate · **You will learn:** to record the demo by hand with the floating recorder, and automatically with Playwright. Full details in [Record a video](/demo/recording/).

## A. Recording by hand

1. Open the console in **Chrome or Edge**: `http://localhost:5180/demo/index.html`.
2. Press **● Record** and choose the app's **tab** (tick tab audio if you want sound).
3. Press **⧉ floating window**: a small always-on-top window shows the current scene with Previous and Next.
4. Open the scene from the floating window and present as in the script.
5. Press **■ Stop**. `fajr-demo-<scene>-<time>.webm` is saved to Downloads.
6. Play it in a browser or VLC. To convert: `ffmpeg -i in.webm -c:v libx264 -crf 22 out.mp4`.

:::tip
Try 10 seconds first and check picture and sound before recording a whole demo.
:::

## B. Recording automatically

```powershell
cd demo\arabic-newsroom\walkthrough
npm install
npx playwright install chromium
node walkthrough.mjs --video --hold 2500 --only intro,org,newsroom
```

- It opens each scene as the right user, draws a caption with its title and captures a screenshot in `walkthrough/shots/`.
- The video of all scenes is about 10 MB.
- Add `--headed` to watch it and `--hold 4000` to slow it down.

## What each covers

| | By hand | Automatic |
| --- | --- | --- |
| Voice-over | possible | no |
| Same result each time | no | yes |
| Uses Act as | yes | no: it signs each user in again |

After the five tutorials read [The full script](/demo/walkthrough/) and pick the scenes that suit your customer.
