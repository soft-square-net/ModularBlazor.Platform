---
title: "Tutorial 1: first run in ten steps"
description: "From an empty folder to a working console, with a check after each step."
sidebar:
  order: 7
---


**Time:** 10 minutes of work + build time · **Level:** beginner · **You will learn:** to start the demo and confirm it is healthy.

| # | Do | Check |
| --- | --- | --- |
| 1 | Finish the [Setup](/demo/setup/) | `docker info` and `dotnet --version` answer without errors |
| 2 | `cd ModularBlazor.Samples\demo\arabic-newsroom` | `dir` shows `demo.ps1` |
| 3 | `$env:GITHUB_PACKAGES_TOKEN = '...'` | `$env:GITHUB_PACKAGES_TOKEN.Length` is above zero |
| 4 | `powershell -ExecutionPolicy Bypass -File .\demo.ps1 start -ReposRoot <your folder>` | `== ...` headings appear one after another |
| 5 | Wait for `== Ready` (30–50 minutes the first time) | the accounts are printed and `demo-links.html` is written |
| 6 | Run `demo.ps1 console` or open `http://localhost:5180/demo/index.html` | the scene cards appear |
| 7 | Press the open-screen button on the first scene | the app opens on the sign-in screen for organisation `alfajr` |
| 8 | Sign in as `alfajr-admin@modular.local` with the printed password | the dashboard shows in Arabic, right to left |
| 9 | Open `http://alfajr.localhost:5180/` | the public site shows Arabic stories |
| 10 | `demo.ps1 stop`, then `demo.ps1 start` | `== Ready` returns within minutes and your data is as it was |

:::tip[Where is the password?]
It is printed once by `start` and stays in `.data/secrets.json`. It is one password for all demo accounts on your machine.
:::

## If a step fails

- Step 4: `GITHUB_PACKAGES_TOKEN` is empty or lacks `read:packages`. Set it again in the same session.
- Step 5: stops at Docker? Start Docker Desktop. Stops with "earlier setup stopped half way"? `demo.ps1 reset -Force`, then `start`.
- Step 6: the console shows Elsa's screen instead? The address must end in `/demo/index.html`, not `/demo/`.
- Step 8: "invalid credentials"? Check the organisation is `alfajr` and copy the password from `.data/secrets.json`.

Continue with [Tutorial 2](/demo/tutorial-2-story/).
