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

1. **Connection**: name, provider, address, keys. For MinIO and other S3-compatible servers the address is the S3 API one
   (MinIO's port is 9000 by default), not the web console's.
2. **Test**: with a bucket named, Storage writes, reads and deletes a small probe object and signs a download link. Each step is
   shown. Without a bucket it only lists the buckets.
3. **Bucket**: pick an existing one, or **create** one: public access is always blocked; encryption, versioning and object lock
   (not reversible) are your choice. A one-time admin key can be given just for creating the bucket; it is not stored.
4. **Attach**: make the bucket the place where the tier's new files go. Files already written stay where they were.

Steps the server does not support are reported as skipped. MinIO has no public-access-block API, so that step may be reported as
failed after the bucket was made; the bucket is private by default.

## Amazon S3: two more steps

Uploads go through the server, so they work as soon as the bucket is attached. Two things still need setting up in Amazon
S3 and on the platform. The wizard does not do them for you, but for an AWS S3 connection its **Attach** step shows the CORS
rule with your site's own address, and the bucket's host name.

### 1. Let the site read the bucket (CORS)

Browsers download a file straight from the bucket. Without a CORS rule, thumbnails still show, but anything that reads
the file's bytes in the page fails: the image editor says it cannot open the image, and the browser console shows
*blocked by CORS policy*.

In the AWS console open the bucket, then **Permissions > Cross-origin resource sharing (CORS) > Edit**, and add this rule.
Use your site's own address (scheme, host and port, no path), and keep any rules already there.

```json
[
  {
    "AllowedOrigins": ["https://app.example.org"],
    "AllowedMethods": ["GET", "HEAD"],
    "AllowedHeaders": ["*"]
  }
]
```

Reload the page afterwards.

### 2. Let other tenants import from the bucket

This is only needed when another tenant takes files from your bucket, for example a [Central Archive](../central-archive/)
receiving deposits. The receiving tenant fetches only from addresses of its own connections, the host's connections and
the hosts the operator lists. Otherwise the deposit is refused with *The link's host ... is not one of the configured
storage endpoints*.

The operator adds the bucket's host to the Storage settings and restarts:

```text
Storage:Exchange:AllowedHosts:0 = <bucket>.s3.<region>.amazonaws.com
```

As an environment variable of the module host:
`Modules__Settings__storage__Storage__Exchange__AllowedHosts__0`. Name the exact bucket rather than `*.amazonaws.com`,
which would allow any bucket. Then send the refused files again.

## Through the API

```text
POST /api/storage/connections                         { name, provider, serviceUrl, region, forcePathStyle, mode: "Keys", accessKey, secretKey }
POST /api/storage/connections/{name}/test?bucket=<bucket>
POST /api/storage/connections/{name}/buckets          { name: "<bucket>", options: {} }
PUT  /api/storage/connections/attach                  { tier: "Hot", connection: "<name>", bucket: "<bucket>", prefix: "" }
```

Never commit real keys. For local runs use MinIO only.
