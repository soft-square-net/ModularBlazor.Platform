---
title: Cold tiers and costs
description: Files kept in a Deep tier must be restored before they are read; how the archive asks for a restore and reads Storage's monthly cost estimate.
sidebar:
  order: 90
---

Storage can keep files in a **Deep tier**. On Amazon S3 with the class `GLACIER` or `DEEP_ARCHIVE`, such a file must be
**restored** (hours to two days) before it can be read, and stays readable for some days. Storage decides everything: whether a
restore is needed, how long the copy lasts, and the prices. The archive asks, passes the answers on, and logs who asked.

## Restores

The archive's staff with `archiving.central.restore` (a separate right, because a restore costs money; not available while acting
as someone else) use **Restores**: ask by file id with `{ days, speed, reason }`, see every restore with the asset it is for, and
withdraw one that is not ready. The answer carries an **estimated cost**, labelled when the prices are placeholders. A file that
is readable at once answers `409`. A download of a Deep file answers Storage's `restore-required` until the restore is ready.

## Costs

**Costs** shows Storage's monthly report for the archive tenant, by month and by tenant, unit or collection. It is an **estimate**
from Storage's price table, never an invoice; while the shipped placeholder prices are in use the page says so. Set your own prices
in Storage before reading it as money.

The archive's service client needs `storage.archive-write` in the archive tenant to restore files of a collection, and
`storage.lifecycle` for the cost report.
