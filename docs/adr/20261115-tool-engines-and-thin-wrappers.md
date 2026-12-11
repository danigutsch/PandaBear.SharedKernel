# Tool engines and thin wrappers

Date: 2026-11-15. Status: accepted.

Most command-line tool logic used to live inside `tools/`. It could not be reused as a library, was tested only through the command line,
and shared helpers by linking four source files from `tools/Shared` into seven projects. A proposal was to move the logic into generic
engines in `src` and write the tools as .NET file-based (single-file) apps.
[Command-line tool guidance](../command-line-tools.md#engines-and-wrappers) describes the resulting layout and how to add a tool.

## Decision

- **Engines are `src` libraries.** An engine, `src/SharedKernel/SharedKernel.<Name>`, holds parsing, planning, validation, process and
  forge clients, and rendering. It is host-agnostic, trimming- and NativeAOT-compatible, and documented and versioned like every other
  package. An engine is a generic core plus one library per verified provider, and providers of one platform share a platform base
  library (`SharedKernel.GitHub`, `SharedKernel.Forgejo`) that holds only client, authentication, and token concerns.
- **Tools are thin `.csproj` wrappers.** `tools/SharedKernel.<Name>.Tool` holds only the System.CommandLine tree, the wiring of real
  dependencies, reading the settings, output, and exit codes, and references its engine with a `ProjectReference`.
- **Helpers that several tools need are public API of the library that owns the concept,** not linked source files.
- **Source builds check out a fixed cone.** A consumer that builds `dotnet ci` or `dotnet repo` before a candidate exists checks out the
  cone `src` and `tools` of the revision at depth 1, which holds every library a tool can reference, so a new engine reference changes no
  workflow or consumer.

## Rejected alternatives

- **File-based apps for the tools.** Checked on 2026-11-15 against SDK 10.0.403, they pack as tools, restore in locked mode, publish with
  NativeAOT, and reference an engine with `#:project`. They cannot be members of `SharedKernel.slnx` or project references of a test
  project: both fail with MSB4025. The solution build, formatting, the governed-literal check, CI test selection, and the in-process
  command-line tests would each need a separate path for every tool, while a thin `.csproj` costs one small XML file and keeps every
  check. The wrapper's code is the same either way, so a tool can become a file-based app if a future SDK lifts the limit
  ([file-based apps](https://learn.microsoft.com/dotnet/core/sdk/file-based-apps)).
- **`InternalsVisibleTo` for the shared helpers:** across separately versioned packages it would be a hidden contract.
- **Platform-first names (`GitHub.CI`):** they would invert the existing `SharedKernel.<Feature>.<Provider>` convention, and a platform
  base that depended on feature libraries would drag every feature into any consumer of the client.
- **A sparse cone that lists each referenced library:** it grows with every engine, here and in each consumer. Measured on 2026-11-15,
  the fixed cone is 13 MB of files against 6 MB for the per-library cone; both fetch and check out in under half a second.
- **Checking out the whole revision:** on Windows, generated files under `samples/` and `tests/` pass the 260-character path limit with a
  runner workspace prefix, and `actions/checkout` fails with "Filename too long".

## Cost

- A tool package carries the assemblies of the libraries it references, and each engine is a preview package with a public API to keep.
- Moving the helpers out of `tools/Shared` changed public API: `SharedKernel.Packages` lost its own process runner to
  `SharedKernel.Processes`, and consumers updated their namespaces.
- Source builds fetch about twice the files of a per-library cone.
