---
title: "Arabic demo 2"
description: "Run the second copy of the Arabic demo: every module, the new Content Designer Studio, MinIO, the Central Archive and the publishing dashboard."
sidebar:
  order: 3
---

The second copy of the [Arabic demo](/demo/), with its own data and ports, built from the current `main` of the
Platform and the modules. It is in [ModularBlazor.Samples](https://github.com/soft-square-net/ModularBlazor.Samples),
folder `demo/arabic-newsroom`, on the branch `claude/arabic-demo` (**not merged into `main`** when this was written).

:::caution[Development only]
Accounts and secrets are made on your machine at the first start. Keep the demo on your own machine.
:::

## Requirements

As for the [first demo](/demo/run/#requirements): Windows, the .NET 10 SDK, Docker Desktop and `GITHUB_PACKAGES_TOKEN`
to build the modules. Put `Platform`, `Readers` and these repositories side by side. All of them are needed, the script
stops and lists what is missing:

`Module.Organization`, `Module.Shifts`, `Module.DynamicFields`, `Module.Keywords`, `Module.Taxonomies`,
`Module.Content`, `Module.NewsRoom`, `Module.Storage`, `Module.Media`, `Module.Archiving`, `Module.Seo`,
`Module.ContentDesigner`, `Module.Site`, `Module.Elsa`, `Module.Search`, `Module.Ai`, `Module.Readers`,
`Module.Impersonation`, `Module.Audience`, `Module.GeoIP` and `Modules.Ads.Server`.

## Run it

```powershell
git -C ModularBlazor.Samples switch claude/arabic-demo
cd ModularBlazor.Samples\demo\arabic-newsroom
powershell -ExecutionPolicy Bypass -File .\demo.ps1 start -ReposRoot <folder with Platform, Readers and the modules>
powershell -ExecutionPolicy Bypass -File .\demo.ps1 console
```

`stop`, `reset -Force`, `shift`, `unlock` and `switch-on` / `switch-off` work as in the [first demo](/demo/run/#one-command).
The first run changes two files of your Platform checkout: the web client's `wwwroot/appsettings.json` (ports and home
page) and the identity service's `appsettings.Development.json` (the demo's tenant). Use a checkout you can restore.

## Addresses

| What | Address |
| --- | --- |
| The app (organisation `alfajr`, or `archive`) | `http://localhost:5270/login` |
| Demo console | `http://localhost:5280/demo/index.html` |
| Public site | `http://alfajr.localhost:5280` |
| Identity | `http://localhost:5290` |
| Mail inbox (Mailpit; SMTP on 5326) | `http://localhost:5325` |
| Readers | port `5740` |
| MinIO: S3 API and console | ports `5300` and `5301` |

The data is in the Docker volumes `arabicdemo2-data`, `arabicdemo2-opensearch` and `arabicdemo2-minio`, and the
deployment id is `arabicdemo2`.

## What it adds

- **More modules:** the Ads Server, GeoIP (without a database, so addresses are unknown) and the Audience admin pages.
- **New Content Designer Studio**, turned on for the tenant, with the public stories' layouts saved as templates with
  Arabic names.
- **Publishing dashboard as the home page:** the script sets [`Shell:HomePage`](/guides/menus/#the-home-page) to
  `readers/export`. The module list is under **Module status**.
- **MinIO as secondary storage:** the Storage connection `minio`, bucket `arabicdemo2`. New files still go to the local
  disk until a platform admin places the tenant, or a tier, on it (Storage connections page). The bucket allows anonymous
  downloads and this MinIO release lacks security fixes. A machine without the image cached may fail to pull it (not
  checked).
- **Central Archive:** a second tenant `archive` (unit *Central Services > Central Archive*), administrator
  `archive-admin@modular.local`, with the demo password. `alfajr` is linked to it (`archive.deposit`, `archive.read`,
  1 GB collection quota). Deposit from the Files explorer or a post. `central-archive.ps1` runs on every start and only
  adds what is missing.
- **Extra deposit hosts:** a deposit of a file on a tenant's own S3 bucket is refused unless Storage knows the host.
  List such hosts in `.data\exchange-hosts.txt`, one a line (not in Git), then restart. They are passed as
  `Storage:Exchange:AllowedHosts`.

## Not verified

- A full setup from nothing with all the later changes (MinIO, the Central Archive, the home page), and signing in to
  the archive tenant in the browser.
- When the demo was added, the Elsa **Pending decisions** page answered 500; this has not been rechecked.
