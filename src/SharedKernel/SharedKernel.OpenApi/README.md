# SharedKernel.OpenApi

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Reusable OpenAPI helpers for API projects in this repository.

Current scope:

- define boundary-specific OpenAPI document registrations
- document optimistic concurrency: `WithIfMatchPrecondition()` adds a required `If-Match` header and the 400, 412 and 428 problem
  responses to a write, and `WithEntityTagResponseHeader()` adds the required `ETag` header to a read's 200 response. Both work on an
  endpoint or a route group and take an optional description. An operation that creates or updates uses
  `WithIfMatchPrecondition(required: false)`: a client has no entity tag for a resource that does not exist. `IfMatchCondition` in `PandaBear.SharedKernel.HttpCaching.AspNetCore`
  implements the matching behavior.
- recognize build-time document generation: `OpenApiGenerationMode.IsEnabled` is true only in the `OpenApiGeneration`
  host environment (`OpenApiGenerationMode.HostEnvironmentName`) inside the `GetDocument.Insider` process that
  `Microsoft.Extensions.ApiDescription.Server` starts

Non-goals:

- generic API-project abstractions unrelated to OpenAPI
- application-specific route-group extension methods

Usage:

- keep reusable OpenAPI registration and generation helpers here
- keep application-specific document lists close to the consuming API project

## Build-time generation environment

The package ships `buildTransitive/PandaBear.SharedKernel.OpenApi.props`, which sets the .NET 11
`OpenApiGenerationEnvironment` MSBuild property to `OpenApiGeneration` when the project has not set it. A project that
references the package directly or through another package or project starts build-time OpenAPI document generation in
that environment, whether the build runs through `dotnet ci openapi` or directly. Set the property in the project file or
`Directory.Build.props` to use another environment; generation mode is then off.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.OpenApi`. C# namespace: `SharedKernel.OpenApi`. Assembly/project identity: `SharedKernel.OpenApi`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
