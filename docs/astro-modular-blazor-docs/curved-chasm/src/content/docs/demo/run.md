---
title: "Run the demo"
description: "Requirements, the command, ports, daily commands and the demo console."
sidebar:
  order: 3
---


:::note
The ports and command on this page are for the first demo. The current `demo/arabic-newsroom` folder is
[Arabic demo 2](/demo/arabic-demo-2/), with other ports and more modules.
:::

## Requirements

- Windows, the .NET 10 SDK, Docker Desktop and Node.js (only for the scripted recorder).
- The environment variable `GITHUB_PACKAGES_TOKEN` (a `read:packages` token) to build the modules.
- `Platform`, `Readers` and the `Module.*` repositories side by side in one folder, each on the version you want to show.
  Optional modules: `Module.Audience` (newsletter) and the Ads Server module `ModularBlazor.Modules.Ads.Server`; they are installed
  when they sit next to the rest and the platform version supports them.
- Ports `5170` (app), `5180` (gateway), `5190` (identity), `5225`/`5226` (mail) and `5640` (Readers) free.
- Optional: a local Ollama on `11434` with the model `qwen3:4b`, for the AI scene.

## One command

```powershell
cd ModularBlazor.Samples\demo\arabic-newsroom
powershell -ExecutionPolicy Bypass -File .\demo.ps1 start -ReposRoot D:\ASP\Claude\ModularBlazor\arabicdemo
```

The first run builds, installs the modules and seeds the data (about 30–50 minutes); later runs take minutes. At the end it
prints the accounts and their passwords and writes `demo-links.html`.

| Command | What it does |
| --- | --- |
| `demo.ps1 start` | starts the platform (and on the first run builds, installs and seeds) |
| `demo.ps1 console` | opens the demo console (`http://localhost:5180/demo/index.html`) |
| `demo.ps1 shift` | puts the team on duty again and retakes the demo lock; run it on the morning of a demo |
| `demo.ps1 unlock` | the tenant admin force-unlocks the seeded locked content, with a reason |
| `demo.ps1 switch-off` / `switch-on` | turns Content's workflow switch off or on |
| `demo.ps1 stop` | stops the platform; the data stays |
| `demo.ps1 reset -Force` | deletes the demo data, so the next start seeds again |

## Addresses

| What | Address |
| --- | --- |
| The app (organisation `alfajr`) | `http://localhost:5170/login` |
| Demo console | `http://localhost:5180/demo/index.html` |
| Public site | `http://alfajr.localhost:5180` |
| Mail inbox (Mailpit) | `http://localhost:5225` |
| Elsa Studio | `http://localhost:5180/studio/elsa/workflows` |

## An hour before the demo

1. `demo.ps1 shift`, so the team is checked in (a shift lasts 22 hours).
2. Open the console and check that the first scene opens the app.
3. Sign in **once** as `alfajr-admin@modular.local` (Laila Al-Mansour) and never sign out: travel with Act as.
4. Try the recorder for ten seconds ([Record a video](/demo/recording/)).
