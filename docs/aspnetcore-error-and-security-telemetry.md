# ASP.NET Core error and security telemetry

Three opt-in registrations make unexpected errors and security events observable without exposing
exception text, tokens or claims. Each lives in the package that owns its concern and has that package's meter. Packages remain preview (prerelease). Nothing here is on by default.

| Registration | Package | Meter and namespace |
| --- | --- | --- |
| `AddUnhandledExceptionHandler` | `PandaBear.SharedKernel.AspNetCore` | `SharedKernel.AspNetCore` |
| `AddAuthenticationEventTelemetry` | `PandaBear.SharedKernel.AspNetCore.Authentication` | `SharedKernel.AspNetCore.Authentication` |
| `AddRateLimitEventTelemetry` | `PandaBear.SharedKernel.AspNetCore.RateLimiting` | `SharedKernel.AspNetCore.RateLimiting` |

## Register

```csharp
builder.Services.AddUnhandledExceptionHandler();       // IExceptionHandler + ProblemDetails + counter
builder.Services.AddAuthenticationEventTelemetry();    // JwtBearer events
builder.Services.AddRateLimitEventTelemetry();         // rate-limit rejections

var app = builder.Build();
app.UseExceptionHandler();                             // required so the framework calls the handler
```

Export the meters with `metrics.AddInstrumentation()` from `SharedKernel.Observability`, whose `SharedKernel.*` pattern covers them, or
by adding each meter name: `AspNetCoreTelemetry.MeterName`, `AuthenticationTelemetry.MeterName` and `RateLimitingTelemetry.MeterName`. The
[telemetry standard](telemetry.md) lists every SharedKernel name.

`AddAuthenticationEventTelemetry` wraps, after all other configuration, the `JwtBearerEvents` of every
scheme, and `AddRateLimitEventTelemetry` wraps `RateLimiterOptions.OnRejected`. Existing handlers keep running
after the report, and the existing `AddApiSecurity`, `AddApiBearerAuthentication` and
`AddRemoteIpFixedWindowPolicy` helpers are unchanged. These two registrations replace the former single
`AddSecurityEventTelemetry()`, which required both the JWT bearer and rate-limiting dependencies.

Not instrumented, by design: a scheme that sets `EventsType`; a `JwtBearerEvents` subclass that overrides the
virtual methods (`AuthenticationFailed`, `Challenge`, `Forbidden`) without calling the base, because the wrapper
sits on the `OnAuthenticationFailed`, `OnChallenge` and `OnForbidden` delegates; and rate limiting configured only
through the `UseRateLimiter(RateLimiterOptions)` overload, because that options instance never passes through
dependency injection. Use `AddRateLimiter` for the limiter you want counted. A `JwtBearerEvents` instance shared by
several schemes is wrapped once and reports the scheme that raised each event.

### Telemetry never breaks the host

Every report call is contained. A failing logger, meter factory or metric listener cannot stop the request, the
host's own JwtBearer handler, its own `OnRejected` callback or the problem response. The failure is written to
standard error as one line holding only the exception type name (and breaks into an attached debugger), never its
message, a token or a claim. Reports run before the host's own handler.

## Unhandled exceptions

Register the handler in API hosts only. It is a separate opt-in registration and is not part of any
default or service-defaults entry point. Registered `IExceptionHandler` instances run before the
`UseExceptionHandler("/Error")` page, so a UI host that renders an error page must not register it; such a
host can still call `UnhandledExceptionReporter.Report` from its own error endpoint. The route template is
read from `IExceptionHandlerFeature.Endpoint`, because the exception middleware clears the request endpoint.

The handler answers `500` with an RFC 9457 `application/problem+json` body (`status`, `title`, `type`,
`traceId`) and never includes the exception message, type or stack. It logs one record per exception and
counts it. `traceId` is the current `Activity.Id` (a W3C `traceparent`-style value such as
`00-<trace-id>-<span-id>-01`), or the request's `TraceIdentifier` when there is no activity.
A client that accepts only another format, such as a browser that navigates to a failing URL and sends only `text/html`, still
receives the same body as `application/problem+json`, after the host's `CustomizeProblemDetails`.

What it does not count:

- A cancellation caused by the client aborting the request: the handler returns `false`.
- A `ConnectionResetException`, alone or inside another exception, such as a request body read that fails because the client
  reset the connection: the handler returns `false`. Kestrel cancels the request token on another thread, so the read can
  fail before the token fires, and the exception itself is the sign that the client went away.
- A `BadHttpRequestException` (Kestrel 400, 413, 431 and similar; its `StatusCode` defaults to 400): this is a
  client error. The handler answers with that exception's own status and a generic problem body, and does not log
  or count it as an unhandled server exception.
- An exception thrown after the response started. The framework's exception middleware never calls handlers in that
  case (`ExceptionHandlerMiddlewareImpl.HandleException` in dotnet/aspnetcore, `src/Middleware/Diagnostics/src/ExceptionHandler`,
  checked at commit `e7c22bdd723c71fa0cf9269666541bc4406e2136`: when `Response.HasStarted` it logs, records its own
  metric and rethrows without calling any `IExceptionHandler`). To count a streaming or late failure, call
  `UnhandledExceptionReporter.Report(httpContext, exception, handled: false)` from your own `catch`.

`AddUnhandledExceptionHandler` also calls `AddProblemDetails()`, a global registration: it makes the status-code and
exception middleware write problem details for every endpoint of the host, not only this handler's responses. Review
that before enabling it in a host that already customizes its error bodies.

A host that must keep its own error body, for example the title of its existing `400` answer, does not need another
handler. The handler writes through `IProblemDetailsService`, so the host's own `AddProblemDetails` configuration applies
to its bodies. Set `ProblemDetailsOptions.CustomizeProblemDetails` to change the `title`, remove the `type`, or remove the
`traceId` extension; the status code, the logging and the counter do not change.

`CustomizeProblemDetails` runs for every problem details body of the host, not only the handler's: the `404` or `409` of an
endpoint that returns `Results.Problem` goes through it too. A condition on the status alone, such as `Status < 500`, therefore
retitles those answers as well. Test for the exception the handler is answering instead, which the exception middleware exposes
through `IExceptionHandlerFeature`:

```csharp
builder.Services.AddUnhandledExceptionHandler();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    if (context.HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error is BadHttpRequestException)
    {
        context.ProblemDetails.Title = "The request could not be read.";
        context.ProblemDetails.Type = null;
        context.ProblemDetails.Extensions.Remove("traceId");
    }
});
```

| Signal | Name | Values |
| --- | --- | --- |
| Log event | `EventId` 4001 `UnhandledException`, Error | `ErrorType` (full exception type name), `RouteTemplate`, `StatusCode`, `TraceId`; no exception object |
| Counter | `sharedkernel.aspnetcore.unhandled_exceptions` | `error.type` (full exception type name, with `AggregateException` and `TargetInvocationException` unwrapped to their first inner exception), `http.route` (matched pattern or `unmatched`), `sharedkernel.aspnetcore.handled` (bool) |

Another component can report with the same series. Resolve `UnhandledExceptionReporter` and call
`Report(exception, routeTemplate, statusCode, traceId, handled: true)`, for example from a Blazor circuit
error handler. `routeTemplate` must be a route template such as `/orders/{id}`, never a URL: a query string or
fragment is dropped, and a blank value, a value that looks like a URI (contains a scheme) or one longer than 256
characters is reported as `unmatched`, so a caller mistake cannot leak a path, token or unbounded label values.

## Authentication and rate limiting

| Signal | Name | Values |
| --- | --- | --- |
| Log event | `EventId` 4501 `AuthenticationEvent`, Warning (Information for a `challenge` with `missing_token`, which is routine anonymous traffic) | `SecurityEvent`, `Reason`, `Scheme`, `RouteTemplate`, `TraceId` |
| Counter | `sharedkernel.aspnetcore.authentication.events` | `sharedkernel.aspnetcore.authentication.event` = `authentication_failed`, `challenge`, `forbidden`; `sharedkernel.aspnetcore.authentication.reason`; `sharedkernel.aspnetcore.authentication.scheme` |
| Log event | `EventId` 4404 `RateLimitRejection`, Warning | `Policy`, `StatusCode`, `RouteTemplate`, `TraceId` |
| Counter | `sharedkernel.aspnetcore.rate_limit.rejections` | `sharedkernel.aspnetcore.rate_limit.policy` (the endpoint's `EnableRateLimiting` name, else `none`) |

The `sharedkernel.aspnetcore.rate_limit.policy` label comes from the matched endpoint's metadata. A rejection by a global limiter (`GlobalLimiter`) has no
policy of its own: it is labelled `none`, or with the endpoint's policy name when the endpoint also carries one, so the label
cannot distinguish the two. `sharedkernel.aspnetcore.authentication.scheme` is the authentication scheme that raised the event.

`sharedkernel.aspnetcore.authentication.reason` is one of `missing_token`, `token_expired`, `token_not_yet_valid`, `invalid_signature`,
`signing_key_not_found`, `invalid_audience`, `invalid_issuer`, `malformed_token`, `invalid_token`,
`authentication_error` or, for `forbidden`, `insufficient_permission`. Tokens, claims, client addresses
and exception messages are never logged or used as tags. A request with an invalid token raises both
`authentication_failed` and `challenge`; alert on one event value, not the sum.

## Alerting

This repository ships no alert rules; the service owner chooses thresholds, routing and severity. Useful signals:

- Error rate: the ratio of 5xx responses to all responses, from your HTTP server metrics.
- New failure mode: an `error.type` series on `sharedkernel.aspnetcore.unhandled_exceptions` that was absent during the previous baseline
  window. A counter series does not exist until its first increment, so a new series starts at 1 and `increase()` or
  `rate()` never sees it. Test for series presence (`max_over_time(...)` combined with `unless` and `offset`) instead.
- Authentication failures: `sharedkernel.aspnetcore.authentication.events` with the event `authentication_failed` against a historical
  baseline plus a floor, so a single failure on a quiet service does not alert.
- Rate limiting: sustained `sharedkernel.aspnetcore.rate_limit.rejections` for one policy.

Metric names assume an OpenTelemetry-to-Prometheus export that keeps the instrument name and the tags. Exporters
differ (suffixes, unit handling, rewritten dots), so query your backend for the stored names before writing a rule.
These rules have not been run against a real Prometheus or `vmalert`; check yours with `promtool check rules` or
`vmalert -dryRun` and test them on your own data.
