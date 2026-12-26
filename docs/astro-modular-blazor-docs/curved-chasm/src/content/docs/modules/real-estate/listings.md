---
title: Real Estate listings
description: "Listings, their lifecycle and price history, locations, media, open houses, units and agent rights, featured listings and the review workflow."
sidebar:
  label: Listings
  order: 3
---

A `Listing` is a property for sale or rent. The **Listings** page (`/realestate`) has a filtered list, a form for the
details, status buttons built from the listing's own next statuses, the price history, a **Photos and files** section and
the review panels. Rules that are broken throw a domain error and the API answers 409 (or a problem response for other
cases). Everything is in English and Arabic.

## Fields

Structured fields follow RESO Data Dictionary 2.1 where it has one (`ListPrice`, `OriginalListPrice`, `ClosePrice`,
`BedroomsTotal`, `BathroomsTotalInteger`, `LivingArea`, `YearBuilt`, `Furnished`, `Country`, `StateOrProvince`, `City`,
`UnparsedAddress`, `Latitude`, `Longitude`, `PublicRemarks`, `ListingKey`, `ListAgentKey`, `OnMarketDate`,
`ExpirationDate`, `ModificationTimestamp`). `Title`, `Purpose` (sale or rent), `Currency` and `Version` are the module's own.
`PostPublicId` can link a Content post; nothing creates one yet.

## Status lifecycle

`Draft` and `InReview` are the module's own. The others are the RESO `StandardStatus` values: `Coming Soon`, `Active`,
`Active Under Contract`, `Pending`, `Hold`, `Closed`, `Expired`, `Withdrawn`, `Canceled`.

- Going public (Active or Coming Soon) needs a price, a country and a city, and the `realestate.publish` permission.
- Closing needs the closing price. Closed and canceled listings are final. Only a draft can be deleted.
- A changed price is added to the price history.
- Only **Active** and **Coming Soon** listings are public.

**Lifecycle job.** `ListingLifecycleJob` runs for every active tenant about 2 minutes after start and then every
`RealEstate:LifecycleIntervalMinutes` (default 15, 0 switches it off). The same run is `POST /listings/lifecycle/run`
(up to 500 listings a call, `realestate.publish`).

- **Hold.** Moving an Active listing to Hold may carry `holdUntil` (at most 90 days ahead); the listing is Active again by
  itself on that date. No date: held until someone releases it.
- **Expiry.** An Active listing whose `expirationDate` passed becomes Expired and loses any promotion. It cannot go back on the
  market until the date is changed. The form has an "Expires on (UTC)" field.
- Job changes publish the same `realestate.listing-status-changed.v1` event as a manual change.

**Featured and sponsored.** `PUT /listings/{id}/featured` `{ version, until, sponsored }` (at most a year ahead, only for a
listing on the market) and `DELETE /listings/{id}/featured?version=`. A promoted listing is shown first in the public
search with a "Featured" badge. A paid one (`sponsored: true`) is always labelled "Sponsored". The promotion ends on its
date, when the listing leaves the market, or when it expires.

## Locations

A per-tenant tree of governorate, city and district, each with an Arabic and an English name and a unique code, on the page
`/realestate/locations`. A listing's `locationId` points at the most specific place it knows, and also filters the list
(exact match, not including places below it). `POST /locations/seed-egypt` adds Egypt's 27 governorates that are missing.
Cities and districts are entered by hand; none are shipped. A place with places under it or listings in it cannot be deleted.

## Media and map

`PUT /listings/{id}/media` replaces a listing's media with the version read and ordered items
`{ kind: Photo|FloorPlan|Brochure|Tour360, url, assetId?, caption? }`. Only the public address is kept (the file stays in
Storage; pick **public** files with the asset picker). An address is `https://...` or a site path starting with `/`;
`http:`, `javascript:`, `data:`, `//host`, quotes and spaces are refused. At most 40 photos and 5 of each other kind; the
first photo is the cover. A closed or canceled listing cannot change, and an imported one has its media from the importer.
In the form, a `.pdf` becomes a brochure, and latitude and longitude are editable with an "Open in OpenStreetMap" link.
There is no interactive map and no XR tab yet.

## Open houses

`GET`, `POST` and `DELETE /listings/{id}/open-houses`: dates and a remark of at most 300 characters. An event ends after it
starts, lasts at most 12 hours, is not in the past, is at most a year ahead, and a listing has at most 30 (delete old ones;
there is no edit and no purge job). Times are UTC in the API; the page uses the browser's time zone. The RESO `OpenHouse`
feed shows events not yet over of listings on the market, with nothing personal.

## Units and agent rights

`PUT /listings/{id}/unit` with `{ version, unitId, unitPath }` files a listing in an Organization unit (both null takes it
out; `realestate.publish` on the listing and the unit). The listing then carries scopes for the unit and its ancestors, so
a grant on a branch covers its teams. The module follows `org.unit-moved.v1` and rebases the stored paths (without bumping
the listing version, so an open form is not forced to reload). The form's unit picker reads Organization's
`GET /api/organization/local/units`; without Organization (or without the right to read it) the picker is hidden. See
[Permissions](/modules/real-estate/permissions/).

## Agents who agree to be listed

An agent (`realestate.write`) opens **My public profile** (`/realestate/agent`), sees the consent text in the page's
language, picks the agency (a unit they belong to, listed from Organization) and agrees. Only then do the name and agency
appear in the RESO `Member` and `Office` feeds and as `ListAgentKey` and `ListOfficeKey` on a property. "Stop being listed"
deletes the entry at once. Both are copied when the agent agrees; if the account is renamed the agent agrees again.
Not run in a browser.

## Review before publishing

A listing can be reviewed before it goes on the market, by a workflow in the domain `realestate`: Elsa decides the process
and the listing keeps its state.

- A draft has **Submit for review** (`POST /listings/{id}/review/submit`, `realestate.write`); while a run is live an
  **In review** panel offers **Withdraw from review**, and the manual status buttons are hidden. A returned or rejected
  listing shows the reason, who decided and when. The question itself is answered in the reviewer's **My work**.
- The default workflow `realestate-listing-review` (version 1, Arabic and English) asks the unit's reviewers **Approve and
  publish**, **Approve as Coming Soon** or **Not approved** (with a required reason: **Return to the agent** or **Reject**).
  Editing while a run waits ends that run and starts a new one, so the reviewer sees the new version.
- The engine's actions are `publish`, `schedule`, `return` and `reject`; the module refuses the listing's own agent, a stale
  `expectedVersion` and a listing no longer in review.
- A listing needs its unit to be submitted. Approvers are found from the listing's unit upward, never the agent.
- `RealEstate:ReviewRequired` (default off) makes review the only way to the market. Turn it on only after the set-up below.

**Set-up on a host** (nothing of this is in the repository): install the module (it needs the Organization module and a
Platform with the workflow-provider contracts; upgrade the host before the module); register the domain's service client
`workflow-realestate` and the catalog reader, with their secrets only in host configuration
(`Workflows:Domains:realestate:ClientId` and `:ClientSecret`, `Workflows:CatalogReader:...`); an operator sets
`Elsa:Providers:realestate = realestate` in the `elsa` module's settings; grant `workflow-realestate`
`realestate.workflow.command` and each agency's reviewers `realestate.listing.review` on the agency's unit; then switch on
`ReviewRequired`. If a run does not start, the usual causes are the provider not listed or the missing command grant.
The default workflow was run on the real engine with a faked module; it has not been run against the real module on a
live host with a person answering, and the screens were not looked at in a browser.
