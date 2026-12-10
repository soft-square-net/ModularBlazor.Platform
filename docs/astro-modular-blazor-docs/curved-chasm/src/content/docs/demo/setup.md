---
title: "Setup, step by step"
description: "Prepare a machine for the demo: tools, folders, token, ports, what the first run does and where data lives."
sidebar:
  order: 2
---


This page prepares your machine **once**; after it `demo.ps1 start` is enough. If you only want the command, jump to
[Run the demo](/demo/run/).

## 1. Tools

| Tool | Why | How to check |
| --- | --- | --- |
| Windows 10/11 and PowerShell | the demo scripts are PowerShell | `$PSVersionTable.PSVersion` |
| .NET 10 SDK | builds the platform and modules | `dotnet --version` |
| Docker Desktop (running) | PostgreSQL, Redis, RabbitMQ, OpenSearch, Mailpit | `docker info` |
| Node.js 20+ | only for the scripted recorder (Playwright) | `node --version` |
| Git | to fetch the repositories | `git --version` |
| Ollama (optional) | the AI scene, model `qwen3:4b` | `ollama list` |

:::note
About **12 GB** of free memory is enough for all the containers and the app together. Close what you do not need before a demo.
:::

## 2. The package token

Packages come from GitHub Packages, so you need a token with `read:packages`:

```powershell
$env:GITHUB_PACKAGES_TOKEN = '<your token>'
```

Keep it in your permanent environment variables if you do not want to retype it. Never put it in a file in a repository.

## 3. The repositories

Put the repositories **side by side** in one folder (call it the repos root). The names matter, because `demo.ps1` looks for them like this:

```text
repos-root/
  Platform/            the platform
  Readers/             the Readers service
  Module.Organization/  Module.Shifts/  Module.DynamicFields/  Module.Keywords/
  Module.Taxonomies/    Module.Content/  Module.NewsRoom/       Module.Storage/
  Module.Media/         Module.Archiving/ Module.Seo/           Module.ContentDesigner/
  Module.Site/          Module.Elsa/     Module.Search/         Module.Ai/
  Module.Readers/       Module.Impersonation/
  Module.Audience/      (optional)
  ModularBlazor.Samples/   this repository, with demo/arabic-newsroom
```

Pin each repository to the version you want to show (a tag or branch). The demo changes nothing inside the repositories: it builds from them and sets
the client and identity ports with its own environment variables.

:::caution[Versions]
The Ads Server module and the newsletter need a newer platform than the one pinned on some branches; if your version does not support
them they are left out and their scene stays optional. Details in [Troubleshooting](/demo/troubleshooting/).
:::

## 4. Ports

| Port | Service |
| --- | --- |
| `5170` | the Blazor app (client) |
| `5180` | the gateway (API, demo console and the public site) |
| `5190` | identity |
| `5225` / `5226` | Mailpit: UI and SMTP |
| `5640` | Readers |

The demo uses different ports from the normal development platform (`5070`/`5080`/`5090`) so both can run together. To change the port pass
`-GatewayPort`; identity becomes +10 and the client −10.

## 5. What the first run does

```powershell
cd ModularBlazor.Samples\demo\arabic-newsroom
powershell -ExecutionPolicy Bypass -File .\demo.ps1 start -ReposRoot D:\path\to\repos
```

1. **Checks** that every repository is there and remembers the folder in `.data/repos-root.txt`.
2. **Creates its secrets** in `.data/secrets.json`: the accounts' password and the service secrets. They are random per machine, so another machine differs.
3. **Starts the platform** through Aspire: the containers, then identity, core, client, gateway, Elsa Studio and the Readers service.
4. **Builds and installs the modules** by uploading each in dependency order, and gives each a service account with its minimum rights.
5. **Seeds** the structure, people, taxonomies, pictures, story types, design layouts, workflows and the Arabic stories.
6. **Seeds the extras**: runs the workflow for the newsroom items, exports the site's stories, indexes search and saves Readers' settings.
7. **Prints** the accounts and passwords and writes `demo-links.html`. Open the console with `demo.ps1 console`.

The first run takes 30–50 minutes (mostly building). If it stops half way the next start asks for `reset -Force` (otherwise half-seeded data could remain).

## 6. Where the data lives

| What | Where |
| --- | --- |
| Databases and indexes | Docker volumes `arabicdemo-data` and `arabicdemo-opensearch` |
| Secrets and the password | `demo/arabic-newsroom/.data/secrets.json` (outside Git) |
| Printed links | `demo-links.html` and `state.json` (outside Git) |
| Run logs | `apphost.log` and `apphost.err.log` |

`demo.ps1 stop` stops everything and keeps the data. `demo.ps1 reset -Force` deletes the two volumes and the secrets, so the next start begins from
nothing (and the password changes).

## 7. A quick check after setup

1. Open `http://localhost:5180/demo/index.html`: the console shows the scenes.
2. Press the first scene: the app opens on `alfajr`.
3. Open `http://alfajr.localhost:5180/`: the public site shows the stories.
4. Open `http://localhost:5225`: the mailbox works.

If all four work you are ready for the [first tutorial](/demo/tutorial-1-first-run/).
