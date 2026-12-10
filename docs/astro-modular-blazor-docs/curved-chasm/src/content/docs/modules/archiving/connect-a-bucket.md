---
title: Connecting a bucket
description: "Give the archive tenant its own S3-compatible bucket with the Storage connection wizard: test, create, attach. Placeholders only."
sidebar:
  order: 30
---

The archive's bytes live in a bucket the **archive tenant owns**. The tenant's Storage connection managers
(`storage.connections`) set it up on **Files > My storage connections** (the wizard has four steps), or through the API.
Use your own endpoint and keys; the values below are placeholders.

| Field | Example |
| --- | --- |
| Provider | `AwsS3` or `MinIO` (S3-compatible) |
| Service URL | `https://s3.example.org` (MinIO and other S3-compatible servers; empty for AWS) |
| Region | `<region>` |
| Path-style | on for MinIO |
| Access key / secret key | `<access-key-id>` / `<secret-access-key>` |

The **secret key is write-only**: it is kept encrypted (Data Protection) and never shown again; the list shows a masked access
key. Use a key that can read and write the archive bucket and nothing more.

## The wizard

1. **Connection**: name, provider, address, keys.
2. **Test**: with a bucket named, Storage writes, reads and deletes a small probe object and signs a download link. Each step is
   shown. Without a bucket it only lists the buckets.
3. **Bucket**: pick an existing one, or **create** one: public access is always blocked; encryption, versioning and object lock
   (not reversible) are your choice. A one-time admin key can be given just for creating the bucket; it is not stored.
4. **Attach**: make the bucket the place where the tier's new files go. Files already written stay where they were.

Steps the server does not support are reported as skipped. MinIO has no public-access-block API, so that step may be reported as
failed after the bucket was made; the bucket is private by default.

## Through the API

```text
POST /api/storage/connections                         { name, provider, serviceUrl, region, forcePathStyle, mode: "Keys", accessKey, secretKey }
POST /api/storage/connections/{name}/test?bucket=<bucket>
POST /api/storage/connections/{name}/buckets          { name: "<bucket>", options: {} }
PUT  /api/storage/connections/attach                  { tier: "Hot", connection: "<name>", bucket: "<bucket>", prefix: "" }
```

Never commit real keys. For local runs use MinIO only.
