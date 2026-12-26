---
title: Legal entity
description: "The per-tenant legal entity record in Organization: who runs a tenant's news site in law, its fields, the responsible person and the signer, the API, permissions and the page."
sidebar:
  label: Legal entity
---

:::note[Source]
Read from `ModularBlazor.Module.Organization` `main`: `docs/en/legal-entity.md` and PRs #27, #28 and #29. The migrations ran on PostgreSQL in the Arabic demo; the SQL Server, MySQL and Oracle ones were generated but **not run**, and the page was not checked in a browser when it was written.
:::

A tenant's **legal entity** says who runs its news site in law: names, registration, address, domains, the person responsible and a contact mailbox. The Social module reads it to generate the tenant's privacy, terms and data-deletion pages and to decide whether its **Connect** buttons may be used. There is **one record per tenant seed**. A tenant that never filled it in has an empty record (version 0) and keeps working.

## Fields

| Field | Rule |
| --- | --- |
| `legalNameAr`, `legalNameEn`, `displayNameAr`, `displayNameEn` | At most 200 characters each; one legal name and one display name are needed to be complete |
| `registrationNumber`, `taxId` | At most 100 characters; the tax id is optional even for a complete record |
| `countryCode` | ISO 3166-1 alpha-2, stored in upper case |
| `address` | At most 500 characters |
| `domains` | Up to 20 host names (`{ domain, isPrimary }`), lower case, no scheme, port or path; at most one primary, and none flagged makes the first primary |
| `responsibleUnitId`, `responsiblePersonId` | The unit whose head is responsible (empty: the organization's root unit), or a person picked instead of the head |
| `signerUnitId` | The unit whose head signs the platform apps' developer terms (Meta, Google); empty finds the organization's Development unit |
| `contactEmail`, `contactPhone` | One shared role mailbox, at most 254 characters; an optional `+` and 5 to 15 digits |
| `privacyPolicyUrl`, `termsUrl`, `dataDeletionUrl` | Absolute `https://` addresses, optional |

A blank text clears the field, and a save with a wrong value is refused whole (400 naming the field). A save carries the `version` read and answers 409 if it changed since. Every change is audited (who, when, old and new values) in the same database save.

**The responsible person** is the head of the chosen unit (position `head`, else `manager`, else `unit-admin`), or the person picked. The record keeps the name resolved **at the last save**, and tenants' replicas show that, so save the record again after the head changes.

**The signer** is worked out the same way. With no `signerUnitId` the Development unit is found by its category, tag or type `development`, then by a name "Development" or "تطوير"; `signer.unitRule` says which rule found it (`chosen`, `category` or `name`). The signer stays optional in `Missing`; `LegalEntityCompleteness.MissingForPlatformApps` adds it for tenants that own platform apps.

## API and permissions

Under `/api/organization`: `GET` and `PUT /orgs/{orgId}/seeds/{seedId}/legal-entity`, `GET .../legal-entity/audit?take=`, and `GET /local/legal-entity` (any signed-in caller of the tenant, read from its replica; 404 when the tenant was not made from an organization's seed). Each save publishes `org.legal-entity-changed.v1`. The permissions are `org.legal-entity.read` and `org.legal-entity.manage` on the tenant's root unit (see [permissions](/modules/organization/permissions/)). The contract package `soft.square.net.Organization.Contracts` has `LegalEntityDto`, `ILegalEntityReader` with `HttpLegalEntityReader`, and `LegalEntityCompleteness`.

## The page

**Organization, Legal entity** (`/organization/legal-entity`): pick the tenant, fill the form (Arabic and English), see what is missing, save, and open the history. Without the manage permission the form is read-only. A tenant's own admin cannot list the organization's seeds, so the page opens the seed named by the tenant's replica.

Migrations `LegalEntity` exist for the central and replica databases on all four engines. An earlier version of the migrations failed on a real PostgreSQL ("column already exists") and was replaced by one clean migration before any release.
