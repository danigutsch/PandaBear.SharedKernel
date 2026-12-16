# SharedKernel.GovernedLiterals.Build

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

A build-only package with the `RecordGovernedLiteralInputs` MSBuild target. It carries no assembly and no dependency, so a
production project can reference it without any Roslyn package in its restore graph or lock file.

## Usage

Reference the package with `PrivateAssets="all"` so the asset does not flow to the consumers of a library:

```xml
<PackageReference Include="PandaBear.SharedKernel.GovernedLiterals.Build" Version="..." PrivateAssets="all" />
```

The `buildTransitive` target runs after `CoreCompile` and does nothing until a project sets
`<RecordGovernedLiteralInputs>true</RecordGovernedLiteralInputs>`, for example in `Directory.Build.props` for the production
projects. It records the inputs of the compiler, so the governed-constant check sees the same sources, defines and
references that the build used, and writes `<root>/<Configuration>/<project name>/<target framework>.inputs` with one
`assembly|name` row, one `defines|comma,separated,symbols` row, and a `source|absolute-path` or `reference|absolute-path`
row for each compiler input. The root is `GovernedLiteralInputsRoot`, which defaults to `governed-literals` under the
intermediate output of each project; set it to one directory, such as
`$(MSBuildThisFileDirectory)TestResults/governed-literals`, so a test can enumerate every manifest.

Read the manifests with `GovernedLiteralManifest.Compile` and check them with `GovernedConstantGuard` from
[`PandaBear.SharedKernel.Testing.Roslyn`](../SharedKernel.Testing.Roslyn/README.md), which depends on this package and so
carries the target to a test project that references it.

## Why a separate package

The target needs no Roslyn code, but it shipped inside `PandaBear.SharedKernel.Testing.Roslyn`, whose dependency on
`Microsoft.CodeAnalysis.CSharp.Workspaces` then entered the lock file of every production project that wanted it.
The style analyzers package was the other candidate: it also has no Roslyn dependency, but referencing it adds the analyzers to
the project, and `Testing.Roslyn` could not depend on it without forcing those analyzers on every test project. A package
with only a `buildTransitive` file is the lighter option: it adds nothing to a compilation and a single owner of the target.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.GovernedLiterals.Build`. Assembly/project identity: `SharedKernel.GovernedLiterals.Build`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
