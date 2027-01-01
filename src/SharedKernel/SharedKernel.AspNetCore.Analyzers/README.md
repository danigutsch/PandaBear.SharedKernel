# SharedKernel ASP.NET Core analyzers

Reference `PandaBear.SharedKernel.AspNetCore.Analyzers` privately in projects that register Minimal API routes
or that host a service of a repository with several services.

| Rule | Default | Purpose |
| --- | --- | --- |
| `SKASPNET001` | Warning | Annotate intentional Minimal API runtime binding. |
| `SKASPNET002` | Warning; requires catalog | A service must not call another service of the repository over ordinary HTTP. |
| `SKASPNET003` | Warning; requires catalog | Correct an unusable row of the service-boundary catalog. |

## SKASPNET001

Use the Request Delegate Generator for routes intended for trimming or Native AOT.

`SKASPNET001` reports named endpoint mapping methods that call an annotated framework overload through runtime
binding and lack the corresponding trimming or dynamic-code annotations. It resolves the effective method after
interceptors, so source-generated route bindings use their own annotation contract.

Test code is not reported. Prefer a route handler shape that RDG can generate. Put reviewed runtime fallbacks in named mapping methods.
Use the companion code fix to add the missing `RequiresDynamicCode` or `RequiresUnreferencedCode` attributes.
These attributes document the caller’s compatibility obligation.

## SKASPNET002

`SKASPNET002` reports ordinary HTTP communication from one service of a repository to another. Services that
keep this boundary communicate through a versioned integration event, explicitly approved gRPC, or an in-process
module call. The rule knows the services only from a catalog, so it reports nothing in a project without one, and
nothing in a project whose assembly belongs to no catalogued service, such as a web front end, a test project or
an application host.

### Catalog

Pass a file named `ServiceBoundaries.txt` (any folder, any letter case) to the compiler as an additional file of
every service project. Several such files of one project are read as one catalog.

```xml
<ItemGroup>
    <AdditionalFiles Include="$(MSBuildThisFileDirectory)ServiceBoundaries.txt" />
</ItemGroup>
```

Each row is `service | kind | value`. Blank lines and lines that start with `#` are ignored. The service
identifier is any text without `|`; rows with the same identifier describe one service, and a catalog can hold
any number of services.

```text
# service | kind              | value
orders    | name              | Orders API
orders    | assembly          | Contoso.Orders.Api
orders    | resource          | orders-api
orders    | resource-constant | Contoso.Resources.ResourceNames.OrdersApi
orders    | client-namespace  | Contoso.Orders.Contracts.Http

billing   | name              | Billing API
billing   | assembly          | Contoso.Billing.Api
billing   | resource          | billing-api
billing   | resource-constant | Contoso.Resources.ResourceNames.BillingApi
billing   | client-namespace  | Contoso.Billing.Contracts.Http
billing   | client-type       | Contoso.Invoicing.IInvoicingApiClient
```

| Kind | Value | Rows per service |
| --- | --- | --- |
| `name` | The name of the service in messages; the identifier when omitted. | At most one |
| `assembly` | The exact assembly name of a project of the service. The rule runs in these projects only. | Any number |
| `resource` | A resource name: the host of a service-discovery or other absolute URI, and the name of a named HTTP client. The first row is the primary resource, which messages show. | Any number |
| `resource-constant` | A fully qualified field that holds a resource name, such as an Aspire resource-name constant. Needs a `resource` row. | Any number |
| `client-namespace` | A namespace whose types, and those of its child namespaces, are typed HTTP clients of the service. | Any number |
| `client-type` | A fully qualified type, nested types included, that is a typed HTTP client of the service, for a client outside such a namespace. An exact type wins over a namespace. | Any number |

A value belongs to one service: an assembly, a resource (compared without case), a constant, a namespace or a type
that is declared twice is an error, also when both rows name the same service.

### What is reported

In a project of service A, each of these that names service B is reported, at the expression that names it or, for a
typed client, at the registration:

- `AddHttpClient` registrations of `Microsoft.Extensions.DependencyInjection`: a client name, a typed client or
  implementation type, and a `BaseAddress` assigned in the configuration callback.
- `IHttpClientFactory.CreateClient(name)`.
- Requests through `HttpClient` and its JSON extensions (`GetFromJsonAsync`, `GetFromJsonAsAsyncEnumerable`,
  `PostAsJsonAsync`, `PutAsJsonAsync`, `PatchAsJsonAsync`, `DeleteFromJsonAsync`): a `requestUri` argument or an
  `HttpRequestMessage`, whose URI comes from its constructor, its initializer or a later assignment.
- Assignments, `??=` included, to `HttpClient.BaseAddress` and `HttpRequestMessage.RequestUri`.

A destination that names the project's own service is never reported.

The rule resolves only what the code decides:

- An absolute URI names a service by the host of its authority, without regard to scheme (`https+http://billing-api`,
  `https://billing-api/v1`) or letter case. A resource name in a path, query or fragment is not a destination, and
  neither is a relative URI.
- A client name names a service only when it equals a resource name exactly, letter case included.
- A catalogued resource constant counts in client names and base addresses. In a request URI it counts only inside
  an absolute authority. A field that is not a compile-time constant stands for the primary resource of its service.
- Constants, concatenation and interpolation are followed part by part; an aligned or formatted interpolation is
  not. A local is followed to its declaration or to the last unconditional assignment before the use.
- `new Uri(baseUri, relative)` keeps the base authority only when the relative part is decidedly relative; an
  absolute or network-path (`//host`) part replaces it, and `UriKind.Relative` never names a service.
- A conditional or `??` expression with a constant condition, or a decidedly null or non-null left side, follows
  the branch that runs. Otherwise either branch can name the destination, and another service is preferred over
  the project's own.
- Assigning `RequestUri` through the request or a definite alias of it, a cast included, replaces the earlier
  destination of that request.

The rule does not guess. A value from configuration or a parameter, a local assigned in a branch or a loop or
passed by `ref` or `out`, a self-referential assignment, and an unknown `UriKind` leave the destination
unresolved, and nothing is reported. Types that only share a name with the framework HTTP types, health checks,
telemetry endpoints, gRPC channels and message publishers are not HTTP client calls. Generated code is not
analyzed. No code fix is offered, because the remedy is a design change.

`SKASPNET002` and `SKASPNET003` are not configurable: a `#pragma warning disable`, a `NoWarn`, a rule set, and an
`.editorconfig` or global config severity do not hide them, and the build keeps reporting them as warnings. Fix the call
or change the catalog, which is reviewed like any architecture change. The compiler still honours a `SuppressMessage`
attribute for a rule that is not configurable, so a repository enforces the rule with `repo verify-analyzer-policy`, which
rejects a `SuppressMessage`, a disabled analyzer run, an excluded analyzer package asset, a missing catalog and generated
code that hides a call (see the RepoConfig tool README).

## SKASPNET003

`SKASPNET003` reports each row of `ServiceBoundaries.txt` that cannot be used, on the line of that row: a row
without exactly three non-empty cells, an unknown kind, a `resource` that is not a host name, a
`resource-constant`, `client-namespace` or `client-type` that is not a qualified C# name, a value or a `name`
declared twice, a `resource-constant` of a service without a `resource` row, and a catalog file that cannot be
read. While any row is reported, `SKASPNET002` reports nothing, so fix the catalog first. Kinds are written in
lower case.
