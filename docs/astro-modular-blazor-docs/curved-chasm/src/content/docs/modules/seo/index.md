---
title: SEO
description: The SEO runtime module (Module.Seo). The tenant's SEO policy and publication profile, checks on each post's rendered page before it is published, keyword links, cornerstones, suggestions and the orphan report.
---

> **Status: implemented** in the repository
> [`ModularBlazor.Module.Seo`](https://github.com/soft-square-net/ModularBlazor.Module.Seo) (`main`, wave 7b of its
> rollout). The full design and what is built are in the repository's `docs/` folder (`design.md`, `policy.md`,
> `checks.md`, `panel.md`, `links.md`, `suggestions.md`).

**SEO** is a runtime module (id, route prefix and schema `seo`). It owns:

- **The SEO policy**: rules and their levels (warn or block) and limits, per post kind and language, versioned, starting
  from a starter policy; and the **publication profile** per language.
- **The checks** on a post's rendered page: `POST /api/seo/check` for the editors' panel, and a **publish check** that
  Content asks before a version goes live. A blocking finding stops publishing unless someone with
  `content.publish-override` publishes anyway, with a reason.
- **Links**: `Seo.Linking` adds keyword links to a rendered body; the link graph, **cornerstones** and the
  `seo.related` display node.
- **Suggestions**: keyword suggestions from cheap sources (text match, used together, section), link suggestions and the
  **orphan report**.
- **The SEO panel** that Content's post page and the ContentDesigner studio host.

It provides `PublishCheck` and three `KeywordSuggester` providers through the platform's
[provider contracts](/backend/provider-contracts/), and follows Content's publication events for the link graph.

Its permissions are on [Permissions, roles and scopes](/modules/seo/permissions/).
