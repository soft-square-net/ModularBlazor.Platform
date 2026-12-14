---
title: Dynamic Fields permissions, roles and scopes
description: The four DynamicFields permissions (read, manage, displays, displays.draft), who needs them, which routes check them, and why so many other modules and service clients need dynamicfields.read.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.DynamicFields` `master` (`d35a8bf`): `DynamicFieldsPermissions.cs`,
`DynamicFieldsModule.cs`, `FieldEndpoints.cs`, `DisplayEndpoints.cs`, `CatalogEndpoints.cs`, `Validate.cs`,
`JsonLd.cs`, `Translations.cs`; the other modules' manifests and settings for who calls it.
:::

All four permissions are checked at the endpoint, with no finer scope: a grant anywhere in the tenant is enough, and
the usual grant is tenant-wide.

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `dynamicfields.read` | Read fields and their published versions, validate content against them, read displays, JSON-LD and translations | **Almost everyone who works on posts** (writers, sub-editors, desk, moderators), because Content, NewsRoom and ContentDesigner call DynamicFields **as the caller**. Also the **service clients** of Content (granted on activation), ContentDesigner, Readers and Elsa | `GET /fields`, `/fields/{key}`, `/fields/{key}/versions/{n}`, `/fields/{key}/displays...`; `POST /displays/resolve`; `POST /content/validate`, `/content/validate-node`, `/content/jsonld`, `/content/translations/check`, `/apply`; `GET /catalog/schema-org`, `/root-post-fields`, `/starter-fields` |
| `dynamicfields.manage` | Create, change, publish and delete fields; install the starter library and upgrade its body | **Managing editor / content admin**: defines post kinds and their forms | `POST /fields`, `PUT /fields/{key}/draft`, `POST /fields/{key}/publish`, `DELETE /fields/{key}`; `POST /catalog/starter-fields/install`, `/body-upgrade` |
| `dynamicfields.displays` | Edit, publish and delete the displays that show fields' content (no review step) | **Designers** who shape how blocks render; managing editor | `PUT /fields/{key}/displays/{display}/draft`, `POST .../publish`, `DELETE .../{display}`; and in `POST /displays/resolve`: asking for **draft** displays (the studio's preview of an unpublished display) needs it, otherwise 403 |
| `dynamicfields.displays.draft` | Create a new display as a **draft** (a field template saved from the designer); never change or publish one | Roles that arrange posts (`contentdesigner.arrange`). The module does not seed it | `POST /fields/{key}/displays` (`dynamicfields.displays` also allows it) |

The JSON Schema dialect (`GET /schemas/{edition}/{name}`) is anonymous.

## Roles

DynamicFields seeds no roles. In the newsroom setup, writers, sub-editors and desk editors hold `dynamicfields.read` as a
standing grant, and the managing editor holds `dynamicfields.manage`. Development playgrounds grant `dynamicfields.*`
to the tenant admin and `dynamicfields.read` to the editor account (`Access:DevGrants`).

## Who needs `dynamicfields.read` from another module

| Caller | Why | How it gets it |
| --- | --- | --- |
| Content's render client (`Content:Render:ServiceClientId`) | public renders read fields and displays | **granted on activation** by Content's manifest |
| Every user acting on posts in Content | Content validates as the caller; without it, 503 | standing grant |
| NewsRoom users (proposal form, post kinds) | NewsRoom reads DynamicFields with the caller's token | standing grant |
| ContentDesigner's service client | JSON-LD on public pages | granted by hand |
| `elsa-workflows` | Content's publish checks run as the caller | granted by hand ([Elsa](/modules/elsa/permissions/)) |
| Readers exporter (`readers-exporter`) | which fields are pictures, keywords and authors | granted by hand ([Readers](/modules/readers/permissions/)) |
