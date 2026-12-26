---
title: واجهة API في Real Estate
description: "مسارات وحدة Real Estate تحت /api/realestate مجمعة حسب المورد مع الصلاحية التي يحتاجها كل مسار."
sidebar:
  label: واجهة API
  order: 9
---

كل المسارات تحت `/api/realestate`. عدا `/public` و`/reso` يحتاج كل استدعاء مستدعيا مسجلا في مستاجر (ترويسة `X-Tenant` او مستاجر الرمز). وثيقة OpenAPI هي
`src/openapi/realestate.json` في المستودع، ويمكن تصفح الواجهة في `/scalar` على الملعب. كل تغيير يرسل `version` المقروء، والقديم 409. الصلاحيات في
[الصلاحيات](/ar/modules/real-estate/permissions/).

## العقارات

| المسار | الصلاحية | ملاحظات |
| --- | --- | --- |
| `GET /listings?page=&pageSize=&status=&purpose=&city=&propertyType=&minPrice=&maxPrice=&minBedrooms=&text=` | read | صفحة واحدة الاحدث اولا مع الاجمالي؛ وايضا `locationId` و`source=agency:<slug>` |
| `GET /listings/{id}` | read | مع تاريخ السعر والوسائط والحالات التي يمكنه الانتقال اليها |
| `POST /listings` | write | مسودة، 201 |
| `PUT /listings/{id}` `{ version, details }` | write | 409 اذا تغير منذ `version`؛ ويرفض المستورد |
| `PUT /listings/{id}/media` | write | يستبدل الوسائط |
| `POST /listings/{id}/status` `{ version, to, closePrice, holdUntil }` | write | 403 لـ Active او Coming Soon |
| `POST /listings/{id}/publish` `{ version, comingSoon }` | publish | الامر نفسه لمن يحق له النشر |
| `POST /listings/{id}/review/submit` و`/review/withdraw` | write | سير المراجعة |
| `PUT` و`DELETE /listings/{id}/featured` | publish | الترويج |
| `PUT /listings/{id}/unit` | publish | وضعه في وحدة Organization |
| `GET` و`POST /listings/{id}/open-houses` و`DELETE .../open-houses/{openHouseId}` | read وwrite | |
| `POST /listings/lifecycle/run` | publish | حتى 500 عقار |
| `DELETE /listings/{id}?version=` | write | المسودات فقط، 204 |

## المواقع والوكلاء

`GET` و`POST /locations` و`PUT` و`DELETE /locations/{id}` و`POST /locations/seed-egypt` (read للقائمة وwrite للبقية). و`GET /agent-profile` و
`GET /agent-profile/consent?language=` و`PUT /agent-profile` `{ officeUnitId, consent, language }` و`DELETE /agent-profile` تحتاج write.

## الاستفسارات

`GET /leads` و`GET /leads/export` و`GET /leads/mine` و`GET` و`PUT` و`DELETE /leads/{id}` و`POST /leads/{id}/assign` و`/take` و`/forward` و`POST /leads/purge`.
راجع [الاستفسارات](/ar/modules/real-estate/leads/).

## الاستيراد والبوابة

`GET /import/sources`. وتحت `/portal`: `GET` و`POST /agencies` و`GET` و`PUT` و`DELETE /agencies/{id}` و`POST /agencies/{id}/enabled` و`/copy-pictures` و`/test` و`/restore` و
`GET /agreement` و`GET /agreement/copies` و`GET /duplicates` و`POST /listings/{id}/hidden`. راجع [الاستيراد والبوابة](/ar/modules/real-estate/import-and-portal/).

## العام والمغذيات

`GET` و`POST /public/pages` و`GET /public/listings` و`/public/listings/{id}` و`/public/listings/{id}/card` و`/public/widgets/{type}` و`GET /public/lead-consent` و
`POST /public/leads`. راجع [الموقع العام والمغذيات والكتلة](/ar/modules/real-estate/public-site/). و`GET /lookups/listings` يقدمها المضيف.

## واجهة RESO Web API

`/reso` و`/reso/$metadata` و`/Property` و`/Lookup` و`/Member` و`/Office` و`/OpenHouse` و`POST /reso/$batch`. راجع [واجهة RESO](/ar/modules/real-estate/reso-api/).

## سير العمل

`POST /workflow/listings/{id}/{event}` و`.../{action}` و`.../approvers` ومسار سجل التشغيل لمحرك سير العمل فقط (`realestate.workflow.command`) وهي خارج وثيقة OpenAPI.

## الاحداث

تنشر: `realestate.listing-changed.v1` و`realestate.listing-status-changed.v1` و`realestate.lead-received.v1` و`realestate.lead-assigned.v1`. وتشترك في:
`realestate.listing-*.v1` (لدفع التحديث الحي على `realestate:listing:{id}`) و`org.unit-moved.v1`.
