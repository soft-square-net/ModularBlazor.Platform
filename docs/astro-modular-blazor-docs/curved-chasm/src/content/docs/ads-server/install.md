---
title: Install and set up
description: Build and install the Ads Server module, its database migrations on the four engines, the host secrets, the permissions and a tenant ready to show ads.
sidebar:
  order: 2
---

This tutorial takes a platform host from no Ads Server to a tenant whose post pages can ask for ads. Ads stay **off**
until the last step. Before you start, the host needs:

- [Module.Site](/modules/site/), which serves the public pages that show the ads;
- a platform admin account, to install the module;
- a tenant whose site host names are on its **Hosts** (Tenants page).

## 1. Build the module

The module lives in its own repository, `ModularBlazor.Modules.Ads.Server`. It is **not published as NuGet
packages**: you build it and upload the build output, like the other runtime modules. It builds against the platform's
packages from the soft-square-net GitHub Packages feed. That feed needs a token even though the packages are public:

1. Create a classic personal access token with `read:packages`.
2. Put it in the environment as `GITHUB_PACKAGES_TOKEN` (the repository's `NuGet.Config` reads it).

```powershell
dotnet build -c Release
```

The platform version the module builds against is pinned once, in `global.json` (the Module SDK version).

| Project | What it is |
| --- | --- |
| `ModularBlazor.Modules.Ads.Server.Web` | The entry assembly: the server module (routes, migrations). Its build output is what you install |
| `ModularBlazor.Modules.Ads.Server.Core`, `.UseCases`, `.Infrastructure` | The other layers, copied into the Web build output |
| `ModularBlazor.Modules.Ads.Server.Client` | The typed API client, generated from `src/openapi/ads.json`. A hidden client module |
| `ModularBlazor.Modules.Ads.Server.Admin` | The admin pages (`/ads`), a client module that depends on the API client |

## 2. Install the server part

1. Zip the contents of `src/ModularBlazor.Modules.Ads.Server.Web/bin/Release/net10.0`. That folder holds every layer
   plus the module's private copies of Mediator and Ardalis.Result.
2. Sign in to the Blazor client as a platform admin and open **Host Modules** (`/host-modules`).
3. Upload the zip, then **activate** it.

On activation the routes are mapped under `/api/ads`, and the **tenant migrations run for each tenant**. How runtime
modules install and load is in [Runtime modules](/backend/runtime-modules/).

## 3. The database

Each tenant's data is in that tenant's database: in the schema `ads` on PostgreSQL and SQL Server, and as tables
prefixed `ads_` on MySQL and Oracle (for example `ads_policies`). The module ships one migration set per database
engine: **PostgreSQL, SQL Server, MySQL and Oracle**. The platform picks the set of the tenant's server (see
[Tenancy and tenant data](/backend/tenancy-data/)).

| Table | Holds |
| --- | --- |
| `policies` | The tenant's settings document (the current version) |
| `policy_versions` | Every saved version, written once: who, when, an optional comment. This is the audit log |
| `ads_off_posts` | Posts shown without ads, with a reason |
| `gam_sync_runs` | Every floor sync, dry run or real |
| `bid_stats` | Header-bidding results per day, tier, bidder, slot type, size, outcome and CPM bucket (G2) |

| Migration | Adds |
| --- | --- |
| `InitialAds` | Settings, versions, posts without ads, GAM sync runs (G1) |
| `BidStats` | The bid statistics (G2) |
| `BidStatReasons` | Loss reason and deal id on the bid statistics (**added in G2.5**) |

After a model change, the module's developers add a migration for **every** engine with the platform's
`src/WebApi/scripts/Add-Migration.ps1` (see the module's README).

## 4. Install the client parts

On **Client Modules** (`/client-modules`), upload the two assemblies, **the API client first**:

1. `ModularBlazor.Modules.Ads.Server.Client.dll` (hidden; other client modules may depend on it);
2. `ModularBlazor.Modules.Ads.Server.Admin.dll` (the admin pages).

The admin module adds one main-menu entry, **Ads** (a megaphone icon), with tabs for every page. See
[Admin pages](/ads-server/admin-guide/).

## 5. Host secrets

Two settings are **host secrets**. Set them in the host's configuration, never in the admin pages and never in the
module catalog:

| Setting | Needed for | Without it |
| --- | --- | --- |
| `Modules__Settings__ads__Ads__Gam__ServiceAccountJson` | The floor sync to GAM: the JSON of a Google Cloud service account key | The sync answers 503 and the GAM sync tab says what is missing |
| `Modules__Settings__ads__Ads__Pbs__Token` | Prebid Server's stored-request fetcher (`/api/ads/internal/pbs/stored`) | That endpoint is off (404) |

`Modules:Settings:{id}:{key}` overrides apply on that host instance only and are never written to `modules.json`. The
key and the access tokens are never logged or returned. How to create the service account is in
[Google Ad Manager](/ads-server/google-ad-manager/#sync-the-floors-to-gam).

## 6. Permissions

| Permission | Lets a user |
| --- | --- |
| `ads.settings` | Read and save the settings (GAM, AdSense, consent, slots, sections, tiers, floors, ads.txt, header bidding, bidders, deals), see their history, see the line-item plan, and run the GAM sync |
| `ads.posts` | Manage the list of posts shown without ads |
| `ads.reports` | See the header-bidding measurement |
| `ads.place` | Place ad slots in post designs |
| `ads.campaigns` | Manage house advertisers, campaigns and creatives, and read their reports ([House campaigns](/ads-server/house-campaigns/)) |
| `ads.approve` | Approve or reject creatives |

The admin pages are open to every signed-in user; the API decides, and the pages show its answer. Grant the
permissions to roles in the tenant (for example ads managers get `ads.settings` and `ads.reports`, editors get
`ads.posts`). The public routes (`/api/ads/public/…`) need no permission.

## 7. Get the tenant ready

Until the first save, a tenant reads the **starter settings** (version 0):

- ads **off**;
- three slot types: `top-banner`, `in-article`, `mobile-anchor`;
- one section rule, `*`, showing all three, with an in-article slot every 4 paragraphs, at most 3;
- the eight country tiers, with **Rest of world** as the default tier;
- one low protective floor per tier: 0.05 USD, display, any size and device ("measure first");
- house campaigns always win in Egypt ([house campaigns](/ads-server/house-campaigns/)).

A tenant shows ads only when all of these are true:

| Check | Where |
| --- | --- |
| Module.Site serves the tenant's host names | Tenants page (Hosts) and the gateway; see [Site](/modules/site/) |
| `Site:Ads:Enabled` is not `false` on the host | Host configuration (default `true`) |
| **Show ads on the public sites** is on, with a **GAM network code** | Ads → Settings |
| The post's section has slot types and is not **No ads** | Ads → Sections |
| The post is not on **Posts without ads** | Ads → Posts without ads |
| The reader's consent tool has answered | The reader's browser; see [Privacy and consent](/ads-server/privacy-and-consent/) |

Continue with [Google Ad Manager (G1)](/ads-server/google-ad-manager/) to connect the network and turn ads on.

## Developing the module

For work on the module itself, the repository has a playground (an Aspire AppHost) that loads the module from its build
output and reloads it on save. See [Local lab](/ads-server/local-lab/).
