---
title: واجهة API في Tournament
description: "مسارات وحدة Tournament تحت /api/tournament مع الصلاحية التي يحتاجها كل مسار."
sidebar:
  label: واجهة API
  order: 7
---

كل المسارات تحت `/api/tournament`. عدا `/public` يحتاج كل استدعاء مستدعيا مسجلا في مستاجر (ترويسة `X-Tenant` او مستاجر الرمز). `Tournament:MaxPageSize` (الافتراضي 100) يحد حجم الصفحة.
وثيقة OpenAPI هي `src/openapi/tournament.json`. و`version` القديم 409. راجع [الصلاحيات](/ar/modules/tournament/permissions/).

## الفرق واللاعبون

| المسار | الصلاحية |
| --- | --- |
| `GET /teams?search=&page=&pageSize=` و`GET /teams/{id}` | read |
| `POST /teams` `{ nameAr, nameEn, shortName }` و`PUT /teams/{id}` و`DELETE /teams/{id}?version=` | manage (409 ما دام الفريق في بطولة) |
| `GET /teams/{teamId}/players` | read |
| `POST /teams/{teamId}/players` و`PUT` و`DELETE .../players/{id}` و`POST .../players/import` `{ text }` | manage (409 لرقم قميص مستعمل او قائمة ممتلئة) |

## البطولات

| المسار | الصلاحية |
| --- | --- |
| `GET /tournaments/sports` و`GET /tournaments` و`GET /tournaments/{id}` | read |
| `POST /tournaments` و`PUT /tournaments/{id}` و`DELETE /tournaments/{id}?version=` | manage (البطولة المنشورة لا تحذف ولا تغير رياضتها) |
| `PUT /tournaments/{id}/report-settings` `{ version, autoReport, categoryId }` | manage |
| `POST /tournaments/{id}/teams` و`DELETE .../teams/{teamId}` | manage (الحذف مرفوض ما دامت منشورة) |
| `GET` و`PUT .../teams/{teamId}/squad` | read وmanage |
| `POST /tournaments/{id}/publish` و`/unpublish` | manage (النشر يحتاج فريقين) |

## الجداول والنتائج

| المسار | الصلاحية |
| --- | --- |
| `GET /tournaments/{id}/fixtures` و`POST .../fixtures/preview` | read |
| `PUT .../fixtures` و`DELETE .../fixtures?version=` | manage |
| `PUT` و`DELETE .../matches/{matchId}/result` | score |
| `PUT .../matches/{matchId}/live` و`/kickoff` و`/report` و`/events` | score |
| `GET .../matches/{matchId}/lineup` | read |
| `PUT .../matches/{matchId}/lineup/{teamId}` | score |
| `GET /tournaments/{id}/standings` و`GET .../scorers` | read |

## العام (مجهول)

`GET /public/tournaments` و`/public/tournaments/{id}` و`.../teams/{teamId}` و`.../matches/{number}` و`.../widgets/{kind}` و`/public/matches` و`/public/reports/{reportId}/match`.
التفاصيل في [الصفحات العامة والتقارير](/ar/modules/tournament/public-and-reports/).

## الاحداث

تنشر عبر صندوق الاحداث الصادرة في الحفظ نفسه: `tournament.tournament-published.v1` و`tournament.tournament-unpublished.v1` و`tournament.tournament-changed.v1` و
`tournament.result-recorded.v1` و`tournament.result-cleared.v1` و`tournament.live-score-changed.v1` و`tournament.match-events-changed.v1` و`tournament.lineup-changed.v1` و
`tournament.report-changed.v1`.
