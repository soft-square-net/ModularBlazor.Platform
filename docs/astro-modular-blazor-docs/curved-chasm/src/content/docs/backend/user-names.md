---
title: User names
description: Show people's display names where a module holds user ids - IUserNameService in client pages, POST /api/identity/users/names and IUserNames on the server.
sidebar:
  order: 17
---

Modules store user ids (the token's `sub`). To show names instead, ask for a batch of ids. The answer has **display
names only**: no email address, sign-in name or other personal data.

## In a client page

The Blazor host provides `IUserNameService` (`ModularBlazor.Abstractions/Users`):

```razor
@inject IUserNameService UserNames

@code {
    private IReadOnlyDictionary<string, string> names = new Dictionary<string, string>();

    protected override async Task OnInitializedAsync()
    {
        // every id the page shows, in one call
        names = await UserNames.ResolveAsync(rows.SelectMany(r => new[] { r.AuthorId, r.AssigneeId }));
    }

    private string NameOf(string id) => names.GetValueOrDefault(id, id);
}
```

- Ids without a name are missing from the answer. Show the id, or a word such as "Unknown user" in the page's language.
- It does not throw when the server cannot answer. It returns what it has.
- It keeps answers for 5 minutes, for the signed-in user and tenant only, and sends at most 200 ids per request.
- The host that provides it must be on `1.0.0-preview.9` or later.

## Who sees which names

| The id belongs to | In the answer |
| --- | --- |
| an active member of the caller's tenant | yes |
| a suspended member who had joined (their old work still shows a name) | yes |
| an invited person who has not joined | no |
| someone who is not a member of this tenant, or was removed from it | no |
| a member with no display name, or whose name is an email address or their sign-in name | no |

The name is the tenant profile's display name, else the account's. The caller must be an **active member** of the
tenant (or a platform administrator). A missing id and a hidden id look the same.

## The API

`POST /api/identity/users/names` (core module `identity` 1.2.0) needs a signed-in user and a tenant:

```json
{ "ids": ["4b1d…", "9c2e…"] }
```

```json
[ { "userId": "4b1d…", "displayName": "Erin Editor (Acme)" } ]
```

| Status | Meaning |
| --- | --- |
| 200 | the names there are; the list may be empty |
| 400 | more than 200 ids, or no tenant |
| 401 | not signed in |
| 403 | the caller is not an active member of the tenant |
| 503 | the identity service did not answer |

Server code in a module injects `IUserNames` (`WebApi.Contracts/Security`) and calls `ResolveAsync(ids)`. It works
only **inside a signed-in request** with a tenant. A message handler or a job has no caller, and gets
`UserNamesUnavailableException`.

## How it works

The [identity service](/backend/auth-implementation/) owns accounts and memberships. The WebApi forwards the **caller's
own token** to `POST /api/tenants/{tenant}/user-names` there, so the WebApi holds no credential that could read
accounts, and the identity service decides from live membership data. A suspended member is refused at once, with a
token issued earlier.

The WebApi calls the identity service at `Auth:Authority`. When it must use another, internal address, set
`Auth:UserNames:BaseUrl`.
