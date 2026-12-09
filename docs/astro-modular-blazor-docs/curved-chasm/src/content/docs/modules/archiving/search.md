---
title: Search and trimming
description: How the central archive is searched with Arabic folding, and the three layers that keep a user from ever seeing a file they may not see.
sidebar:
  order: 80
---

With `Archiving:OpenSearchUrl` set, the archive tenant keeps an OpenSearch index of its files (one index per archive tenant). Every
text field (file name, titles, descriptions, credit, keyword and term names, links) is indexed **folded**, with the Arabic spelling
folding including ة→ه and with Arabic and English stemming; every word of a query must match. Without the setting, or when the
cluster does not answer, the catalogue is searched in SQL with the same answers, unranked.

## Nobody sees what they may not see

Three layers, each enough alone:

1. **The query.** A publication's query always carries a filter that is the index form of the access rule: its own files in any
   state; the others' only when `stored` and visible to it (`organization`, or `publications` naming it). An empty viewer matches
   nothing. The caller's text is only ever a value, never query syntax.
2. **The database.** Every hit is read again from the database and shown only if the access rule says so, so a stale index can lose
   a file from a page but never show one.
3. **The caller.** A cross-tenant caller needs an active agreement with `archive.read` before anything is searched, and a user
   needs `archiving.browse` (a writer with only view and deposit rights is refused).

A withdrawn file leaves every publication's results at once. The index is derived data: rebuild it with
`POST /api/archiving/central/search/reindex` after losing it or after a mapping change, and after an outage of the cluster.

## Curation

In the archive tenant, **Curate** searches the catalogue and can ask the AI module to describe a stored file; only empty fields are
proposed and a curator accepts each one.
