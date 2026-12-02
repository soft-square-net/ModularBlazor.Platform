---
title: Keywords permissions, roles and scopes
description: The Keywords module's two permissions, who needs them (writers and editors tagging posts, taxonomy editors, the Readers exporter, the studio), and the routes that check them.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Keywords` `master` (`ec84708`): `KeywordsPermissions.cs`, `KeywordsModule.cs`,
`ConceptEndpoints.cs`; the Readers README and the playgrounds for who else needs it.
:::

Both permissions are checked at the endpoint, with no finer scope; grant them tenant-wide.

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `keywords.read` | Search and read concepts, match text against them, read their types and JSON-LD | **Writers and editors** who tag posts (the studio's keyword picker); the **Readers exporter** for keyword labels; other modules' users whose pages show concepts | `GET /concepts`, `/concepts/lookup`, `/concepts/types`, `/concepts/{id}`, `/concepts/{id}/jsonld`; `POST /concepts/match` |
| `keywords.manage` | Add, change, retire and restore concepts | **Taxonomy / SEO editors** who curate the shared vocabulary | `POST /concepts`, `PUT /concepts/{id}`, `POST /concepts/{id}/retire`, `/restore` |

## Roles and clients

Keywords seeds no roles and has no service client. Playgrounds give `keywords.read` to the dev editor account.

## Who needs it from another module

| Who | Needs | Why |
| --- | --- | --- |
| Readers exporter (`readers-exporter`) | `keywords.read` | keyword labels in the export; without it, no keywords |
| ContentDesigner, NewsRoom and Taxonomies users | `keywords.read` | concept pickers (the playgrounds grant it) |
| SEO | — | the keyword suggesters and links run inside SEO and Content's rendering (**to confirm** whether they call Keywords with a caller's token) |
