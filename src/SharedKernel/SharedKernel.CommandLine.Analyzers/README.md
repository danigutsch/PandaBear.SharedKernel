# SharedKernel.CommandLine.Analyzers

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Roslyn analyzers that keep a command-line tool executable a thin wrapper over libraries. The package has no
runtime dependency and does not require `PandaBear.SharedKernel.CommandLine`.

## Purpose

A thin tool parses arguments, loads its configuration, composes dependencies, writes output, and selects an exit code.
Everything else (clients, parsing, planning, validation, rendering) lives in a library, where it is tested and reused
without the executable.

Referencing the package is the opt-in. Without further configuration both rules apply to every project that receives
the reference, so reference it only from the projects that must stay thin wrappers.

```xml
<ItemGroup>
    <PackageReference Include="PandaBear.SharedKernel.CommandLine.Analyzers" PrivateAssets="all" />
</ItemGroup>
```

To reference it from every project, for example in `Directory.Build.props`, also make the `PackAsTool` property visible to
the compiler. Both rules then apply only to projects that set `PackAsTool` to `true`; libraries, tests, benchmarks and
other executables are not checked.

```xml
<ItemGroup>
    <PackageReference Include="PandaBear.SharedKernel.CommandLine.Analyzers" PrivateAssets="all" />
    <CompilerVisibleProperty Include="PackAsTool" />
</ItemGroup>
```

A tool that still holds its own implementation does not reference the package until that implementation has moved.

## Diagnostics

| ID | Default severity | Purpose |
| --- | --- | --- |
| `SKCLI001` | Warning | The tool sends an HTTP request itself instead of calling a client in a library. |
| `SKCLI002` | Warning | The tool executable declares a type that is neither its entry point nor part of its command line. |

### SKCLI001

Reported on a call that sends an HTTP request:

- `HttpClient.GetAsync`, `GetByteArrayAsync`, `GetStreamAsync`, `GetStringAsync`, `PostAsync`, `PutAsync`, `PatchAsync`,
  `DeleteAsync`, `Send`, and `SendAsync`;
- `HttpMessageInvoker.Send` and `SendAsync`, also through a derived type or an override;
- every `System.Net.Http.Json.HttpClientJsonExtensions` method, such as `GetFromJsonAsync` and `PostAsJsonAsync`.

```csharp
var text = await http.GetStringAsync("/items");   // SKCLI001
var items = await client.ReadItems(http);         // fine: the library client sends the request
```

Not reported: creating, configuring, and disposing an `HttpClient` or a handler for composition (`new HttpClient()`,
`BaseAddress`, `DefaultRequestHeaders`, `CancelPendingRequests`, `Dispose`), and calls of same-named methods on other
types. The entry point is checked too.

### SKCLI002

Reported on every type that an executable declares besides its entry point type and the types of its command line, nested
types included. A type belongs to the command line when its declaration names a type of the `System.CommandLine` namespace:
as a base type, or as the type of a field, property, parameter or return value, also inside an array or a generic type. A
use inside a method body does not count.

```csharp
internal static class AddCommand          // fine: defines and handles a command
{
    public static Command Create() { ... }
    private static int Run(ParseResult result) { ... }
}
```

The compiler identifies the entry point, so the rule treats these alike:

- top-level statements, whose entry point type is the generated `Program`;
- a `partial class Program` beside top-level statements, which is that same type;
- an explicit `Main` method, whose containing type may have any name.

```csharp
Console.WriteLine(args.Length);

internal static class ChangeCounter { }   // SKCLI002: move it to a library
```

Not reported: the entry point type and its members, the types of the command line, generated code, and every type of a project that has no entry
point, such as a class library.

### Limits

There is no code fix for either rule: choosing the library and moving a request or a type into it is a design decision,
not a mechanical edit. The analysis sees direct calls only; a request sent through a delegate, reflection, or another
HTTP stack (for example a `Socket` or a third-party client) is not reported.

## Configuration

```ini
dotnet_diagnostic.SKCLI001.severity = warning
dotnet_diagnostic.SKCLI002.severity = warning
```

## Package boundary

This package owns only the thin-wrapper rules, so that a reference to it means exactly that. Rules that should apply to
every command-line project belong in another package.

## See Also

- [SharedKernel.CommandLine](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.CommandLine/README.md)
- [Command-line tool guidance](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/docs/command-line-tools.md#engines-and-wrappers)
- [Tool engines and thin wrappers ADR](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/docs/adr/20261115-tool-engines-and-thin-wrappers.md)

## Package identity and availability

Package ID: `PandaBear.SharedKernel.CommandLine.Analyzers`. C# namespace: `SharedKernel.CommandLine.Analyzers`. Assembly/project identity: `SharedKernel.CommandLine.Analyzers`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
