---
title: Real Estate public site, feeds and the listing block
description: "The public pages Module.Site shows, the feeds for Search, SEO and Widgets, the listing-card endpoint and the listing lookup for the Content Designer block."
sidebar:
  label: Public site, feeds and block
  order: 4
---

Everything here is anonymous and tenant-bound (tenant from the host name or the `X-Tenant` header), and shows **only listings
on the market** (Active or Coming Soon, and not hidden by a portal). A draft, sold, withdrawn or unknown listing is a 404, and
only public fields are returned: no owner, agent, lead, unit or price history.

## Pages on the site

`GET /api/realestate/public/pages?lang=&base=&path=&page=&query=` answers Module.Site's **module pages** contract. Enable it
in the Site host:

```json
"Site": { "ModulePages": { "realestate": { "Enabled": true, "Prefix": "properties", "Api": "api/realestate/public/pages",
  "Titles": { "ar": "العقارات", "en": "Properties" } } } }
```

| Address | Page |
| --- | --- |
| `/{lang}/properties[?filters][&page=]` | search by purpose, city, type, price from and to, bedrooms and text; 12 a page; featured listings first |
| `/{lang}/properties/{id}` | one listing, with `RealEstateListing` JSON-LD (including `image`, `geo`, `hasMap`), breadcrumbs, gallery, floor plan, brochure and 360 links, and an OpenStreetMap link |
| `/{lang}/properties/agencies` and `/agencies/{slug}` | the portal's agencies and one agency's listings (see [Import and portal](/modules/real-estate/import-and-portal/)) |
| `/{lang}/properties?agency={slug}` | search narrowed to one agency |

Filters are a plain GET form and accept Arabic-Indic digits; unreadable values are ignored. A filtered search is `noindex`.
Arabic pages show Arabic-Indic digits. Output is HTML-encoded and has no script.

**Enquiry form** (off by default): a listing page can show the form (name, phone, email, message, the unticked consent box and
a hidden honeypot). It needs **both** `RealEstate:LeadForm=true` here and `Site:ModulePages:realestate:AcceptForms=true` in
Module.Site (turn Site's on first, because Site refuses a page with a post form while it does not accept forms). Site posts
only the fields to `POST /public/pages`, never the reader's address or cookies. See [Leads](/modules/real-estate/leads/).

## Feeds for other modules

| Endpoint (under `/api/realestate/public`) | Answer |
| --- | --- |
| `GET /listings?page=&pageSize=&lang=` | up to 500 entries `{ id, key, title, summary, text, cover, modifiedAt }`, oldest first, and the total. Carries `listedBy` for an agency's listing |
| `GET /listings/{id}?lang=` | one entry; 404 when it is not on the market (a reader removes it from its index) |
| `GET /listings/{id}/card?lang=&base=&price=` | `{ id, title, html }`: the card for one listing, `price=false` leaves the price out, `no-store` |
| `GET /widgets/{type}?lang=&base=&limit=&purpose=&city=&propertyType=` | an HTML fragment of cards for Module.Widgets: type `featured` or `latest`; `limit` 1 to 12 (default 4); `purpose` is `sale` or `rent`; unknown type 404; no match an empty fragment |
| `GET /lead-consent?lang=&listing=` and `POST /leads` | the consent text and the enquiry form's target |

Module.Search, Module.Seo (sitemap) and Module.Widgets read these through the gateway; the module's own `realestate.listing-*`
events tell Search when to re-read an entry. Whether these readers have been pointed at the endpoints on a live host was not
checked here.

## The listing-card block

An editor adds a **Listing card** block to a post in the Content Designer and picks one property. The pieces are in three
repositories: the DynamicFields field type, the Content Designer renderer and tile, and this module. This module's part is:

- **The card endpoint** `GET /public/listings/{id}/card`. It answers **404 unless the listing is on the market**, not hidden
  by the portal and in the caller's tenant, so a page leaves the block out instead of showing a stale card. The markup is the
  same as the widget's cards, so a card looks the same in a sidebar and in a post. The title is a level-3 heading.
- **The lookup** `realestate.listings`, `GET /api/realestate/lookups/listings` (served by the host, needs `realestate.read`),
  which feeds the Dynamic Fields `Lookup` property used as the block's picker. Key is the listing id, text its title; it
  searches title and city and filters by purpose, type and city, newest first, and lists Active and Coming Soon listings
  not hidden by the portal. Resolving a stored key also answers a listing that left the market, with its title marked "(not
  on the market)" or "(غير معروض)"; a draft or one in review is never answered. Rows carry public fields only. A caller who
  holds `realestate.read` only on a unit (not tenant-wide) cannot use it.

The module's side (card endpoint and lookup) is on `main`. Whether the DynamicFields field and the Content Designer renderer
for the block are released was not checked, and the whole path was not tried in a browser; see the module's
`docs/t10-listing-card-block-plan.md`.
