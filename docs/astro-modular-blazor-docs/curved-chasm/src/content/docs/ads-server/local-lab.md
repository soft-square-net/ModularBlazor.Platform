---
title: Local lab
description: Run the Ads Server on one machine, from its own playground or inside the full site lab with our own Prebid Server and a fake bidder, and the Playwright checks that drive it.
sidebar:
  order: 11
---

There are two ways to run the Ads Server locally. Both are Aspire AppHosts that build the platform from a
`ModularBlazor.Platform` checkout next to the module.

| Lab | Use it to | Has |
| --- | --- | --- |
| **The module's playground** (`playground/` in the Ads Server repo) | Work on the module: admin pages, API, settings | PostgreSQL, identity, one WebApi and the Blazor client |
| **The site lab** (`samples/SeoFlow/playground` in `ModularBlazor.Samples`) | See ads on real public pages, header bidding end to end | Everything above, plus Content, Site and the site's gateway, Prebid Server and a fake bidder |

Both use the platform lab's ports (identity 5090, API 5080, client 5070), so **stop the platform lab and any other
playground first**.

## The module's playground

```
<workspace>/Platform               git clone https://github.com/soft-square-net/ModularBlazor.Platform Platform
<workspace>/Modules.Ads.Server     the Ads Server repo
```

(Another place: `--property:PlatformRoot=<path>/`.) From the Ads Server repo:

```powershell
dotnet run --project playground --launch-profile dev
```

| Profile | What it does |
| --- | --- |
| `dev` (default) | The WebApi loads the module straight from its build output (`Modules:Local`, `ClientModules:Local`, Development only), installed and active on start. Two watchers rebuild on save; the WebApi swaps the server build in without a restart and the open page reloads the client module in place (about 5 to 8 seconds) |
| `install` | The platform starts **without** the module, as in production. Upload `playground/out/ads.zip` on http://localhost:5070/host-modules and activate it, then the two dlls in `playground/out/client/` on http://localhost:5070/client-modules, the API client first |

To build in your IDE instead of the watchers: `dotnet run --project playground --launch-profile dev -- --Playground:Watch=false`.

In Development the platform seeds the tenants `acme` and `globex`. The playground grants, in `acme`:

| Account | Gets |
| --- | --- |
| `acme-admin@modular.local` | `ads.*` |
| `editor@modular.local` | `ads.posts` |

Their passwords are in the platform's `WebApi.Identity.Server/appsettings.Development.json`. Sign in on
http://localhost:5070 as `acme-admin@modular.local` and open **Ads**. The API is browsable at
http://localhost:5080/scalar. Data stays in the Docker volume `ads-playground-data` and in `playground/.data`; delete
both to start over.

## The site lab, with Prebid Server and a fake bidder

:::caution[Local wiring, not committed yet]
The Ads Server and Prebid Server options of the site lab, the fake bidder and the ads Playwright specs below exist in a
local Samples checkout (branch `e2e/g1-ads`) and are **not committed**. Ask for them, or recreate them from this page,
until they land in `ModularBlazor.Samples`.
:::

Build the Ads Server repo first (Debug). Then run the SeoFlow playground with:

| Option | Does |
| --- | --- |
| `Playground:Ads=<Ads Server checkout>` | Loads the module from `src/…Web/bin/Debug/net10.0` and its client parts; turns `Site:Ads:Enabled` on; grants `ads.*` to `acme-admin@modular.local` |
| `Playground:Pbs=true` | Also starts Prebid Server, the fake bidder and the stored-request gateway (needs `Playground:Ads`) |

```powershell
dotnet run --project samples/SeoFlow/playground --launch-profile dev -- --Playground:Ads=D:/src/Modules.Ads.Server --Playground:Pbs=true
```

The site itself answers on http://localhost:5085.

### Prebid Server and the fake bidder

| Part | Port | What it is |
| --- | --- | --- |
| `prebid-server` | 5100 | PBS-Go in a container (image `prebid-server:lab`) |
| fake bidder | 5102 | A stand-in SSP. PBS's `sovrn` adapter is pointed at it |
| `pbs-stored` | 5103 | A YARP route that forwards `/stored` to `/api/ads/internal/pbs/stored`, adding `X-Tenant: acme` and `X-Pbs-Token` |

- **No public PBS image exists.** Build one from the Prebid Server release source (v3.30.0) with the lean
  `pbs.lab.Dockerfile`: `docker build -f pbs.lab.Dockerfile -t prebid-server:lab .`, in `Playground:PbsSource` (by
  default `<workspace>/../_vendor`).
- The lab's PBS token is `lab-pbs-token`, set as the host secret `Modules:Settings:ads:Ads:Pbs:Token`.
- PBS settings used: `PBS_STORED_REQUESTS_HTTP_ENDPOINT` (the gateway), `PBS_ADAPTERS_SOVRN_ENDPOINT` (the fake
  bidder), `PBS_GDPR_DEFAULT_VALUE=0`. Prebid Cache is not started: display bids need no cache.
- In the Ads settings, add a server bidder with code `sovrn`, PBS address `http://localhost:5100`, and turn header
  bidding on.

**The fake bidder** answers PBS's OpenRTB 2.5 request with one banner bid per impression, in the impression's first
size. Its creative says it is fake. Control it while it runs:

| Call | Does |
| --- | --- |
| `GET /_control?cpm=1.2&delayMs=0&mode=bid` | Set the bid price, a delay, and `bid`, `nobid` or `error`. Answers the current setting |
| `GET /_requests` | The last request bodies PBS sent |

Use it to see a win, a timeout (`delayMs` above PBS's timeout), a no-bid, or a bid below the floor.

### The Playwright checks

In the Samples repo's `e2e/` folder (`npx playwright test`, with the lab running):

| Spec | Checks |
| --- | --- |
| `ads-lab.spec.ts` | G1: the Ads Server, Site's ad slots and the ads plugin together |
| `ads-template.spec.ts` | The default template's ad slots |
| `ads-mobile.spec.ts` | The mobile top banner |
| `ads-pbs-lab.spec.ts` | G2: floors per tier, the stored requests PBS fetches, a server-side auction against the fake bidder |
| `ads-pbs-admin.spec.ts` | G2: the header-bidding admin pages |
| `ads-pbs-browser.spec.ts` | G2: header bidding in the browser |
| `ads-pbs-failsafe.spec.ts` | G2: the failsafe when bids come late |
| `ads-h1-signals.spec.ts` | G2.5 H1: signals and loss reasons |

## The module's own tests

```powershell
dotnet test
```

| Project | Tests |
| --- | --- |
| `UnitTests` | Settings validation, the page config builder, ads.txt, the pricing planner, settings versions, the GAM sync against a fake GAM |
| `IntegrationTests` | The DbContext and mappings on SQLite; the GAM REST client against a fake Google (token, request shapes, paging, errors) |
| `Admin.Tests` | The admin pages with bUnit against a fake API, in English and Arabic; every text has an Arabic translation |

MudTail's ads plugin has its own tests (`src/ads/**/*.test.js`) and a demo page, **Components ▸ Plugins ▸ Ads**, on
Google's public GPT test network.
