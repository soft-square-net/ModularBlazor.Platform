---
title: Tournament configuration
description: "The three Tournament settings and the host settings the module's features rely on."
sidebar:
  label: Configuration
  order: 6
---

Settings are in the section `Tournament`, with defaults from the manifest, changed per host on the Host Modules page.

| Setting | Default | Meaning |
| --- | --- | --- |
| `Tournament:MaxPageSize` | 100 | the largest page a list returns |
| `Tournament:ApiBaseUrl` | empty | the gateway address the public pages use to look up a match report in Content (`GET {ApiBaseUrl}/api/content/public/{publicId}`); empty means no report links on public pages |
| `Tournament:RequestTimeoutSeconds` | 5 | how long a report lookup may take before the link is left out |

Other places to configure:

- **Module.Site**: `Site:Tournaments:Enabled=true` shows the tournament pages.
- **Per tournament**, not a setting: the automatic draft report and its Content category (the **Match reports** panel on the
  Tournaments page).
- **Host**: `Access:DevGrants` in the playground only.

The module subscribes to no events and declares no live topics.
