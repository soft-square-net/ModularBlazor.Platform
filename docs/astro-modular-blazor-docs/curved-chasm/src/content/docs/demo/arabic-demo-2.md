---
title: "Arabic demo 2"
description: "Run the second copy of the Arabic demo: every module, the new Content Designer Studio, MinIO, the Central Archive and the publishing dashboard."
sidebar:
  order: 3
---

The second copy of the [Arabic demo](/demo/), with its own data and ports, built from the current `main` of the
Platform and the modules. It is in [ModularBlazor.Samples](https://github.com/soft-square-net/ModularBlazor.Samples),
folder `demo/arabic-newsroom`, on the `main` branch. Some later additions are only on
[another branch](#only-on-the-branch-claudedemo-central-archive).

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
`Module.Impersonation`, `Module.Audience`, `Module.GeoIP`, `Module.Widgets` and `Modules.Ads.Server`.

## Run it

```powershell
git -C ModularBlazor.Samples switch main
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
- **Widgets:** the [Widgets module](https://github.com/soft-square-net/ModularBlazor.Module.Widgets) and the Studio's
  **Widgets** pane. The tenant administrator gets `widgets.read`, `widgets.manage` and `widgets.place`; the designer gets
  `widgets.read` and `widgets.place`. This addition has not been run on a fresh demo.
- **New Content Designer Studio**, turned on for the tenant, with the public stories' layouts saved as templates with
  Arabic names.
- **Publishing dashboard as the home page:** the script sets [`Shell:HomePage`](/guides/menus/#the-home-page) to
  `readers/export, contents/desk`: the first page the user's menu links to. The publishing dashboard opens for people
  who have it, and the simple editor (below) lands on *My desk*. The module list is under **Module status**.
- **A simple editor:** `demo.ps1 simple-editor` adds a writer, Salma Fouad, with four posts (a draft, one sent back, one
  in review, one published) and two tasks with a deadline, gives the kinds *Match report* and *Recipe* Arabic names
  (a name the tenant set is kept), and ships a one-page Arabic guide (`simple-editor-guide.md`). Safe to run again. It
  needs the *My desk* page of Content. Seen working on the running demo; a full start from nothing was not run.
- **Tournament data:** `seed-tournament.ps1`, run by `seed-extras.ps1`, makes the invented Palms Cup: four teams with
  13 players each, a one-leg league, line-ups for the first match, a 2-1 result with goals, an assist, a yellow card and a
  substitution. It skips what exists. The Tournament module is not installed by `install.ps1` on `main`, so on a fresh
  demo this part only warns until the module is installed. See [Tournament](/modules/tournament/).
- **Links in published pages:** `install.ps1` sets the address of a keyword's page (`/{language}/tags/{slug}`), the
  author page (`AuthorUrlTemplate`, `/{language}/authors/{slug}`), `Content:Render:SiteBaseUrl` (so list cards link to
  their posts) and `Seo:PublicBaseUrl` (so feed links keep the demo's port; this needs a Module.Seo that reads it). The
  script now also keeps a module's existing settings when it installs again; before, it looked in the wrong place and
  lost settings changed by hand. The install script was checked for syntax, not run from nothing.
- **Shifts:** `demo.ps1 shift` plans the demo shift to end where the desk's next planned shift starts (drafts count),
  checks out its own older shift first, and stops with a message, not an error, when another shift holds the desk's
  time or the next one starts in under 15 minutes. Needed because Shifts no longer lets two shifts of one unit overlap.
  Checked on a running demo with Windows PowerShell 5.1; PowerShell 7 not tried.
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

## Only on the branch `claude/demo-central-archive`

These are **not on `main`**. That branch in turn does not have the Widgets addition above, so no single branch has
everything.

```powershell
git -C ModularBlazor.Samples switch claude/demo-central-archive
```

- **Collabora Online:** Office documents from the Files explorer open in an editor (Collabora CODE, a container on
  `http://localhost:9980`; see [Storage's office editor](/modules/storage/#office-editor-collabora-over-wopi)). Set
  `DEMO_OFFICE=off` to leave it out. CODE is the development build: production needs a Collabora Online subscription.
- **Folder storage connection:** a Storage connection named `folder`, in `.data\folder-storage`, or in the folder or
  network share given in `DEMO_STORAGE_FOLDER`. A network share was not tried.
- **Web reader:** `http://alfajr.localhost:5280/reader/` shows the latest posts, sections and a post page, in Arabic or
  English, from the public [Readers service](/modules/readers/) only. It has no search; paging ("More") and several block
  types were not checked. The demo console links to it.

## Not verified

- A full setup from nothing with all the later changes (MinIO, the Central Archive, the home page), and signing in to
  the archive tenant in the browser.
- When the demo was added, the Elsa **Pending decisions** page answered 500; this has not been rechecked.
