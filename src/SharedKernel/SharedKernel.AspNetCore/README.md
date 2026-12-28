# SharedKernel.AspNetCore

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Reusable ASP.NET Core helpers for applications that explicitly opt into shared hosting and security mechanics. This is
the light core: it depends on the ASP.NET Core shared framework and `SharedKernel.InputNormalization` only.

The package does not define application policy names, origin lists, content security policies, or other application
policy. Each consuming application owns those decisions.

## What is inside

- `UseSecurityHeaders`: common browser security headers with an application-owned Content Security Policy and optional
  Permissions Policy. `{nonce}` in the policy (`style-src 'self' 'nonce-{nonce}'`) becomes the request's `ICspNonce`, a
  128-bit random base64 value registered with `AddCspNonce()`. A shared cache must not hand that nonce to another visitor, so
  when the response already carries a `Cache-Control` with `public` or `s-maxage`, the middleware turns it into `private` and
  keeps `max-age` (an unreadable `Cache-Control` becomes `private, no-cache`).
- `AddConfiguredTrustedForwardedHeaders` and `ConfigureTrustedForwardedHeaders`: forwarded-header trust from
  configuration. `AddForwardedClientIp` forwards the resolved visitor identity to a downstream client (see below).
- `AddClientAddressTrustValidation` with `ClientAddressTrustOptions`: a startup check that a host with a feature keyed on the
  client address knows where that address comes from (see [Client address trust](#client-address-trust)).
  `DeclareRemoteAddressPolicy` puts a rate-limit policy that partitions by the remote address under that check.
- `RequireExplicitAllowedHosts`: a startup check that a host outside Development does not accept every `Host` header by
  default (see [Explicit allowed hosts](#explicit-allowed-hosts)).
- `AddConfiguredOriginsPolicy`: a CORS policy from a configuration section of allowed origins.
- `UsePermanentRedirects`: asks an application resolver where the path of a GET or HEAD request moved and answers with a 301.
  The resolver returns `PermanentRedirect(path, PreserveQuery: false)` or `null`. Only a plain local path is used: a single leading
  `/`, printable ASCII, no `\`, `//`, `?`, `#` or white space (percent-encode the rest). Any other target is ignored with a logged
  warning and the request continues, as it does when the target equals the request path. The location keeps the path base, and the
  query only when `PreserveQuery` is set.

  ```csharp
  app.UsePermanentRedirects(context => context.RequestServices.GetRequiredService<MovedPages>().Find(context.Request.Path, context.RequestAborted));
  ```

- `PermanentRedirectPaths`: `Normalize(path, maxLength)` gives the canonical form of a moved path (trimmed, percent-decoded once,
  Unicode NFC, lower case, no trailing `/`), so the path a redirect is stored under and the request path it is looked up by meet
  whatever their spelling; a canonical path normalizes to itself. It answers `null` for the root, a relative or `//` path, an encoded
  `/` (`%2F`), a double-encoded escape, broken UTF-8 or UTF-16 (lone surrogates, U+FFFD), control, format, separator and white-space
  characters, `?`, `#`, `\`, empty, `.` and `..` segments, a canonical path over `maxLength`, and an input over nine times
  `maxLength`. `Encode(path)` percent-encodes each segment of a canonical target into the plain local path `PermanentRedirect` needs.

  ```csharp
  var oldPath = PermanentRedirectPaths.Normalize(context.Request.Path.Value, MaxPathLength);
  return oldPath is not null && moved.TryGetValue(oldPath, out var target) ? new PermanentRedirect(PermanentRedirectPaths.Encode(target)) : null;
  ```

- `MapImmutableFiles`: serves files whose content never changes under their name, such as uploads stored by content hash, from
  one folder at `{routePrefix}/{fileName}` (GET and HEAD). Only a plain file name (ASCII letters, digits, `.`, `-`, `_`, no
  leading dot) with an extension from the application's media type map, that the application's `isServed` callback approves
  (for example because published content uses it) and that exists in the folder is served; everything else is a 404 before the
  file system is touched. Answers carry the mapped media type, `Cache-Control: public, max-age=31536000, immutable`,
  `X-Content-Type-Options: nosniff`, `Last-Modified`, and range support.

  ```csharp
  app.MapImmutableFiles("/media", mediaFolder,
      new Dictionary<string, string> { [".jpg"] = "image/jpeg", [".png"] = "image/png", [".webp"] = "image/webp" },
      (context, fileName) => context.RequestServices.GetRequiredService<Gallery>().IsPublished(fileName, context.RequestAborted));
  ```

- `UseStatusCodePagesWithReExecuteExcept`: `UseStatusCodePagesWithReExecute` for every request except those under the given path
  prefixes (whole segments, ignoring case), whose answers stay as the endpoints wrote them, for example an API that answers with
  problem details while the site shows its error page. Call it on the application, not inside a `UseWhen` branch, which has no global
  route builder, so the re-executed request would not find the page.

  ```csharp
  app.UseStatusCodePagesWithReExecuteExcept("/not-found", createScopeForStatusCodePages: true, "/api");
  ```

- `UseErrorPages`: the error handling of a site with one page per status code. An unhandled exception is re-executed as
  `{prefix}/500` and an empty error response as `{prefix}/{status}`, each in a new service scope and with the original status code.
  The page runs as a GET, so a re-executed POST is not read as a form submission, and a HEAD stays a HEAD. After request
  localization, the page names the request's language in `Content-Language` again, which the exception handler had cleared. A
  direct request under the prefix or one of the hidden paths, such as the `/not-found` page a Blazor router needs, is not found.
  Routing matches a re-executed request with its original method, so the page's endpoint must accept every method (see
  `AllowOnlyGetAndHead` in `PandaBear.SharedKernel.Blazor.Site`). `ErrorPageKinds.Of(status)` names what the page tells the visitor:
  `NotFound` for 404, `Failure` for 408, 429 and every server error, and `RequestError` for any other client error.

  ```csharp
  app.UsePathRequestLocalization(languageTags);
  app.UseErrorPages("/error", "/not-found");
  ```

- `AddUnhandledExceptionHandler` and `AspNetCoreTelemetry`: an opt-in unhandled-exception handler and the names of the
  meter, counter, tags and log event identifier that it emits.
- `HostEnvironmentVariableNames.AspNetCoreEnvironment` and `HostEnvironmentVariableNames.DotNetEnvironment` for C#
  environment-variable lookups in web hosts. These constants name host integration inputs without choosing an
  environment or application policy. Their canonical ownership is registered in the
  [governed-literal catalog](../SharedKernel.Style.Analyzers/GovernedLiterals.txt).

- `UseShowPageAgain`: answers a stale form post to a statically rendered Razor component page with a redirect back to the page
  (see [Stale form posts](#stale-form-posts)).

## Related packages

The concerns that need extra dependencies live in their own packages:

| Need | Package | Namespace |
| --- | --- | --- |
| JWT bearer authentication, permission policies, claims helpers, antiforgery sign-out | [`PandaBear.SharedKernel.AspNetCore.Authentication`](../SharedKernel.AspNetCore.Authentication/README.md) | `SharedKernel.AspNetCore.Authentication` |
| Remote-IP fixed-window rate limiting | [`PandaBear.SharedKernel.AspNetCore.RateLimiting`](../SharedKernel.AspNetCore.RateLimiting/README.md) | `SharedKernel.AspNetCore.RateLimiting` |
| Culture path prefixes (`/pt/...`), request culture provider, redirect to the best culture | [`PandaBear.SharedKernel.AspNetCore.Localization`](../SharedKernel.AspNetCore.Localization/README.md) | `SharedKernel.AspNetCore.Localization` |
| `robots.txt` and sitemap XML | [`PandaBear.SharedKernel.AspNetCore.Seo`](../SharedKernel.AspNetCore.Seo/README.md) | `SharedKernel.AspNetCore.Seo` |
| Server-side, cookieless page views sent to the configured targets, such as a self-hosted Umami | [`PandaBear.SharedKernel.AspNetCore.WebAnalytics`](../SharedKernel.AspNetCore.WebAnalytics/README.md) | `SharedKernel.AspNetCore.WebAnalytics` |
| `Idempotency-Key` header and key-bound data protector | [`PandaBear.SharedKernel.Idempotency.AspNetCore`](../SharedKernel.Idempotency.AspNetCore/README.md) | `SharedKernel.Idempotency.AspNetCore` |

## Install

```sh
dotnet add package PandaBear.SharedKernel.AspNetCore
```

```csharp
using SharedKernel.AspNetCore;

builder.Services.AddUnhandledExceptionHandler();
builder.Services.AddConfiguredTrustedForwardedHeaders(builder.Configuration);

var app = builder.Build();
app.UseExceptionHandler();
app.UseSecurityHeaders(contentSecurityPolicy: "default-src 'self'");
```

## Client address trust

A feature keyed on the client address, such as a remote-address rate-limit policy, is only as good as
`HttpContext.Connection.RemoteIpAddress`. Without a trusted reverse proxy, forwarded headers are accepted from loopback only, so
behind a reverse proxy every client appears with the proxy's address and shares one partition. The host cannot tell that
apart from clients that really connect directly, so it has to be told.

`AddConfiguredTrustedForwardedHeaders` reads these settings from its configuration section (`Security:ForwardedHeaders` for the
builder overload):

| Setting | Default | Meaning |
| --- | --- | --- |
| `KnownProxies:N` | none | Addresses of the reverse proxies allowed to supply the client address |
| `KnownNetworks:N` | none | Networks of such reverse proxies, in CIDR notation |
| `ForwardLimit` | the number of `KnownProxies`, else the framework default | How many forwarded hops are read |
| `DirectClientConnections` | `false` | `true` states that clients connect to this host directly, with no reverse proxy in front |

It also registers a startup check (`AddClientAddressTrustValidation`). Outside Development the host fails to start with
`OptionsValidationException`, naming the dependent features, when all of these hold:

- at least one feature depends on the client address: a SharedKernel remote-address rate-limit policy, a policy declared with
  `DeclareRemoteAddressPolicy`, or a name the host added to `ClientAddressTrustOptions.Consumers`;
- neither `KnownProxies` nor `KnownNetworks` has an entry (`ClientAddressTrustOptions.TrustedProxyConfigured` is `false`);
- `DirectClientConnections` is not `true`.

A host with no such feature, and any host in Development, starts without this check. The check does not change how forwarded headers are
processed: `DirectClientConnections` only records the decision. A host that configures `ForwardedHeadersOptions` in code sets
`ClientAddressTrustOptions.TrustedProxyConfigured` itself:

```csharp
builder.Services.AddClientAddressTrustValidation();
builder.Services.Configure<ClientAddressTrustOptions>(options =>
{
    options.TrustedProxyConfigured = true;   // the host trusts its reverse proxies in code
    options.Consumers.Add("visit-log");      // a host-owned feature keyed on the client address
});
```

The official guidance on trusting only known proxies is in
[Configure ASP.NET Core to work with proxy servers and load balancers](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer).

## Explicit allowed hosts

The ASP.NET Core host filter accepts every `Host` header until `AllowedHosts` lists the host names, so a host that builds
absolute links, redirects or cache keys from the header trusts whatever a client sends. `RequireExplicitAllowedHosts` makes
that a decision instead of a default:

```csharp
builder.RequireExplicitAllowedHosts();
```

| Setting | Default | Meaning |
| --- | --- | --- |
| `AllowedHosts` | none | Semicolon-separated host names the host filter accepts, for example `site.example.test;*.site.example.test` |
| `Security:HostFiltering:AllowAnyHost` | `false` | `true` states that another component validates the `Host` header before requests reach this host |

Outside Development the host fails to start with `OptionsValidationException` when either of these holds:

- `AllowedHosts` is missing, empty or contains `*`, `0.0.0.0` or `[::]`, and `Security:HostFiltering:AllowAnyHost` is not `true`;
- `Security:HostFiltering:AllowAnyHost` is neither `true` nor `false`.

A host in Development starts without this check. The check validates `HostFilteringOptions`, which the web host defaults fill from
`AllowedHosts`, and does not change how the filter works: `AllowAnyHost` only records the decision. The setting names are the
constants `ExplicitAllowedHostsExtensions.AllowedHostsKey` and `ExplicitAllowedHostsExtensions.AllowAnyHostKey`.

The official guidance is in
[Host filtering in ASP.NET Core](https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/host-filtering).

## Error and security telemetry

Opt in with `services.AddUnhandledExceptionHandler()` (and `app.UseExceptionHandler()`) for a
`traceId`-only RFC 9457 error body plus one log event and the `sharedkernel.aspnetcore.unhandled_exceptions` counter. Bounded JWT bearer
failure, challenge and forbidden events come from `AddAuthenticationEventTelemetry()` in the Authentication package and
rate-limit rejections from `AddRateLimitEventTelemetry()` in the RateLimiting package. Exception messages, tokens and
claims never reach the response, log or metric tags. See
[ASP.NET Core error and security telemetry](../../../docs/aspnetcore-error-and-security-telemetry.md) for names, tags
and alerting guidance.

## API request limits

`webHost.ConfigureApiRequestLimits()` sets Kestrel limits for an API host that accepts uploads: an 8 MiB request body, a minimum
request rate of 1024 bytes per second after a 5-second grace, 30 seconds for the request headers and 130 seconds keep-alive. Pass a
delegate to change any of them (`ApiRequestLimitsOptions`). `services.AddMultipartUploadTimeout(timeout)`
adds the `ApiRequestLimits.MultipartUploadTimeoutPolicy` request-timeout policy for endpoints that take longer, and
`app.UseApiRequestTimeouts()` adds the middleware that enforces it. `HttpMaintenanceConfiguration` names the planned-maintenance switch
that `SharedKernel.ServiceDefaults` and an AppHost share.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AspNetCore`. C# namespace: `SharedKernel.AspNetCore`. Assembly/project identity: `SharedKernel.AspNetCore`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## Forward resolved visitor identity

Opt an individual downstream client into `AddForwardedClientIp()` when the receiving service
explicitly trusts this application's proxy address:

```csharp
builder.AddConfiguredTrustedForwardedHeaders();
builder.Services.AddHttpClient<IPublicCatalogClient, PublicCatalogClient>()
    .AddForwardedClientIp();
```

Run inbound forwarded-header middleware before endpoints call the client. The handler reads the
current resolved `HttpContext.Connection.RemoteIpAddress` on every send, overwrites outgoing
`X-Forwarded-For`, and never copies raw incoming forwarding headers. IPv4-mapped IPv6 addresses
are normalized to IPv4. Without a current HTTP request or remote address, stale outgoing forwarding
is removed and the downstream service retains its bounded peer-IP policy.

The receiving service must independently configure its trusted proxy addresses/networks and run
forwarded-header middleware before rate limiting. This helper does not authenticate a service,
trust arbitrary peers, set policy budgets, or change other HTTP clients. Keep visitor admission,
aggregate capacity limits, and treatment of per-visitor quota responses in the consuming application.

## Implicit form binding deadlines

Call `app.UseFormBindingDeadline()` after routing and `app.UseRequestTimeouts()`. It forwards an
active request cancellation token to body reads for endpoints with form options metadata, such
as `RequestFormLimitsAttribute`. The host still registers request timeouts and sets the endpoint's
deadline, request size limits, and timeout response. The body stream remains owned by the host.

## Stale form posts

A statically rendered Blazor form can be posted after its page went stale: the antiforgery token expired, or the form is no longer on
the page, for example after a double click. Blazor answers with a 400 without a body, and the user loses the page. `UseShowPageAgain`
turns that answer into a 303 to the same path and query, so the browser gets the page as it is now. The post is never run.

```csharp
app.UseExceptionHandler("/error", createScopeForErrors: true);
app.UseStatusCodePagesWithReExecuteExcept("/not-found", createScopeForStatusCodePages: true, "/api");
app.UseSecurityHeaders(options => options.ContentSecurityPolicy = "default-src 'self'");
app.UseShowPageAgain();
app.UseAntiforgery();
app.MapRazorComponents<App>();
```

Order matters. Call it after `UseExceptionHandler` and the status-code pages: it then changes the 400 before the status-code pages
see it, so they do not show an error page for it, and an exception of a page still reaches the exception handler. Call it after
`UseSecurityHeaders` so the redirect carries the headers too, and before `UseAntiforgery` and the endpoints.

Only this case is changed: a POST with a form body to a Razor component endpoint whose 400 has no body. The 400 of an API endpoint,
a 400 with a body and every other status stay as they are. In the Development environment Blazor writes an explanation into the 400,
so there the answer stays and you can read it. The redirect goes to the path base, path and query of the request, never to another
site; a request path that a browser would read as another host, such as `//example.org`, keeps its 400.
