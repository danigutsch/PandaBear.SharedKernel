# SharedKernel.HttpCaching.AspNetCore

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

ASP.NET Core helpers for small, explicit HTTP cache response-header policies.

## Contract

- `WithNoStoreResponses` adds an endpoint filter that calls `HttpCacheHeaders.SetNoStore` before
  each executed endpoint in the route group.
- The policy writes `Cache-Control: no-store`, `Pragma: no-cache`, and an expired `Expires` header.
- Use it for management or other non-cacheable route groups. Endpoint code that writes cache
  headers later can replace the policy.

## Scoped route-group protection

Use `WithNoStoreResponses(pathPrefix)` on a route group and register `app.UseNoStoreResponses()`
before authentication, authorization, and rate limiting. Supply the absolute literal group prefix,
including parent route groups. Configuration stays with the group; the pipeline contains no
application-specific path checks.

The middleware consumes endpoint metadata and the existing `EndpointDataSource`. It also matches
configured prefixes on segment boundaries so unmatched paths and unsupported HTTP methods retain
no-store headers. Headers are enforced when the response starts, including exception responses and
responses that attempt to set public cache headers. No separate policy registry or cache is created.

The parameterless endpoint-filter overload remains available for executed-endpoint-only policies.

## Default public caching

`app.UseDefaultPublicCaching(TimeSpan.FromSeconds(60))` lets browsers and proxies keep anonymous pages briefly. When a response
starts, it adds `Cache-Control: public, max-age=60` only if all of these hold: the request is GET or HEAD, the status is 200, the
response has no `Cache-Control` of its own, the response sets no cookie, it does not vary by `Cookie` or `*`, its content security policy holds no per-request
`'nonce-…'` source, the request has no `Authorization` header, and the user is not authenticated. Every other response is left untouched, so personalized, failed and redirected answers are never made public,
and endpoints that choose their own lifetime keep it. The lifetime must be at least one second and is written in whole seconds.
Register it before the endpoints; the user is checked when the response starts, so later authentication is taken into account.
Request cookies are not checked: a page whose content depends on a cookie says so with `Vary: Cookie`.
The nonce check sees only a policy that is already written when this middleware decides; `UseSecurityHeaders` from
`PandaBear.SharedKernel.AspNetCore` turns a `public` header on its nonce responses into `private` itself, so the two can be
registered in either order.

## Immutable responses

`HttpCacheHeaders.SetImmutable(httpContext)` writes `Cache-Control: public, max-age=31536000, immutable`
(`HttpCacheHeaders.ImmutableCacheControl`) and removes `Pragma` and `Expires`. Use it only for bytes whose URL changes with their
content, such as a content-hashed logo or upload. It sets no other header; serve such files with `X-Content-Type-Options: nosniff`
as any other upload (`MapImmutableFiles` in `PandaBear.SharedKernel.AspNetCore` does both).

## Versioned CSS

`MapVersionedStylesheet` serves GET and HEAD at an application-owned path. The callback supplies
the CSS and its version together. A single, exact `v` query value matching that version receives
immutable caching. All other requests keep the host's cache headers and receive the current snapshot.

## Conditional reads

`ConditionalGet.IsNotModified(httpContext, entityTag)` writes the `ETag` of the current representation and returns `true` when the
request's `If-None-Match` already names it, so the endpoint answers `304 Not Modified` with no body. It uses the weak comparison of
RFC 9110 (a weak and a strong tag with the same value match, and `*` matches), answers only `GET` and `HEAD`, and treats a malformed
header as no match. Set `Cache-Control` yourself before returning either answer: a 304 must carry the headers of the 200 it replaces.

## Cache eviction

`store.TryEvictByTag(tag)` evicts every output-cache entry that carries a tag and returns an `OutputCacheEvictionResult` with
`Succeeded` and the `Failure` exception instead of throwing. Call it after a change is saved: a cache problem must not fail a request
whose change is already stored, and the entries age out by their freshness. It takes no cancellation token, so a request that is
cancelled after the save still clears the cache. The host logs the result and counts it; log only the exception type.

## Cache-key cultures

`HttpCacheCultures` is built from the cultures the application serves, in order of preference:
`new HttpCacheCultures(["en-US", "pt-BR"])`. SharedKernel has no built-in list. `Normalize` maps a request value to the canonical
name ignoring case; a bare language (`en`) means the first listed culture of that language, and anything else is unsupported
(`null`).

`NormalizeQueryAliases(httpContext, cultureQueryKey, languageQueryKey, invalidCultureValue)` rewrites the query so each supported
culture has one output-cache key and every unsupported value shares one:

- The culture parameter decides whenever it has a value. An unsupported value is written as `invalidCultureValue` (dropped when
  that is `null`) and is never replaced by the language parameter, so a request cannot ask for one culture and be cached as another.
- The optional language parameter is an alias that counts only when the culture parameter is absent or blank. It is always removed,
  so it creates no cache key of its own. Pass `null` (the default) when the application accepts only the culture parameter; the
  language parameter is then an ordinary parameter.
- Every other parameter keeps its order and values; the canonical culture is appended last.

## If-Match preconditions

`IfMatchCondition` is the RFC 9110 `If-Match` condition for a write guarded by an opaque entity tag: `*` or a list of entity tags,
compared strongly, so a weak tag never matches. `TryParse` refuses the whole value when an element is malformed, when it is empty, or
when `*` is combined with tags. `Matches(current)` is false when the resource does not exist (`null`).

```csharp
if (!IfMatchCondition.TryRead(httpContext.Request, out var ifMatch, out var problem))
{
    return problem; // 428 without If-Match, 400 for an unusable one
}

var current = await store.Get(ct);
if (!ifMatch.Matches(current?.ETag))
{
    return PreconditionProblems.Failed(); // 412
}
```

`PreconditionProblems.Required` (428), `InvalidIfMatch` (400) and `Failed` (412) carry a standard code in the member `code`, where
`PandaBear.SharedKernel.Results.AspNet` writes error codes and `PandaBear.SharedKernel.HttpClients` reads them: `precondition_required`,
`invalid_if_match` and `precondition_failed`. Each takes an optional detail and extension members; a `code` among them replaces the
standard one.

### Record versions

A record with a numeric version uses `VersionEntityTag.Format(version)` as its entity tag, such as `"3"`, and `Matches(version)` to check
the condition. Set the tag on the read, and hand the condition to the code that loads the record for the write:

```csharp
httpContext.Response.Headers.ETag = VersionEntityTag.Format(thing.Version);

// In the PUT, after TryRead:
var result = await service.Update(id, body, isExpectedVersion: ifMatch.Matches, ct); // Func<long, bool>
return result.ErrorDetails is { Code: ResultErrorCodes.ConcurrencyConflict }
    ? PreconditionProblems.Failed()
    : result.ToHttpResult();
```

The condition covers the time since the caller read the record. Only the database sees a change between loading and
saving, so store the version as a concurrency token too: `IsRecordVersion()` of `PandaBear.SharedKernel.EntityFrameworkCore` declares it and
raises it with every change of the record.

An operation that creates or updates has no entity tag to ask for when the resource does not exist. Read the header with
`IfMatchCondition.TryReadOptional`, which leaves the condition `null` when the request has none and still answers 400 for an unusable one, and
answer `PreconditionProblems.Required()` when the resource turns out to exist.

Document the header and the problems with `WithIfMatchPrecondition()` and `WithEntityTagResponseHeader()` from
`PandaBear.SharedKernel.OpenApi`, which already references the OpenAPI packages that this one does not; an operation that creates or
updates documents an optional header with `WithIfMatchPrecondition(required: false)`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.HttpCaching.AspNetCore`. C# namespace: `SharedKernel.HttpCaching.AspNetCore`. Assembly/project identity: `SharedKernel.HttpCaching.AspNetCore`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
