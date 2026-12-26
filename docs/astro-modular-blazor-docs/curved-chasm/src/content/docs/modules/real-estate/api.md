---
title: Real Estate API
description: "The Real Estate module's routes under /api/realestate, grouped by resource, with the permission each needs."
sidebar:
  label: API
  order: 9
---

All routes are under `/api/realestate`. Except `/public` and `/reso`, every call needs a signed-in caller in a tenant
(`X-Tenant` header or the token's tenant). The OpenAPI document is `src/openapi/realestate.json` in the repository, and the API
is browsable at `/scalar` on the playground. Every change sends the `version` read; a stale one is 409. Permissions are
explained in [Permissions](/modules/real-estate/permissions/).

## Listings

| Route | Permission | Notes |
| --- | --- | --- |
| `GET /listings?page=&pageSize=&status=&purpose=&city=&propertyType=&minPrice=&maxPrice=&minBedrooms=&text=` | read | one page, newest first, with the total; also `locationId` and `source=agency:<slug>` |
| `GET /listings/{id}` | read | with price history, media and the statuses it can move to |
| `POST /listings` | write | a draft, 201 |
| `PUT /listings/{id}` `{ version, details }` | write | 409 if changed since `version`; imported listings are refused |
| `PUT /listings/{id}/media` | write | replaces the media |
| `POST /listings/{id}/status` `{ version, to, closePrice, holdUntil }` | write | 403 for Active or Coming Soon |
| `POST /listings/{id}/publish` `{ version, comingSoon }` | publish | the same command, allowed to publish |
| `POST /listings/{id}/review/submit`, `/review/withdraw` | write | review workflow |
| `PUT`, `DELETE /listings/{id}/featured` | publish | promotion |
| `PUT /listings/{id}/unit` | publish | file in an Organization unit |
| `GET`, `POST /listings/{id}/open-houses`, `DELETE .../open-houses/{openHouseId}` | read, write | |
| `POST /listings/lifecycle/run` | publish | up to 500 listings |
| `DELETE /listings/{id}?version=` | write | drafts only, 204 |

## Locations and agents

`GET`, `POST /locations`, `PUT`, `DELETE /locations/{id}`, `POST /locations/seed-egypt` (read for the list, write for the
rest). `GET /agent-profile`, `GET /agent-profile/consent?language=`, `PUT /agent-profile` `{ officeUnitId, consent, language }`
and `DELETE /agent-profile` need write.

## Leads

`GET /leads`, `GET /leads/export`, `GET /leads/mine`, `GET`, `PUT`, `DELETE /leads/{id}`, `POST /leads/{id}/assign`,
`/take`, `/forward`, `POST /leads/purge`. See [Leads](/modules/real-estate/leads/).

## Import and portal

`GET /import/sources`. Under `/portal`: `GET`, `POST /agencies`, `GET`, `PUT`, `DELETE /agencies/{id}`,
`POST /agencies/{id}/enabled`, `/copy-pictures`, `/test`, `/restore`, `GET /agreement`, `GET /agreement/copies`,
`GET /duplicates`, `POST /listings/{id}/hidden`. See [Import and portal](/modules/real-estate/import-and-portal/).

## Public and feeds

`GET`, `POST /public/pages`, `GET /public/listings`, `/public/listings/{id}`, `/public/listings/{id}/card`,
`/public/widgets/{type}`, `GET /public/lead-consent`, `POST /public/leads`. See
[Public site, feeds and block](/modules/real-estate/public-site/). `GET /lookups/listings` is served by the host.

## RESO Web API

`/reso`, `/reso/$metadata`, `/Property`, `/Lookup`, `/Member`, `/Office`, `/OpenHouse`, `POST /reso/$batch`. See
[RESO Web API](/modules/real-estate/reso-api/).

## Workflow

`POST /workflow/listings/{id}/{event}` and `.../{action}`, `.../approvers`, and the run-record route are for the workflow
engine only (`realestate.workflow.command`) and are left out of the OpenAPI document.

## Events

Published: `realestate.listing-changed.v1`, `realestate.listing-status-changed.v1`, `realestate.lead-received.v1`,
`realestate.lead-assigned.v1`. Subscribed: `realestate.listing-*.v1` (to push live updates on `realestate:listing:{id}`) and
`org.unit-moved.v1`.
