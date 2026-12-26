---
title: Real Estate RESO Web API
description: "The read-only RESO Web API (OData v4) subset under /api/realestate/reso: resources, query options, limits, batch and partner sign-in."
sidebar:
  label: RESO Web API
  order: 6
---

A **read-only subset** of the RESO Web API (OData v4) lets a portal or another system pull the listings on the market with
the Data Dictionary's names. It is **aligned with** RESO (Data Dictionary 2.1 for the listed fields), **not certified**, and
was **not tried against RESO's test tools or a real partner**. Member, Office and OpenHouse queries were run only against
substituted repositories.

| Address (under `/api/realestate/reso`) | What |
| --- | --- |
| `/` and `/$metadata` | service document and CSDL (`Property` with key `ListingKey`, and `Media`) |
| `/Property` and `/Property('{ListingKey}')` | listings on the market; page size 100 by default (with `@odata.nextLink`), 200 at most; 404 for a draft, sold or unknown one |
| `/Lookup` | fixed enumerations (`StandardStatus`, `X_Purpose`, `LivingAreaUnits`, `MediaCategory`); only `$filter=LookupName eq '...'`, `$top`, `$skip`, `$count` |
| `/Member`, `/Office` (and `Member('key')`, `Office('key')`) | only agents who agreed to be listed, with name and agency; `$top`, `$skip`, `$count` only |
| `/OpenHouse` (and by key) | open houses not yet over, of listings on the market; times in UTC |
| `POST /$batch` | up to 10 GET requests in the OData JSON batch format |

**Property fields:** `ListingKey`, `StandardStatus` (Active, Coming Soon), `ListPrice`, `OriginalListPrice`, `PropertyType`,
`PropertySubType`, `BedroomsTotal`, `BathroomsTotalInteger`, `LivingArea` (+ `LivingAreaUnits` = Square Meters), `YearBuilt`,
`Furnished`, `Country`, `StateOrProvince`, `City`, `UnparsedAddress`, `Latitude`, `Longitude`, `PublicRemarks`, `OnMarketDate`,
`ModificationTimestamp`, plus the module's own `X_Purpose` and `X_Currency`, and `ListAgentKey` and `ListOfficeKey`, filled
only while that agent is listed. Owner, agent contact data, leads, price history and units are not reachable.

## Query options

- `$filter` with `eq ne gt ge lt le`, `and or not`, parentheses, `contains startswith endswith` and `null`; at most 2000
  characters, 200 tokens and 20 deep. It is parsed into an expression over the listed fields with the caller's values as
  database parameters.
- `$orderby` (up to 5 parts, ending with the id so a page never repeats a row), `$select` (the key is always there), `$top`
  (0 to 200), `$skip` (up to 100000), `$count=true`, `$expand=Media` (photos, floor plans, brochures and tours with the public
  address only).
- Anything else (an unknown field, `$search`, `$apply`, an unlisted function, a bad value) is a 400 with an OData error body.
- `ListAgentKey` and `ListOfficeKey` can be filtered with `eq` or `ne` and a quoted key (at most 5 per filter). A key nobody
  listed matches no listing.
- Replication works with `$filter=ModificationTimestamp gt ...&$orderby=ModificationTimestamp` on SQL Server, PostgreSQL and
  Oracle. SQLite cannot order by a date with an offset, so it is not usable for that (only the tests run on SQLite).
- Batch: only GET, only urls relative to the service root, no batch in a batch, a 64 KB body at most, each request counts
  against the allowance. The multipart batch format is not supported.

`MemberKey` is a key of its own, never the user id. `OfficeKey` is the Organization unit's id (32 digits). Phone, email and
everything else about a person is not in the feed. A count with `$filter` on very large tenants has not been timed.

## Rate limit and partner sign-in

Each client address may make `RealEstate:ResoRequestsPerMinute` requests a minute (default 120, 0 turns it off); over it the
answer is 429 with `Retry-After`. The window is a fixed minute held in the process, so with several instances each counts
alone, and behind a gateway the host must read the forwarded client address.

The feed is anonymous by default. A tenant that wants to know who reads it sets `RealEstate:ResoRequireSignIn` to `true`.
Every RESO route then needs a signed-in caller holding `realestate.reso`: anonymous gets 401 with `WWW-Authenticate: Bearer`,
a caller without the right 403, and the allowance is counted per caller. To let a partner in:

1. Register a service client for the partner in the identity service with its own secret, handed over privately and never
   stored in a repository or a module setting.
2. Grant that client id `realestate.reso` tenant-wide (`POST /api/identity/grants`, `userId` = client id).
3. The partner asks the token endpoint for a token (`grant_type=client_credentials`, scope `api`) and sends it as a Bearer
   token. A client-credentials token has no tenant claim, so the partner names the tenant with `X-Tenant` or the tenant's host.

Revoking the grant ends access quickly (rights are cached briefly). This path was tested with real signed tokens through
the same set-up, with a stand-in rights check; it has **not** been run on a live host with the real identity service.
