# SharedKernel C# namespaces

Date: 2026-11-24. Status: accepted.

## Decision

C# namespaces are `SharedKernel.*`, the same name as the project and assembly, without a company prefix. Package IDs keep
`PandaBear.SharedKernel.*`, including the lower-case `pandabear.sharedkernel.*` forms, because a registry needs an ID that no other
publisher owns. Assembly and project names, tool command names, the `PandaBear` company metadata and the repository name are unchanged.
The `*.Abstractions` projects share their parent's namespace, as Microsoft.Extensions does, and `SharedKernel.Testing.Xunit` declares
`SharedKernel.Testing`. A repository convention test rejects a `PandaBear` namespace in `src/`.

## Rejected alternative

`PandaBear.*` namespaces, the `<Company>.<Product>` form of the
[.NET namespace guidelines](https://learn.microsoft.com/dotnet/standard/design-guidelines/names-of-namespaces). Namespaces would differ
from assembly names, so tooling would have to map one to the other, and log categories, which are type names, would not match the
`SharedKernel` prefix that telemetry names and runtime identifiers use.

## Cost

- The namespace departs from the .NET guideline, and a generic `SharedKernel` name can collide with another library's namespace.
