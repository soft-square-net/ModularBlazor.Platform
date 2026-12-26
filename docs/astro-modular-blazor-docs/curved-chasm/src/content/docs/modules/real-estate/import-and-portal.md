---
title: Real Estate import and multi-agency portal
description: "Reading another system's RESO feed into read-only listings, and running a portal that shows many agencies: registry, attribution, lead forwarding, duplicates and picture copies."
sidebar:
  label: Import and portal
  order: 7
---

Neither the importer nor the portal has been run against a real MLS, a real agency, a real Storage module or a real database
other than the tests' (the Possible duplicates page and the migrations on MySql and Oracle were not checked either). The
republishing agreements and the consent text for forwarded leads are **drafts for counsel**, not legal advice.

## RESO importer

The module can read listings from another system's RESO Web API (another tenant of this platform, or an MLS) and keep them as
**read-only** listings (`Origin = Imported`). Sources are set in the **host's configuration**, never on a page and never in
the repository:

```json
"RealEstate": { "Import": { "Sources": { "nile-mls": {
  "Enabled": true,
  "BaseUrl": "https://mls.example.com/reso",
  "TokenUrl": "https://id.example.com/connect/token",
  "ClientId": "...", "ClientSecret": "...", "Scope": "reso",
  "Tenant": "portal",
  "ListAgentUserId": "<id of the tenant's import service user>",
  "DefaultCurrency": "EGP", "IntervalHours": 6
} } } }
```

Use placeholders in committed files; real values belong in the host's environment or secret store.

| Setting | Meaning |
| --- | --- |
| `Enabled` | false until set; nothing is read otherwise |
| `BaseUrl`, `TokenUrl`, `ClientId`, `ClientSecret`, `Scope` | https only, no query; client credentials (empty for an open feed) |
| `RemoteTenant` | sent as `X-Tenant`, for a source that is another instance of this platform |
| `Tenant` | the tenant that gets the listings |
| `ListAgentUserId` | the tenant's import service user, created by hand |
| `DefaultCurrency` | default `EGP` |
| `IntervalHours` | 1 to 168, default 6 |
| `AllowPrivateAddresses` | default false |

- A run asks for `ModificationTimestamp ge <watermark>`, follows `@odata.nextLink` (same host only), matches records by
  `ListingKey` and writes only when the mapped content changed. Limits: https, no redirects, public addresses, 30 s a request,
  5 MB an answer, 50 pages and 10,000 records a run. A record it cannot take is skipped with a reason.
- **Pictures are references** (`$expand=Media`; https addresses only; at most 40 photos and 5 of each other kind).
- **Taking down.** Once a week a clean run does a full pass over all `ListingKey`s; a listing the source no longer serves goes
  to Expired (never deleted) and comes back if the source serves it again. An incomplete pass takes nothing down.
- One run at a time per source (a lock row of 30 minutes), and back-off after a failure (1 h, 2 h, 4 h, up to 24 h).
- Imported listings refuse API edits with 409 and publish `listing-changed` and `listing-status-changed` events.
- The job looks at the sources every 10 minutes.
- **Import sources** (`/realestate/import`, `GET /import/sources`, `realestate.import`, read only) shows each source's host name,
  state, last run (created, updated, skipped, taken down), up to 20 skip reasons, last error, watermark, failures and
  back-off, and how many listings it owns. It never shows the address path, client id, secret or listing data.

## Portal: the agency registry

A **portal** is a tenant that shows the listings of many agencies, each serving its own RESO Web API. The page
`/realestate/portal` (`realestate.portal`) adds, changes, **tests**, switches on and off, deletes and restores an agency.

- An agency has a short name (its slug, never changed), Arabic and English names, a public business phone and website (business
  data only), its RESO address, sign-in address, client id and **client secret**, the user the imported listings belong to,
  a default currency and a read interval (15 minutes to 7 days, default 60). Listings carry the source name `agency:<slug>`.
  At most 500 agencies per portal.
- **Allowed hosts.** `RealEstate:Import:AllowedHosts` lists host names (`feed.agency.example`, or `*.agency.example` for any
  subdomain but not the bare domain). **Empty means no registry agency can be read.** The address and sign-in address must be
  on the list when saved and at every read; a registry agency can never set `AllowPrivateAddresses`.
- **The secret** is protected with the platform's `ISecretProtector` for this tenant and agency (Platform
  `1.0.0-preview.33` or later), never returned (the API says only that a secret is saved), kept when the field is empty on save.
- **Test connection** signs in, reads the first page and maps its first record without writing, and says in words what is wrong.
- **Switching on** needs the **republishing agreement** accepted (`GET /portal/agreement?language=`; who, when and which
  text version are stored) and restarts the agency from the beginning. **Switching off** stops reading and takes its listings
  down at once (Expired): the first 200 in the request, the rest by the job within about 10 minutes.
- How an agency is reached changes only while it is switched off (409 otherwise). **Delete** needs it off; it keeps its short
  name reserved, and **Restore** brings it back switched off.

To set a portal up: grant `realestate.portal` to the staff, set `AllowedHosts`, create the import service user, and on each
agency's side turn on `ResoRequireSignIn` and create a partner client for the portal.

## Attribution and agency pages

A listing from a registry agency shows "Listed by *Agency*" (linked to the agency's page) with the agency's public phone and
https website, and `offers.seller` in the JSON-LD. The agency pages are `/{lang}/properties/agencies` and `/agencies/{slug}`,
and `?agency={slug}` narrows the search. An agency that is off or deleted has no page. The staff list can be narrowed with
`GET /listings?source=agency:<slug>`.

## Lead forwarding

An enquiry about an agency's listing uses a two-party consent text, then `LeadForwardJob` (first run 90 s after start, then every
minute per tenant, at most 50 leads a pass) posts it to the agency's anonymous `POST .../public/leads` (https, allowed hosts,
public addresses, no redirects, 20 s, `X-Tenant` of the agency's remote tenant, no token). On acceptance the portal **erases** the
visitor's name, phone, email, message and note and keeps the consent text, time, listing and status.

Retries after 1 min, 5 min, 30 min, 2 h, 6 h, 12 h and 24 h for 408, 429, 5xx and network errors; after 8 attempts, or at once
for 404, 400, 422, 401, 403, a redirect, a switched-off or deleted agency, a host not allowed or an unknown listing key, the
lead is **Not delivered** with the reason and **keeps its contact details**, so staff can answer the visitor. **Try again** is
`POST /leads/{id}/forward?version=`. There is no idempotency key: if the agency stored a lead but its answer was lost, the
retry makes a second lead there, and two portal instances on one database could send the same lead twice.

## Possible duplicates

`/realestate/portal/duplicates` (`GET /portal/duplicates`) lists listings of **different agencies** that are on the market with
the same purpose, property type, city (without case) and currency, a living area within 3%, a price within 5%, and, when both
have coordinates, within 100 m. It is a guess: nothing is merged or hidden by finding a group. Staff may hide one on this portal
with a note of at most 200 characters (`POST /portal/listings/{id}/hidden`) or show it again. A hidden listing is off the
public page, feeds, widget and RESO endpoint, and the importer never changes the flag. Groups are computed when asked, over at
most 5000 listings. The thresholds were not tuned on real Egyptian listings.

## Picture copies

By default the portal hotlinks an agency's photos. Per agency, while it is switched off, **Copy the pictures** keeps the portal's
own copy; it needs a second agreement (`GET /portal/agreement/copies?language=`) and the host's `IFileIngest` (Platform
`preview.46` or later, with the Storage module; without it the portal keeps hotlinking). The pass downloads each photo of a live
listing (https, public addresses, at most 3 redirects, no cookies), checks that the bytes are JPEG, PNG, WebP or AVIF, hands
it to Storage and points the listing at the copy; identical photos share one file. Limits under `RealEstate:Import:Pictures`:
`MaxFileBytes` 10 MB, `PassBudgetBytes` 200 MB, `ListingsPerPass` 25, `FetchTimeoutSeconds` 20. A photo that cannot be copied stays a
hotlink, and after 3 failed tries it is left alone. Stopping, switching off, deleting or a listing leaving the feed brings the
addresses back and deletes unused files. Files go to the public folder `Imported files / realestate / agencies / <slug>`. Not
done: resizing, floor plans, brochures and tours.
