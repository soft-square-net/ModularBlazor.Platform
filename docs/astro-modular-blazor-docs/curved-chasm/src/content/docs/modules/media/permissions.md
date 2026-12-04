---
title: Media permissions, roles and scopes
description: The Media module's one permission, and how Storage's access lists decide who reads and changes each file's description and keywords.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Media` `main` (`4d9cfca`): the README's access rules and API.
:::

## The permission

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `media.access` | Use the module at all | **Everyone who describes or searches files**: photographers, editors, archivists | Every route under `/api/media` |

## Per file: Storage decides

`media.access` alone does not open a file. Media asks Storage, as the caller, for the caller's rights on each file:

| Storage right | Allows in Media |
| --- | --- |
| **Read extended attributes** | See the file's description, alt text, caption, credit, keywords and history; find it in search |
| **Write extended attributes** | Change them (`PUT /files/{fileId}`, `POST /files/keywords`) |

Storage's **Read** and **Write** presets include both. A `storage.admin` bypasses the access lists in Media as it
does in Storage.

## Who needs it from another module

| Who | Needs | Why |
| --- | --- | --- |
| Media users | `keywords.read` | Keyword names and concept search; `keywords.manage` to create a concept from the dialog |
| Media users | `storage.access` | Storage checks the caller's rights on each file |
