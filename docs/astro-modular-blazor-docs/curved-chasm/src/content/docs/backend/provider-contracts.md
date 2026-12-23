---
title: Provider contracts
description: Contracts that modules provide to each other (publish checks, keyword suggesters, trend sources, CDN purgers, file ingestors) and the environment's indexable flag.
sidebar:
  order: 35
---

Some platform contracts are **provided by modules for other modules**, without either knowing the other. Content asks
every publish check before it publishes, and doesn't know Module.Seo; Module.Seo merges keyword suggestions from its
own sources and Module.Ai's, and doesn't know Module.Ai. The contracts live in `WebApi.Contracts`; the host finds the
providers and asks them.

| Contract | Provided by (planned) | Asked through (host service) | How it is found |
| --- | --- | --- | --- |
| `IPublishCheck` | Module.Seo, later Module.Ai (readability), a legal review | `IPublishChecks` | Declared in the manifest; in process or over HTTP |
| `IKeywordSuggester` | Module.Seo (text match, used together, section), Module.Ai | `IKeywordSuggesters` | Declared in the manifest; in process or over HTTP |
| `ITrendSource` | Module.Seo (Search Console, Wikipedia), later paid tools | `ITrendSources` | Declared in the manifest; in process or over HTTP |
| `ICdnPurger` | A CDN module (Cloudflare, Fastly, Azure Front Door), or none | `ICdnCache` | Registered in a loaded module, in process only |
| `IFileIngestor` | The storage module (keeps a file a module fetched, with no browser upload) | `IFileIngest` | Registered in a loaded module, in process only |
| `IEnvironmentIndexing` | The host (`Indexing:Indexable`) | itself | A host singleton |

## Declaring a provider

A module declares each provider in its manifest and registers the implementation in its own services (scoped):

```csharp
public ModuleManifest Manifest { get; } = new("seo", "SEO", "1.0.0", "seo")
{
    Providers =
    [
        new(ProviderContracts.PublishCheck, "seo"),
        new(ProviderContracts.KeywordSuggester, "seo.text"),
        new(ProviderContracts.TrendSource, "seo.wikipedia"),
    ]
};

public void ConfigureServices(IServiceCollection services, IConfiguration settings)
{
    services.AddScoped<IPublishCheck, SeoPublishCheck>();          // Key => "seo"
    services.AddScoped<IKeywordSuggester, TextMatchSuggester>();   // Key => "seo.text"
    services.AddScoped<ITrendSource, WikipediaTrends>();           // Key => "seo.wikipedia"
}
```

- **Keys** are lowercase words of a-z and 0-9 joined by `.` or `-` (at most 64 characters), each declared once per
  contract. An unknown contract or a bad key fails the install.
- The declaration is **data in the catalog**: every pool knows who provides what without loading the module.
- A provider that is **registered but not declared** is never asked. One **declared but not registered** is reported as
  not answering.

## How the host asks

`IPublishChecks`, `IKeywordSuggesters` and `ITrendSources` are scoped host services. Each call asks **every** provider
that an active module declares, at the same time:

1. **In process**, when the module is loaded and active on this replica (or this is a worker pool): in a scope of the
   module layered over the caller's scope, so the same tenant and user, after the module is ready for the tenant.
2. **Over HTTP** otherwise: `POST {Providers:RemoteBaseUrl}/api/{prefix}/providers/{contract}/{key}` with the caller's
   `Authorization` and the `X-Tenant` header. `Providers:RemoteBaseUrl` is an internal address that reaches every pool
   (it falls back to `Lookups:RemoteBaseUrl`). The host maps that route into the module's route group, so the gateway
   sends it to the pool that runs the module. It requires a signed-in caller; the provider checks the rest itself
   (that the caller may read the post, `ai.use`, ...).

Each provider's answer comes back on its own, as a `ProviderAnswer<T>` (module, key, and either a result or a problem in
words). A provider that is not reachable, fails, refuses the caller (`UnauthorizedAccessException`, 401/403) or takes
longer than `Providers:Timeout` (15 seconds by default) **did not answer**. Only the caller's own cancellation throws.

### Saying why a provider could not answer

The problem is shown to people (the desk sees it on the publish gate), so a provider says why on purpose:

```csharp
catch (HttpRequestException e)
{
    // In the caller's language: the provider runs in the caller's culture.
    throw new ProviderProblemException(texts["DynamicFields could not be reached to render the post."], e);
}
```

- **In process**, the message of a `ProviderProblemException` (`WebApi.Contracts.Providers`) becomes the answer's
  problem as it is (trimmed, at most 500 characters). The inner exception is only logged.
- **Over HTTP**, the provider endpoint answers it as a **503 ProblemDetails** whose `detail` is the message. The asking
  host sends the caller's culture as `Accept-Language`, and shows the `detail` (else the `title`) of any ProblemDetails a
  non-success answer carries. A body that is not a ProblemDetails gives only `It answered HTTP 503.`
- **Any other exception** is never shown: it is logged, and the problem is only `It failed.` Keep internals (hosts,
  connection strings, exception dumps) out of a `ProviderProblemException`.
- The host's own fixed problems (`It failed.`, `It refused the caller.`, `It did not answer within 15 seconds.`, ...)
  stay in English; callers translate them (Content's `PublishCheckErrors.Reason` does).

:::caution[Background callers]
Over HTTP the host asks **as the caller**. Code without a request (a background job) can still ask providers loaded on
its own replica, but a provider in another pool does not answer it.
:::

## Publish checks

```csharp
public interface IPublishCheck
{
    string Key { get; }   // "seo", "ai.readability", "legal"
    Task<PublishCheckResult> CheckAsync(PublishCheckRequest request, CancellationToken ct);
}
```

- **Request**: the post id, the version to publish and its languages (`PublishCheckRequest(PostId, Version, Cultures)`).
  The tenant is the scope's, never part of the body.
- **Result**: findings, each with a `rule`, a `level` (`warning` or `blocks`), a `message`, an optional `fix` and an
  optional `where` (`content`, `property`, `culture`). `passed` is derived from the findings: it is false exactly when one
  blocks. On the wire:

```json
{
  "findings": [
    { "rule": "image-alt", "level": "blocks", "message": "This image has no alternative text.",
      "fix": "Add alternative text in the image block.", "where": { "content": "…", "property": "image" } },
    { "rule": "headline-length", "level": "warning", "message": "The headline has 74 characters; aim for 60 or fewer.",
      "where": { "property": "headline" } }
  ],
  "passed": false
}
```

The publisher (Content) gets a `PublishCheckOutcome`:

| Member | Meaning |
| --- | --- |
| `Answers` | Every provider's answer, by module and key |
| `Missing` | The checks that did not answer: publishing **waits** and names them |
| `Blocking` | The findings at `blocks` from the checks that answered |
| `CanPublish` | Every check answered and none blocks (true when no module provides a check) |

The override (`content.publish-override`) and its record belong to Content, not to the platform.

## Keyword suggesters

```csharp
public interface IKeywordSuggester
{
    string Key { get; }          // "seo.text", "seo.together", "seo.section", "ai"
    bool OnRequestOnly { get; }  // true: runs only when the editor asks (AI)
    Task<IReadOnlyList<KeywordSuggestion>> SuggestAsync(KeywordSuggestionRequest request, CancellationToken ct);
}
```

A `KeywordSuggestion` is an existing concept (`conceptId`) or a new name (`name`, with a guessed `type`), a `score`
from 0 to 1, `reasons` for the editor and the values it `fits` (`about`, `mentions`, `keywords`). A source with
`OnRequestOnly` is not run unless the request says `OnRequest` (the editor's "Suggest with AI"); it answers an empty
list instead. The host drops suggestions without a concept or name or with a score outside 0..1, and keeps at most
`Take` per source. **Merging and ranking belong to the caller** (Module.Seo).

## Trend sources

```csharp
public interface ITrendSource
{
    string Key { get; }   // "seo.search-console", "seo.wikipedia"
    Task<IReadOnlyList<Trend>> TrendsAsync(TrendRequest request, CancellationToken ct);
}
```

A `Trend` is a `topic` with a `score` (0..1, comparable within one source), a `signal` (`rising`, `gap` or `spike`),
the tenant's `conceptId` when the source knows it, `reasons` and a `url` at the source. The request narrows by
languages, `Since` and `ConceptIds`.

## CDN purges

```csharp
public interface ICdnPurger
{
    Task PurgeAsync(CdnPurgeRequest request, CancellationToken ct);   // Tags, Hard
}
```

A CDN module registers an `ICdnPurger` in its services; no manifest entry. Site (or anyone) purges through the host's
`ICdnCache.PurgeAsync(new CdnPurgeRequest(tags) { Hard = takedown })`:

- **No purger loaded: nothing happens** (`CdnPurgeOutcome.NoCdn`). That is the default: no CDN.
- Every loaded purger is asked (two CDNs are both purged); `Purged` when all succeed, `Failed` otherwise, and the caller
  retries (a takedown must).
- Tags are 1 to 128 visible ASCII characters without spaces or commas, at most 500 per purge; each is sent once.
- A purger is never asked over HTTP: the CDN module must be **loaded in every pool that purges**.

## The indexable flag

`IEnvironmentIndexing.Indexable` says whether this environment's sites may be indexed by search engines. It is the
host setting `Indexing:Indexable`; unset, it is **true only in the Production environment**.

```json
{ "Indexing": { "Indexable": false } }
```

Off, a site marks every page `noindex`, serves a robots.txt that disallows everything, sends no IndexNow pings, submits
no sitemaps and shows a "staging" ribbon. Only the flag lives in the platform; Site applies it (SEO phase 3).

### Hosts that are never indexed

The flag is about a tenant's **site** hosts. The platform's own hosts are never indexed, whatever the flag says:

- The gateway adds `X-Robots-Tag: noindex, nofollow` to every answer on its routes (the API, Elsa Studio, the live hub,
  local AI, the lab's pool routes), errors included (`NotIndexed` in `src/Aspire/Hybird/AppHost.cs`).
- The WebApi answers `GET /robots.txt` with `User-agent: *` / `Disallow: /`, anonymously and without a tenant
  (`WebApi/Indexing/NonSiteRobots.cs`). It reaches the gateway's host through the catch-all route.
- Site hosts are routed to the Site module by host-matched routes with a lower order (see Module.Site's README). Those
  routes do **not** get the header: Site decides per page and per environment, and serves their `robots.txt` itself.

Not covered yet: the identity service and the Blazor client have their own hosts, outside the gateway, and send neither.

## Settings

| Key | Default | Use |
| --- | --- | --- |
| `Providers:RemoteBaseUrl` | `Lookups:RemoteBaseUrl` | The internal address that reaches every pool |
| `Providers:Timeout` | `00:00:15` | How long one provider may take |
| `Indexing:Indexable` | true in Production, else false | Whether sites may be indexed |

## File ingest

`IFileIngest` (scoped host service, current tenant) stores a file a module fetched on its own, such as a picture from an
import feed, without a browser upload. The storage module registers an `IFileIngestor`; like a CDN purger it is found in
loaded modules only and never asked over HTTP.

- `StoreAsync(FileIngestRequest)` returns `FileIngestResult`: `Done` with a `StoredFile` (asset id, url, length, SHA-256),
  `Rejected` (the ingestor refused on purpose: size, type, quota; the problem is for people), `Failed` (try later), or
  `NoStorage` (no ingestor loaded: keep what you had).
- `DeleteAsync(assetId)` removes a stored file; an id that is already gone is not an error.
- The ingestor checks the bytes itself (never trust `ContentType`) and its own limits.
