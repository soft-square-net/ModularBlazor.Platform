---
title: Media
description: The Media runtime module makes Storage files findable. It keeps descriptions, alt text, captions, credits and keywords per file, in Arabic and English, and searches them. Each file's access follows Storage.
---

> **Status: implemented** in the repository
> [`ModularBlazor.Module.Media`](https://github.com/soft-square-net/ModularBlazor.Module.Media) (`main`): M1, the Media
> page, search in the explorer and `pick-asset` (M2), Suggest with AI (M3), file rights (MD1b) and takedown (MD3b). The
> repository's README, `docs/rights.md` and `docs/takedown.md` describe the newer parts ([Roadmap](#roadmap)).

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

Media fills these Storage explorer contribution points. It also adds **Search descriptions and keywords** above the
explorer (`storage:search`), and registers **Describe** as a file handler for any file (several at once), for users
with `media.access`.

- **`storage:file-action`:** the dialog `Module.Media/describe` appears as **Describe…** on selected files.
  - With one file, it edits the texts (Arabic and English tabs; alt text for images and videos) and the keywords.
    Keywords are picked in `Module.Keywords/pick-concepts`, which can also create a concept.
  - With several files, it adds keywords to all of them and removes the ones marked.
  - It is read-only for a file the user may not change.
- **`storage:after-upload`:** after an upload, the explorer offers "N files uploaded. Describe… / Not now". Uploading is
  never blocked.
- **`file-details` lookup:** the details pane shows the description, alt text, caption, credit and keywords, in the
  user's language (falling back to the other one).

## The Media page and picker

The **Media** page (`/media`) searches with filters, including rights state and licence, and shows thumbnails. A file
without a picture (document, video, sound, other) shows an icon for its kind and its extension. The same cards are used
by `Module.Media/pick-asset`, which provides `picker:asset` and takes the same parameters as Storage's `pick-files`;
its **Browse folders…** opens [Storage's picker](/modules/storage/#pickers-for-other-modules).

On the Media page the file sheet and its scrim sit under MudTail's windows and dialogs, so Rights, Withdraw and the keyword picker are no longer covered. **Describe** opens there as a movable window (drag, resize, minimise, maximise; Escape closes it), while the Files explorer and the post editor still get the modal dialog. A second click does not open the same file twice. Checked in the Arabic demo in Arabic and English and the dark theme; not checked: the light theme, Withdraw, the second-click guard.

## Events

- **Published:** `media.item-described.v1` (file id, version, changed fields), after each change.
- **Subscribed:** Storage's `storage.item-deleted.v1`, `storage.item-restored.v1`, `storage.item-purged.v1` and
  `storage.file-versioned.v1`. A deleted file is hidden from search, and a restored one comes back. A purged one is
  removed with its history. A new version updates the file facts (name, type, size).

## Roadmap

| Phase | What |
| --- | --- |
| M1 (done) | Media items, the Describe dialog, bulk keywords, details rows, history, search API, events |
| M2 (done) | Search and filters in the explorer and a Media page; `Module.Media/pick-asset`. Feeding Module.Search waits for that module |
| M3 (done) | AI suggestions for texts and keywords; the user applies them, and nothing is saved on its own |
| MD1b, MD3b (done) | Rights per file (`media.rights`); withdrawal and expiry warnings (`media.takedown`) |
| M4 | Content and ContentDesigner: pick-asset offers the post's keywords; media gives defaults a block may override |
