---
title: Tournament permissions, roles and scopes
description: "The Tournament module's three permissions and the routes each one guards, plus the anonymous public routes."
sidebar:
  label: Permissions, roles and scopes
  order: 2
---

Admins grant these per tenant.

| Permission | Allows |
| --- | --- |
| `tournament.read` | Read teams, rosters, tournaments, fixtures, standings, scorers and line-ups; preview a fixture plan |
| `tournament.manage` | Create, edit and delete teams, players and tournaments; choose participants and squads; save and clear fixtures; set the match-report settings; publish and unpublish |
| `tournament.score` | Enter, correct and clear results; live scores; kickoff times; link or unlink a match report; goals and cards; line-ups |

| Route under `/api/tournament` | Needs |
| --- | --- |
| `GET` on `/teams`, `/tournaments`, `/tournaments/sports`, fixtures, standings, scorers, squads and line-ups; `POST .../fixtures/preview` | `tournament.read` |
| `POST`, `PUT`, `DELETE` on `/teams`, players, `/tournaments`, participants, squads, `PUT /report-settings`, `PUT` and `DELETE .../fixtures`, `POST .../publish` and `.../unpublish` | `tournament.manage` |
| `PUT` and `DELETE .../matches/{id}/result`, `PUT .../live`, `.../kickoff`, `.../report`, `.../events`, `.../lineup/{teamId}` | `tournament.score` |
| `/public/...` | anonymous; the tenant comes from the host name or `X-Tenant`; published tournaments only |

Every other route needs a signed-in caller in a tenant. The module declares no roles and no scopes. In the playground,
`acme-admin@modular.local` gets `tournament.*` and `editor@modular.local` gets `tournament.read` (Development only).

The **Create report** button also needs the signed-in person's own right to write in Module.Content, because the draft is made
as that person. The report-settings category list also comes from Content.
