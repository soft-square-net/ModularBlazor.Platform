---
title: Taxonomies permissions, roles and scopes
description: The Taxonomies module's two permissions, who needs them (editors picking terms, taxonomy editors, the Readers exporter), and the routes that check them.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Taxonomies` `master` (`31a71d7`): `TaxonomiesPermissions.cs`,
`TaxonomiesModule.cs`, `SchemeEndpoints.cs`; the Readers README for who else needs it.
:::

Both permissions are checked at the endpoint, with no finer scope; grant them tenant-wide.

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `taxonomies.read` | Read schemes and their terms, search terms, read their JSON-LD | **Writers and editors** who pick terms in the studio; the **Readers exporter** (section names from terms) | `GET /schemes`, `/schemes/{key}`, `/schemes/{key}/jsonld`, `GET /terms`, `/terms/lookup`, `/terms/{id}/jsonld` |
| `taxonomies.manage` | Create, change and delete schemes and their terms; move terms | **Taxonomy editors** (managing editor) | `POST /schemes`, `PUT/DELETE /schemes/{key}`, `POST /schemes/{key}/terms`, `PUT/DELETE /schemes/{key}/terms/{id}`, `POST .../terms/{id}/move` |

## Roles and clients

Taxonomies seeds no roles and has no service client. Its playground gives the dev accounts `taxonomies.read` and
`keywords.read`.

## Who needs it from another module

| Who | Needs | Why |
| --- | --- | --- |
| Readers exporter | `taxonomies.read` | section names from terms; without it, no section from a term |
| ContentDesigner users | `taxonomies.read` | term pickers in the studio |
