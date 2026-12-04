---
title: Media
description: The Media runtime module makes Storage files findable. It keeps descriptions, alt text, captions, credits and keywords per file, in Arabic and English, and searches them. Each file's access follows Storage.
---

> **Status: phase M1 implemented** in the repository
> [`ModularBlazor.Module.Media`](https://github.com/soft-square-net/ModularBlazor.Module.Media) (`main`, `4d9cfca`).
> M1 is the Describe dialog, bulk keywords, details rows, history, the search API and events. Search in the explorer, a
> Media page and the `pick-asset` dialog come next ([Roadmap](#roadmap)).

**Media** makes [Storage](/modules/storage/) files findable. For each file it keeps a description, alt text, a caption
and a credit, in Arabic (the default) and English. Its keywords are always [Keywords](/modules/keyword/) concepts, never
free text. It searches over all of them, with Arabic letter folding and concept expansion.

Media does not store files. A media item is keyed by the **Storage file id** and holds only what Storage does not have.
Access follows Storage:

- `media.access` opens the module.
- Each file's access list in Storage decides the rest. Seeing a file's details needs **Read extended attributes**, and
  changing them needs **Write extended attributes**. Storage's Read and Write presets include both.

The module's id, route prefix and database schema are `media`. It follows the
[Clean Architecture layout](/backend/module-template-clean-architecture/). It needs Storage and Keywords installed and
active.

## The API

| Route (under `/api/media`) | Does |
| --- | --- |
| `POST /files` `{ ids }` | The media items of these files (a blank one for a file never described), with `canEdit`. Files the caller may not read are left out |
| `PUT /files/{fileId}` `{ version, texts, conceptIds }` | Replace the texts and keywords. Answers 403 without Write extended attributes, 400 for an unknown concept, 409 if the item changed since `version` |
| `POST /files/keywords` `{ fileIds, add, remove }` | Add and remove concepts on many files. Files that cannot be changed are skipped, with a reason |
| `GET /files/{fileId}/history` | Who changed which fields, and when |
| `GET /search?q=&conceptIds=&kinds=&from=&to=&uploadedBy=&folderId=` | Search. See below |

**Search.** A file matches when every folded word of `q` is in its texts or keyword names, **or** when one of its
keywords is a concept that matches the text (concept expansion through Keywords). Results can be filtered by concept,
kind, upload date, uploader and folder. Results the caller may not read in Storage are removed.

**Calls to other modules.** Media calls Storage (`POST /api/storage/items/batch`, for the caller's rights on each
file) and Keywords through the gateway, **as the caller**. When either does not answer, the call fails with 503.

**Settings:** `Media:MaxPageSize` (100), `Media:ApiBaseUrl` (the gateway) and `Media:MaxExpandedConcepts` (20).

**Limits per language:** description 2000 characters, alt text 250, caption 500, credit 200. A file has at most 50
keywords. Keyword names are copied from Keywords when they are set.

## In the Files explorer

Media fills three of Storage's explorer contribution points:

- **`storage:file-action`:** the dialog `Module.Media/describe` appears as **Describe…** on selected files.
  - With one file, it edits the texts (Arabic and English tabs; alt text for images and videos) and the keywords.
    Keywords are picked in `Module.Keywords/pick-concepts`, which can also create a concept.
  - With several files, it adds keywords to all of them and removes the ones marked.
  - It is read-only for a file the user may not change.
- **`storage:after-upload`:** after an upload, the explorer offers "N files uploaded. Describe… / Not now". Uploading is
  never blocked.
- **`file-details` lookup:** the details pane shows the description, alt text, caption, credit and keywords, in the
  user's language (falling back to the other one).

## Events

- **Published:** `media.item-described.v1` (file id, version, changed fields), after each change.
- **Subscribed:** Storage's `storage.item-deleted.v1`, `storage.item-restored.v1`, `storage.item-purged.v1` and
  `storage.file-versioned.v1`. A deleted file is hidden from search, and a restored one comes back. A purged one is
  removed with its history. A new version updates the file facts (name, type, size).

## Roadmap

| Phase | What |
| --- | --- |
| M1 (done) | Media items, the Describe dialog, bulk keywords, details rows, history, search API, events |
| M2 | Search and filters in the explorer and a Media page; `Module.Media/pick-asset`; feeding search |
| M3 | AI suggestions for keywords and descriptions; the user applies them, and nothing is saved on its own |
| M4 | Content and ContentDesigner: pick-asset offers the post's keywords; media gives defaults a block may override |
