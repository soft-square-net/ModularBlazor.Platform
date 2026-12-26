---
title: Running Chat locally
description: Building the module, installing it on a host, and the Aspire playground with its dev profiles and accounts.
sidebar:
  label: Running it locally
  order: 8
---

:::note[Source]
Read from `ModularBlazor.Module.Chat` `main`: `README.md`, `playground/` and the solution layout.
:::

## Layers

`WebApi.Modules.Chat.Core` (the Conversation aggregate), `.UseCases` (Mediator commands and queries), `.Infrastructure`
(`ChatDbContext`, tenant migrations per database provider), `.Web` (the entry assembly, Carter route table and REPR
endpoints), `.Client` (NSwag typed client, a hidden client module) and `Module.Chat` (the Blazor client module with
`i18n/en.json` and `i18n/ar.json`). Arabic page messages are looked up by the server's English sentence: a new server
message needs an entry in `ar.json` to read well in Arabic.

## Build

```bash
dotnet build
dotnet test
```

The platform packages come from the soft-square-net GitHub Packages feed, which needs a token with `read:packages` in
`GITHUB_PACKAGES_TOKEN` even though the packages are public. The platform version is pinned in `global.json`. After an
endpoint change export the OpenAPI document again and commit it with the regenerated client.

## Install on a host

Zip the build output of `WebApi.Modules.Chat.Web`, upload it on the Host Modules page (`/host-modules`, as a platform admin)
and activate it. Tenant migrations run per tenant and the routes are mapped under `/api/chat`. Then upload the client
parts on the Client Modules page (`/client-modules`), the API client first: `soft.square.net.WebApi.Modules.Chat.Client.dll`
and `soft.square.net.Module.Chat.dll`.

## Playground

`playground/` is an Aspire AppHost (PostgreSQL, identity service, one WebApi, the Blazor client, and a LiveKit container)
built from a Platform checkout next to this repo.

```bash
dotnet run --project playground --launch-profile dev
```

- `dev` loads the module from its build output, installed and active on start (Development only).
- `install` starts the platform without it, as in production: upload `playground/out/chat.zip` and the client dlls.
- Ports are the lab's (identity 5090, API 5080, client 5070), so stop other labs first. The API is browsable at
  `http://localhost:5080/scalar`.
- Seeded tenants `acme` and `globex`. In `acme`, `acme-admin@modular.local` has `chat.*` and `editor@modular.local` has
  `chat.read`. Passwords are in the platform's Identity server development settings.
- `Playground:Sfu=off` skips the LiveKit container. Delete the Docker volume `chat-playground-data` and
  `playground/.data` to start over.

For a chat with another organisation see [Chats with other organisations](/modules/chat/organisations/). Media can only be
tried on a real device.
