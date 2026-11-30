---
title: User names
description: Show people's display names where a module holds user ids, and let users pick people - IUserNameService, UserField and the user picker in client pages; POST /api/identity/users/names and /users/search, IUserNames and IUserSearch on the server.
sidebar:
  order: 17
---

Modules store user ids (the token's `sub`). To show names instead, ask for a batch of ids. The answer has **display
names only**: no email address, sign-in name or other personal data.

To let a user **choose** people in a form, use `UserField` (below). It stores ids too. It shows names, and email
addresses only to users who may see them.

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

## Pick people in a form

`UserField` (`ModularBlazor.Abstractions/Users`) is a form field whose value is user ids. It shows each person as a
chip: the name, the email address for users who may see addresses, and a "Suspended" mark.

```razor
@using soft.square.net.ModularBlazor.Abstractions.Users

<UserField Label="Assignee" @bind-Value="model.AssigneeId" Required />
<UserField Label="Reviewers" Multiple @bind-Values="model.ReviewerIds" UnitId="@model.UnitId" />
```

- Typing in the field searches the tenant's members (the host's search, below) and adds the one chosen.
- **Browse…** opens a user picker dialog through `IModuleDialogs.PickAsync(PickerCapabilities.User, …)`
  ([module dialogs](/guides/module-dialogs/#find-a-dialog-by-capability)). The Organization module provides one that
  filters by organization unit, for users who hold `org.read`. Everyone else gets the host's dialog,
  `platform/pick-user`. `UnitId` is the unit the Organization picker starts in; the host's dialog ignores it.
- A saved id that is no longer a member shows as "Unknown user" and can be removed.
- `Value`/`ValueChanged` hold one id; `Values`/`ValuesChanged` hold several (`Multiple`). Other parameters: `Label`,
  `Placeholder`, `HelperText`, `Required`, `Disabled`, `PickerTitle`.

`UserPicker` is the dialog's body: search, "Load more", radio buttons or checkboxes, and the chosen people as chips. A
module that builds its own picker can show it as it is. Both use `IUserSearchService`, which a page can call too:
`SearchAsync(q, skip, take)` returns a page of members, and `ResolveAsync(ids)` returns the members behind saved ids
(answers are kept for 5 minutes, like `IUserNameService`).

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

## Search members

`POST /api/identity/users/search` (core module `identity` 1.3.0) needs a signed-in user and a tenant:

```json
{ "q": "mon", "skip": 0, "take": 20 }
```

```json
{
  "items": [ { "userId": "4b1d…", "displayName": "Mona Ali", "email": "mona@acme.example", "status": "Active" } ],
  "hasMore": false,
  "emailsIncluded": true
}
```

- `q` matches display names (the tenant profile's or the account's), ignoring case. With `"ids": [...]` instead, the
  answer has those members only. `take` is at most 50, `ids` at most 200, `q` at most 100 characters.
- It finds the same people as the names table above: active members, and suspended members who had joined
  (`"status": "Suspended"`). Invited people are never found.
- `email` is `null`, and `q` does not match addresses, unless the caller may see addresses (below). `emailsIncluded`
  says which.
- The statuses are the same as for the names: 400 for a request outside the limits, 403 when the caller is not an
  active member, 503 when the identity service did not answer.

Server code in a module injects `IUserSearch` (`WebApi.Contracts/Security`). It works inside a signed-in request only.

### Email addresses

Email addresses are personal data. They are shown only to users who hold the permission **`users.email.read`**,
granted per tenant like any other (for example to editors and admins). The identity core module declares it, and it
does not apply while acting as another user. The WebApi decides; a client cannot ask for addresses.

## How it works

The [identity service](/backend/auth-implementation/) owns accounts and memberships. The WebApi forwards the **caller's
own token** to `POST /api/tenants/{tenant}/user-names` there, so the WebApi holds no credential that could read
accounts, and the identity service decides from live membership data. A suspended member is refused at once, with a
token issued earlier.

The member search works the same way for most callers. The WebApi forwards their own token, and the identity
service's `POST /api/tenants/{tenant}/member-search` answers with **names only**, whatever the request asks for.

For a caller who holds `users.email.read`, the WebApi uses a narrow service client instead: `webapi-members`, with the
scope `identity.members` and nothing else. Its token reaches one route,
`POST /api/service/tenants/{tenant}/member-search`, which returns addresses. No user token can reach that route. Both
services share the client's secret:

| Service | Setting |
| --- | --- |
| identity service | `Identity:MembersClient:ClientSecret` (without it, the client is not registered) |
| WebApi pools | `Auth:Members:ClientSecret` (and `Auth:Members:ClientId`, default `webapi-members`) |

The Aspire lab sets both from the `members-client-secret` parameter. Without the secret, or when the identity service
refuses the client, the search still works, with names only for everyone.

The WebApi calls the identity service at `Auth:Authority`. When it must use another, internal address, set
`Auth:UserNames:BaseUrl`.
