---
title: Real Estate permissions, roles and scopes
description: "The Real Estate module's ten permissions, how unit grants and ownership narrow them, and the routes each one guards."
sidebar:
  label: Permissions, roles and scopes
  order: 2
---

Admins grant these per tenant. A grant can be tenant-wide or on an Organization unit (it then covers that unit and the units
below it).

| Permission | Allows |
| --- | --- |
| `realestate.read` | Read and search listings and locations; the listing lookup; subscribe to the live topic |
| `realestate.write` | Create, edit and delete listings (drafts only), media, open houses, locations; change status except publishing; submit for review and withdraw; the agent's own public profile |
| `realestate.publish` | Make a listing Active or Coming Soon, feature or sponsor it, file it in a unit, run the lifecycle job by hand |
| `realestate.leads` | Read, follow up, export and delete visitors' enquiries (personal data) |
| `realestate.leads.assign` | Hand an enquiry to another user, or take it back. Taking an unassigned lead needs only `realestate.leads` |
| `realestate.import` | See the import sources and how their last runs went (no secrets, no listing data) |
| `realestate.portal` | Manage the portal's agencies, its agreements and possible duplicates |
| `realestate.reso` | Read the RESO feed when `RealEstate:ResoRequireSignIn` is on; for a partner's service client |
| `realestate.listing.review` | Decide a listing's review (approve, return, reject); grant it on the agency's unit |
| `realestate.workflow.command` | The real estate workflow identity only: confirm listing events and send workflow commands (blocked while acting as someone else) |

## How a grant is checked on one listing

The endpoint only asks that the caller holds the permission somewhere. The use case then checks it for the listing:

- a **tenant-wide** grant covers every listing;
- a grant on a **unit** covers the listings of that unit and below, through the scopes `unit:{id}` the listing carries;
- whoever holds the permission at all may use it on **their own** listings (`ListAgentKey`).

A listing the caller may not read is "not found" (404). Filing a listing in a unit needs `realestate.publish` on the listing
and on the unit. Imported listings (`Origin = Imported`) cannot be edited, moved or featured by anyone but the importer.

## Leads

A lead keeps the unit path of its listing. A tenant-wide `realestate.leads` sees every lead, a unit grant sees that unit's
and below, and a lead is its **owner's** without a grant (its assignee, or while unassigned the listing's agent). An owner reads
and follows up their lead but cannot erase, bulk-export, assign or forward it by ownership alone. A lead the caller may not
see is 404, one they may see but not change is 403. `GET /leads/mine` needs only a signed-in user. Before updating a host,
check who holds `realestate.leads`: people without it now see only their own leads.

## Routes

| Route under `/api/realestate` | Needs |
| --- | --- |
| `GET /listings`, `/listings/{id}`, `/listings/{id}/open-houses`, `GET /locations` | `realestate.read` |
| `POST`, `PUT`, `DELETE /listings...` (create, edit, media, status, review submit and withdraw, open houses), `/locations` writes, `/agent-profile` | `realestate.write` |
| `POST /listings/{id}/publish`, `PUT`, `DELETE /listings/{id}/featured`, `PUT /listings/{id}/unit`, `POST /listings/lifecycle/run` | `realestate.publish` |
| `/leads` (list, export, get, update, forward, delete, purge, take) | `realestate.leads` |
| `POST /leads/{id}/assign` | `realestate.leads.assign` |
| `GET /leads/mine` | signed-in user |
| `GET /import/sources` | `realestate.import` |
| `/portal/...` | `realestate.portal` |
| `/reso/...` | anonymous, or `realestate.reso` when sign-in is required |
| `/public/...` | anonymous; tenant from the host name or `X-Tenant` |
| `/workflow/listings/...` | `realestate.workflow.command` (hidden from the OpenAPI document) |
| `GET /api/realestate/lookups/listings` (served by the host) | `realestate.read` tenant-wide |

The module declares no roles. In the playground, `acme-admin@modular.local` gets `realestate.*` and `editor@modular.local`
gets `realestate.read` (Development only).
