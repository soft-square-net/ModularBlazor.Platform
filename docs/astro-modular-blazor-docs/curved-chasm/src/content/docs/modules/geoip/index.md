---
title: GeoIP
description: The GeoIP runtime module (where an IP address is, from a database file you provide, and the countries lookup).
sidebar:
  label: GeoIP
---

`ModularBlazor.Module.GeoIP` answers two questions: where an IP address is (country, and city when the database has it),
and which countries exist. It has no database of its own, no tenant data and no Blazor page. Module id `geoip`, route
prefix `geo`.

## API

| Route (under `/api/geo`) | Access |
| --- | --- |
| `GET /ip/me` | Anonymous, with or without a tenant: where the caller is |
| `GET /ip?address=` | `geoip.locate`: any IPv4 or IPv6 address; 400 for text that is not one |

The answer holds the country code and its name (in the request's language, and in Arabic and English), the continent,
the first subdivision, the city (English only), the precision (`None`, `Country`, `City`) and the database type, for
attribution. It never contains the address.

- Private, loopback, carrier-grade NAT, link-local and documentation addresses are unknown.
- The caller's address is the connection's remote address after the platform's forwarded-headers setup. The module reads
  no forwarding header itself.

## Countries lookup

`geo.countries` lists the 249 ISO 3166-1 countries and territories, keyed by the two-letter code, in Arabic and English
(Arabic unless the request is English), searchable by name or code. It needs no permission, but like every lookup it
needs a signed-in user and a tenant. The names are Unicode CLDR data.

## Database file

Set `GeoIP:DatabasePath` (on the Host Modules page) to the absolute path of a MaxMind-format `.mmdb` file on the
WebApi's disk or a mounted volume:

| Database | Notes |
| --- | --- |
| [DB-IP Lite](https://db-ip.com/db/lite.php) | No key. CC BY 4.0: link to DB-IP where its data is shown |
| [MaxMind GeoLite2](https://www.maxmind.com/en/geolite2/eula) or GeoIP2 | Needs a MaxMind account and licence key; follow its licence |

With the setting empty, or the file missing or damaged, every address is unknown and the module still runs. To update,
add the new file under a new name and change the setting: the module reloads. Do not overwrite the open file, and never
commit a database file or licence key.

## Install

Upload the zipped build output of the module's `Web` project on **Host modules**, activate it, then set the database
path. The typed API client, `soft.square.net.WebApi.Modules.GeoIP.Client.dll`, is a hidden client module for other
client modules.

Not available yet: a cities lookup and automatic database updates. City accuracy in free data is weak in the Middle East
and North Africa.

Source and design: [ModularBlazor.Module.GeoIP](https://github.com/soft-square-net/ModularBlazor.Module.GeoIP).
