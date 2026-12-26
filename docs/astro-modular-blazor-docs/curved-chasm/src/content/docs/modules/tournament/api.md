---
title: Tournament API
description: "The Tournament module's routes under /api/tournament, with the permission each needs."
sidebar:
  label: API
  order: 7
---

All routes are under `/api/tournament`. Except `/public`, every call needs a signed-in caller in a tenant (`X-Tenant` header or the token's
tenant). `Tournament:MaxPageSize` (default 100) caps the page size. The OpenAPI document is `src/openapi/tournament.json`. A stale
`version` is 409. See [Permissions](/modules/tournament/permissions/).

## Teams and players

| Route | Permission |
| --- | --- |
| `GET /teams?search=&page=&pageSize=`, `GET /teams/{id}` | read |
| `POST /teams` `{ nameAr, nameEn, shortName }`, `PUT /teams/{id}`, `DELETE /teams/{id}?version=` | manage (409 while the team takes part in a tournament) |
| `GET /teams/{teamId}/players` | read |
| `POST /teams/{teamId}/players`, `PUT`, `DELETE .../players/{id}`, `POST .../players/import` `{ text }` | manage (409 for a shirt number already used or a full roster) |

## Tournaments

| Route | Permission |
| --- | --- |
| `GET /tournaments/sports`, `GET /tournaments`, `GET /tournaments/{id}` | read |
| `POST /tournaments`, `PUT /tournaments/{id}`, `DELETE /tournaments/{id}?version=` | manage (a published tournament cannot be deleted or change sport) |
| `PUT /tournaments/{id}/report-settings` `{ version, autoReport, categoryId }` | manage |
| `POST /tournaments/{id}/teams`, `DELETE .../teams/{teamId}` | manage (removing is refused while published) |
| `GET`, `PUT .../teams/{teamId}/squad` | read, manage |
| `POST /tournaments/{id}/publish`, `/unpublish` | manage (publish needs two teams) |

## Fixtures and results

| Route | Permission |
| --- | --- |
| `GET /tournaments/{id}/fixtures`, `POST .../fixtures/preview` | read |
| `PUT .../fixtures`, `DELETE .../fixtures?version=` | manage |
| `PUT`, `DELETE .../matches/{matchId}/result` | score |
| `PUT .../matches/{matchId}/live`, `/kickoff`, `/report`, `/events` | score |
| `GET .../matches/{matchId}/lineup` | read |
| `PUT .../matches/{matchId}/lineup/{teamId}` | score |
| `GET /tournaments/{id}/standings`, `GET .../scorers` | read |

## Public (anonymous)

`GET /public/tournaments`, `/public/tournaments/{id}`, `.../teams/{teamId}`, `.../matches/{number}`, `.../widgets/{kind}`,
`/public/matches`, `/public/reports/{reportId}/match`. Details in
[Public pages and reports](/modules/tournament/public-and-reports/).

## Events

Published through the outbox in the same save: `tournament.tournament-published.v1`, `tournament.tournament-unpublished.v1`,
`tournament.tournament-changed.v1`, `tournament.result-recorded.v1`, `tournament.result-cleared.v1`,
`tournament.live-score-changed.v1`, `tournament.match-events-changed.v1`, `tournament.lineup-changed.v1`,
`tournament.report-changed.v1`.
