# SharedKernel.AspNetCore.Authentication

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

JWT bearer API authentication, permission-based authorization, subject-claim helpers, an antiforgery-protected
sign-out endpoint and authentication-event telemetry for ASP.NET Core. This is the only SharedKernel ASP.NET Core
package that depends on `Microsoft.AspNetCore.Authentication.JwtBearer`.

The package does not define application policy names, roles, claims, or token lifetimes. Each consuming
application owns those decisions and passes them in explicitly.

## What is inside

- `AddApiSecurity`, `AddApiBearerAuthentication`, `AddApiAuthorization` and `UseApiSecurity`: JWT bearer setup from the
  `Authentication:Authority` / `Authentication:Issuer` configuration keys, with a permission table per role.
- `ApiBearerScheme`: a host that co-hosts modules with different API audiences passes one value per audience. Each scheme
  accepts only tokens for its single audience and maps roles with its own permission table; names and audiences must be
  unique. No scheme authenticates by default: every protected route's policy must name its scheme with
  `AddAuthenticationSchemes(name)`, and the fallback policy rejects a route that does not.
- `AddRolePermissions(configuration, sectionName, defaults)`: returns the role to permission map from configuration, or the default map.
  See [Role permissions from configuration](#role-permissions-from-configuration).
- `ApiAuthenticationDefaults`: configuration keys and provider-neutral claim types.
- `AddPermissionPolicies(permissions, authenticationScheme)`: one policy per permission, named like the permission, that requires the
  permission claim and, when given, authenticates with that scheme. A repeated or blank permission is refused.
- `AuthorizationPolicyBuilderExtensions.RequirePermission` and `ClaimsPrincipalExtensions.GetSubjectId`. The subject
  helper returns the opaque subject of a validated principal; missing or blank subjects return null, and name
  identifiers, email and display names are never fallback audit IDs.
- The fallback policy admits every authenticated caller, so an endpoint mapped without a permission is open to all of them.
  `ShouldNamePermissionOnEveryEndpoint` of [`SharedKernel.Testing.AspNetCore`](../SharedKernel.Testing.AspNetCore/README.md#endpoint-permissions)
  fails a test for such endpoints.
- `MapAntiforgeryProtectedSignOut`: an antiforgery-protected sign-out endpoint for a local and a remote scheme.
- `AddAuthenticationEventTelemetry`: bounded log and metric events for JWT bearer failures, challenges and forbidden
  results, under the names in `AuthenticationTelemetry`. Tokens, claims and exception messages never reach logs or metric tags. See
  [ASP.NET Core error and security telemetry](../../../docs/aspnetcore-error-and-security-telemetry.md).

## Install

```sh
dotnet add package PandaBear.SharedKernel.AspNetCore.Authentication
```

```csharp
using SharedKernel.AspNetCore.Authentication;

builder.Services.AddApiSecurity(
    builder.Configuration,
    builder.Environment,
    audience: "orders-api",
    permissionsByRole: new Dictionary<string, IReadOnlyCollection<string>>
    {
        ["admin"] = ["orders.read", "orders.write"],
    });
builder.Services.AddAuthenticationEventTelemetry();

var app = builder.Build();
app.UseApiSecurity();
```

## Role permissions from configuration

`AddRolePermissions` lets a deployment decide which role holds which permission. It returns the map to pass to `AddApiSecurity` or to an
`ApiBearerScheme`:

```csharp
builder.Services.AddApiSecurity(
        builder.Configuration,
        builder.Environment,
        audience: "orders-api",
        permissionsByRole: builder.Services.AddRolePermissions(
            builder.Configuration,
            sectionName: "Orders:RolePermissions",
            defaults: new Dictionary<string, IReadOnlyCollection<string>>
            {
                ["admin"] = ["orders.read", "orders.write"],
                ["reader"] = ["orders.read"],
            }))
    .AddPermissionPolicies(["orders.read", "orders.write"]);
```

Each child of the section is a role and holds the list of its permissions:

```json
{
  "Orders": {
    "RolePermissions": {
      "admin": ["orders.read", "orders.write"],
      "auditor": ["orders.read"]
    }
  }
}
```

The same map as environment variables, one variable per permission:

```sh
Orders__RolePermissions__admin__0=orders.read
Orders__RolePermissions__admin__1=orders.write
Orders__RolePermissions__auditor__0=orders.read
```

- The default map applies when the section is absent or an empty object. A configured map replaces it as a whole: in the example, `reader`
  holds nothing.
- The default map must contain every permission that the application defines, because a configured map is checked against it.
- Role and permission names are compared ordinally, so they are case-sensitive. A role with an empty list (`[]`) holds no permission. A role
  name cannot contain `:`, which separates configuration keys.
- Configuration sources merge key by key before the map is read. A role or a list entry that a later source leaves out keeps the value of
  an earlier source, so write the whole map in one source.
- The map is read once, at registration. A configuration change takes effect when the host restarts.

The host fails to start with an `OptionsValidationException` that lists every problem of a configured map:

| Problem | Message |
| --- | --- |
| A role grants a permission that the default map does not contain | `Orders:RolePermissions:auditor grants the unknown permission 'orders.raed'.` |
| No role holds a permission of the default map | `Orders:RolePermissions grants 'orders.write' to no role.` |
| A role holds one text instead of a list, even the name of one permission | `Orders:RolePermissions:auditor holds one text instead of a list. Write each permission as an entry, such as Orders:RolePermissions:auditor:0.` |

A host with several bearer schemes calls `AddRolePermissions` once per scheme, each with its own section and defaults. Every map is validated.

## Privacy catalog

`services.AddAntiforgeryProtectedSignOut()` registers antiforgery and declares its cookie family (`.AspNetCore.Antiforgery.*`) in the
application's `PrivacyCatalog` (`PandaBear.SharedKernel.Privacy`) as a strictly necessary, first-party session cookie. Call it when the
application maps `MapAntiforgeryProtectedSignOut`. The JWT bearer API authentication sets no cookie and declares nothing.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AspNetCore.Authentication`. C# namespace: `SharedKernel.AspNetCore.Authentication`.
Assembly/project identity: `SharedKernel.AspNetCore.Authentication`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured
local/private feed. This README does not imply availability on nuget.org.
