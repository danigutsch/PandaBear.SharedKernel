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
[.NET namespace guidelines](https://learn.microsoft.com/dotnet/standard/design-guidelines/names-of-namespaces). The repository used them
from 2026-10-20 until this record reversed them. Namespaces then differed from assembly names, so tooling had to map one to the other, and
log categories, which are type names, did not match the `SharedKernel` prefix that telemetry names and runtime identifiers already use.

## Cost

- The namespace departs from the .NET guideline, and a generic `SharedKernel` name can collide with another library's namespace.
- The change from `PandaBear.*` was source-breaking. Consumers adopt it in one step: replace `using PandaBear.` with `using SharedKernel.`
  and `global::PandaBear.` with `global::SharedKernel.`, and update any other qualified name. Public API baselines record it, and the
  Conventional Commit history marks it as breaking.
- The three persisted Data Protection purposes in `SharedKernel.AspNetCore.Authentication.Bff` keep their established `PandaBear.*`
  values, so replicas share tickets and tokens across the change when they use the same key ring, application name and cache keys.
