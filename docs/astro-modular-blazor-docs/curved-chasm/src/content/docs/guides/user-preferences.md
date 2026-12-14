---
title: User preferences
description: IUserPreferences keeps each user's own settings (a form mode, a panel's width, a list's sort) on the server, per tenant, so they follow the user to every device.
sidebar:
  order: 13
---

Some choices belong to the person, not to the tenant: the form mode an editor last picked for a field, how wide they
like a panel, how they sort a list. `IUserPreferences` keeps them on the server, so they follow the user from the office
PC to a laptop or a phone.

```csharp
@inject IUserPreferences Preferences

var mode = await Preferences.GetAsync<string>(UserPreferenceKeys.DynamicFields, UserPreferenceKeys.FormMode(field.Key))
           ?? field.DefaultMode;
...
await Preferences.SetAsync(UserPreferenceKeys.DynamicFields, UserPreferenceKeys.FormMode(field.Key), "compact");
```

A preference is a JSON value addressed by a **module** and a **key**. In the docs the pair is written
`{module}:{key}`, for example `dynamicfields:form-mode:article.body`.

| | Rule |
|---|---|
| Module | lower case letters, digits, `.`, `-`; at most 64 characters (`dynamicfields`, `module.storage`) |
| Key | letters, digits, `.`, `_`, `:`, `/`, `-`; starts with a letter or digit; at most 200 characters |
| Value | any JSON, at most **16 KiB** |
| Count | at most **500** values per user and tenant |

`UserPreferenceLimits` holds these rules; the client checks them before anything is sent and the server checks them
again.

## The API

| Member | What it does |
|---|---|
| `GetAsync(module, key)` | The value as a `JsonElement`, or null when unset. `GetAsync<T>` reads it in your own type (web JSON naming); a value of another shape reads as unset. |
| `GetAllAsync(module)` | All of the module's values, by key. |
| `SetAsync(module, key, value)` | Sets it; `null` (or `RemoveAsync`) removes it. The new value is seen at once and `Changed` is raised; the task completes when the server has kept it. |
| `TrySetAsync(module, key, value)` | Like `SetAsync`, but returns a `PreferenceWriteResult` instead of throwing (since preview.39). |
| `Changed` | A value changed in this session (`Key` is null when a whole module was reloaded, after another user signed in or another device changed it). |

`SetAsync` throws `UserPreferenceException` when the server refuses the value (`Status` 409: too many values; 403:
acting as another member; 413: too large) or cannot be reached. The value stays set for the session either way, so a
form mode does not jump back. Catch it if you want to tell the user; most callers can ignore it.

### Saying whether it was kept

Use `TrySetAsync` (or `TrySetAsync<T>`) when the UI would otherwise say "saved", for example while
[acting as another member](/backend/impersonation/):

```csharp
var result = await Preferences.TrySetAsync(UserPreferenceKeys.DynamicFields, UserPreferenceKeys.FormMode(field.Key), "compact");
if (result.Refused) { /* do not say "saved"; result.Status says why */ }
```

| `Status` | Meaning |
|---|---|
| `Saved` | The server kept it (`Persisted` is true) |
| `MemoryOnly` | Signed out, or no preferences module on the server: kept for this session only. Not a refusal |
| `ActingAsAnotherMember` | 403 |
| `TooMany` | 409 |
| `TooLarge` | 413 |
| `NotKept` | The server could not be reached, or answered with another error |

With the host's implementation, a value the server **refuses** is taken back out of the memory copy (unless something
else set the key meanwhile) and `Changed` is raised with the value that stands. When the server cannot be reached, the
value stays set. `SetAsync` behaves as before. An invalid module, key or value still throws `ArgumentException`. Other
implementations of `IUserPreferences` get a default `TrySetAsync` that runs `SetAsync` and maps the exception.

## Rules for modules

- **A preference is a convenience, never a right.** The UI must work with none, and nothing may trust one for access.
- Use your module's own name as the module (`dynamicfields`, `module.storage`). Publish your keys as constants, like
  `UserPreferenceKeys.FormMode`, so other modules and the docs agree on them.
- Keep values small: a mode name, a width, a few ids. Not documents and not caches.
- Store what the user chose, not what you computed from it.

## How it is kept

The WebApi's **preferences** core module (`api/preferences`) stores the values in one table per tenant
(`preferences.user_preferences`), keyed by the token's issuer and subject (as a SHA-256 hash), the module and the key.

| Route | Answer |
|---|---|
| `GET /api/preferences/{module}` | `{ module, values: { key: value } }` |
| `GET /api/preferences/{module}/{key}` | the value; 404 when unset |
| `PUT /api/preferences/{module}/{key}` | body = the JSON value; 204, or 400, 409, 413 as problems |
| `DELETE /api/preferences/{module}/{key}` | 204 |

No route takes a user: the owner is always the caller, and there is no admin route, so **no one can read another user's
values**. While a member is being impersonated, reads show that member's values and writes are refused (403): the
person acting must not change someone else's settings.

The Blazor host's implementation fetches a module's values once, on first use, and serves them from memory. It fetches
them again after five minutes (another device may have changed them) and whenever the signed-in user or tenant
changes. Signed out, or with a WebApi that has no preferences module, values live in memory for the session only.

## Testing

`InMemoryUserPreferences` applies the same limits without a server:

```csharp
var preferences = new InMemoryUserPreferences();
services.AddSingleton<IUserPreferences>(preferences);
```
