---
title: "Troubleshooting and what was not verified"
description: "Common faults when running the demo, and an honest list of what was not tested."
sidebar:
  order: 90
---


## Common faults

| Symptom | Cause and fix |
| --- | --- |
| `Port ... is in use` | Another platform uses the port. Stop it, or change `-GatewayPort` (identity +10, app −10). |
| "Docker is not running" | Start Docker Desktop and run the command again. |
| A module fails to build | Check `GITHUB_PACKAGES_TOKEN`, and that the module repositories match the `Platform` version. |
| The seed stopped half way | `demo.ps1 reset -Force`, then `demo.ps1 start`. The seed does not resume. |
| The lock banner does not show | Run `demo.ps1 shift`; the lock is retaken with the shift. |
| Nobody in *Act as* | It lists only people with rights, and you must be signed in as Laila (`alfajr-admin`). |
| The AI scene says "unavailable" | Run Ollama locally (`ollama run qwen3:4b`) and reload. |
| The confirmation mail never arrives | Open Mailpit at `http://localhost:5225`; all mail stays on the machine. |
| The public site does not open | Use `alfajr.localhost`, not `localhost`. |
| The console shows "Loading Elsa Studio" | Open `http://localhost:5180/demo/index.html` in full; `/demo/` alone falls through to Elsa Studio. |
| "Could not load the module" in the content designer | Client modules load on demand: do not open `/contentdesigner/studio/...` directly. Open Fields, then Content designer from the menu, then the post (pinned versions). |
| "Your account does not have the right" on a screen | Each person sees only their own. Use the role the scene names (the Cast tab). |
| Recording does not start | Use Chrome or Edge, and pick a window or tab in the browser's dialog. |

## What was not verified

See the box at the top of each chapter: **"Checked in a browser"** means the screen was opened with the person named and
captured; **"Not fully verified"** means the steps were written from the code and the docs and not fully played. In general:

- **AI** needs a local Ollama (not installed here). **Readers/newsletter**: the screen opened and the posts were exported, but subscribing and sending were not tried. **Ads**: the module is not installed in this demo because the pinned Platform is older than it needs.
- The live script was not played end to end by a person; the automated run only opened and captured each screen.
- The consent wording in the Audience module is a draft not approved by a lawyer.
