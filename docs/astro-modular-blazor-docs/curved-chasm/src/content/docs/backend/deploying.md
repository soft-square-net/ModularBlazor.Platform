---
title: Deploying with Aspire
description: Publish the Hybird app host as Docker Compose files or a Helm chart, what changes in publish mode, and where Terraform fits.
sidebar:
  order: 5
---

The [Hybird lab](/backend/hybrid-lab/) is not only a local tool. `aspire publish` turns the same app host into
deployment files: **Docker Compose** (`docker-compose.yaml` + `.env`) or a **Helm chart** for Kubernetes. Everything
that differs from the lab lives in `src/Aspire/Hybird/Deploy.cs`; `dotnet run` behaves exactly as before.

```bash
aspire publish --apphost src/Aspire/Hybird/Hybird.csproj -o deploy/compose
```

```bash
Deploy__Target=kubernetes aspire publish --apphost src/Aspire/Hybird/Hybird.csproj -o deploy/helm
```

```mermaid
flowchart LR
    A["Hybird app host<br/>AppHost.cs + Deploy.cs"]
    A -- "dotnet run" --> L["Local lab<br/>Development, localhost"]
    A -- "aspire publish" --> C["docker-compose.yaml + .env"]
    A -- "Deploy__Target=kubernetes<br/>aspire publish" --> H["Helm chart<br/>Chart.yaml, values.yaml, templates"]
    T["Terraform<br/>cluster, registry, DNS, managed data"] -- "helm_release" --> H
```

`aspire publish` only writes files. `aspire deploy` also builds the images and, for Compose, starts them.

## What publish mode changes

| | Run (lab) | Published |
| --- | --- | --- |
| Environment | `Development`, dev certificates, dev accounts | `Production`, `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` |
| Public URLs | `http://localhost:5090`, `:5080`, `:5070` | `https://` + the parameters `public-identity-host`, `public-gateway-host`, `public-client-host` |
| Identity service | development signing keys, seeded dev users | `signing.pfx` and `encryption.pfx` from `/certs` (password `identity-certificate-password`), one platform admin (`admin-email`, `admin-password`), redirect URIs and CORS for the client host only |
| Module catalog | `App_Data/modules-catalog` in the project folder | one volume every pool replica mounts at `/app/App_Data/modules-catalog` |
| Client | WebAssembly dev server | an nginx image; `OIDC_AUTHORITY` and `WEBAPI_BASE_URL` are written into `appsettings.json` when it starts |
| Gateway | host port 5080 and the `/pools/*` routes | the public entry, no `/pools/*` routes |

Parameters become entries in `.env` (Compose) or `values.yaml` (Helm). TLS ends in front of the services, at the
ingress or at a reverse proxy, so the public URLs are `https` while the services speak plain HTTP inside.

:::caution[The module catalog must be shared]
Uploaded runtime modules live in the catalog folder, and every replica of every pool reads it. Without the shared
volume, a module installed through one replica is missing on the others and disappears when the container restarts.
On Kubernetes the volume is a `ReadWriteMany` PersistentVolumeClaim, so its storage class (`modules-storage-class`)
must support that: Azure Files, EFS, Filestore or NFS.
:::

## Docker Compose

1. Fill `.env`: the parameters, each `*_IMAGE` and each `*_PORT` (`8080` for the .NET images).
2. Put `signing.pfx` and `encryption.pfx` in `certs/` next to `docker-compose.yaml`.
3. `docker compose up -d`. The gateway is on 5080, identity on 5090, the client on 5070. A TLS proxy in front maps the
   three public host names to them.

## Kubernetes with Helm

```bash
kubectl create namespace modularblazor
```

```bash
kubectl -n modularblazor create secret generic identity-certificates --from-file=signing.pfx --from-file=encryption.pfx
```

```bash
helm upgrade --install modularblazor deploy/helm -n modularblazor -f prod-values.yaml
```

`prod-values.yaml` sets the `parameters.*` values: the images in your registry, the host names, the passwords and the
storage class. Each public host gets an ingress (class `nginx`) with TLS from the Secret `<name>-ingress-tls`, which
cert-manager or you create. The pool replicas become StatefulSets because they mount the catalog volume.

## Terraform

Aspire writes no Terraform. The usual split:

- **Terraform** creates what the chart runs on: the cluster (AKS, EKS, GKE), the container registry, DNS, and the
  managed PostgreSQL, Redis and RabbitMQ if you replace the containers.
- **The chart** runs the platform. Terraform installs it with the `helm` provider's `helm_release` resource and passes
  the `parameters.*` values from its own outputs.

## Secrets and the Data Protection key ring

Modules that keep a secret in their database (an AI provider key, a storage access key) protect it with
`ISecretProtector` (`WebApi.Contracts/Security`), which uses ASP.NET Data Protection. A secret is **write-only**: a
module protects it on the way in and unprotects it only to call the provider; no endpoint, event, log or export may
return it. `ISecretVault` stores a secret and gives back a reference to save instead. The default vault keeps the
protected value inside the reference (`dp:...`); a deployment can register a vault adapter (AWS Secrets Manager,
HashiCorp Vault, Azure Key Vault) without changing any module.

A protected value can be read only with the **key ring** that protected it. The host now persists the key ring
(`builder.AddPlatformDataProtection()`), configured by:

| Setting | Meaning |
| --- | --- |
| `DataProtection:KeysPath` | The directory that holds the key ring (`key-*.xml`). **Set it for any deployment with more than one host or replica, or in a container**, to a shared, persisted volume. Default: `ModularBlazor/DataProtection-Keys` in the user's local application data (fine for one machine; the host logs a warning outside Development when it is not set) |
| `DataProtection:ApplicationName` | Default `modularblazor`. Every replica and host must use the same name |
| `DataProtection:CertificatePath`, `DataProtection:CertificatePassword` | Optional `.pfx` that encrypts the key files at rest. Keep the password in a secret store, not in `appsettings` |

Several hosts (the WebApi replicas, the Blazor server host) must point at the **same** directory and application name,
or a secret protected by one cannot be read by the others. **Back up the key ring with the databases**: without it every
saved secret is lost and must be entered again. Register an `IXmlRepository` of your own before the call to keep the key
ring somewhere else (a database, Redis).

## Not covered yet

- Each pool replica is its own resource (see the lab's design notes), so the output names ten images that are all the
  WebApi image. Point them at one tag.
- PostgreSQL, Redis and RabbitMQ are still containers with volumes. In production, use managed services and pass their
  connection strings instead.
- The output has been checked with `docker compose config` and `helm lint`, not yet deployed to a real cluster.
