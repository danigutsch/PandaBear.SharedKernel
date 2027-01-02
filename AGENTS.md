# SharedKernel agent instructions

Work in repository-local `.worktrees/` worktrees. Preserve public APIs, target frameworks, warnings-as-errors, and the
Microsoft.Testing.Platform runner. Use file-scoped namespaces, nullable reference types, four-space indentation, one type per file, and XML
documentation on public APIs. Do not add the Async suffix to methods.
Omit `SharedKernel` and `ViajantesTurismo` from constant, type, and member names when their namespace already identifies the owner.

`InternalsVisibleTo` names only test assemblies, never another library, tool or host (`SKSTYLE030`): a grant between separately versioned assemblies is a hidden contract that couples their versions and bypasses the public API baselines. The one exception is test infrastructure: `.editorconfig` also lets `SharedKernel.TestServices.Host` and `SharedKernel.ServiceRecovery.Testing`, which are built with the tests and never packed, see the internals of test-support projects in `tests/`. Share code through a documented public API, by moving it to its only user, or by linking a small internal source file (see docs/package-development.md, "Internal visibility").

Read the touched flow before editing. Prove production audit gaps with failing regression tests before changing behavior. Keep libraries host-agnostic
and dependency-light. Keep application compatibility in the application repository. Implement reusable tooling as .NET tools, including commands invoked by CI. Generic logic belongs to the repository whose scope sentence covers it, as the [repository split](docs/adr/20261227-repository-split.md) lists them; until that repository is extracted, it lives here in the cluster of that name. Users decide only between scopes that both fit, and logic that several repositories use stays in the main repository. A consuming repository supplies application policy and data through configuration files and arguments. A tool takes content of another repository through a data pack, a port or a separate command, never through a reference against the allowed directions or an assembly loaded at run time. A change across repositories is one pull request per repository, upstream first, and the downstream one pins the upstream candidate. Git source is public at <https://github.com/danigutsch/PandaBear.SharedKernel>. Registry publication remains deferred; do not publish packages. Package IDs use PandaBear.SharedKernel.*; assembly names, project names and C# namespaces use SharedKernel.*.

Libraries listed in `lockExemptProjects` of `.config/sharedkernel-repo.json` keep no `packages.lock.json`; every other project does. Retention is minimal: a `src` library keeps its lock only when it locks a package version that no other retained lock covers (see docs/package-development.md, "Lock files").

Restore with `dotnet restore SharedKernel.slnx --locked-mode`, build with `dotnet build SharedKernel.slnx -c Release --no-restore`, and test with
`dotnet test --solution SharedKernel.slnx -c Release --no-build --no-restore`. Use MTP filters for local debugging; CI selects complete projects. Do
not cap parallel test modules. Use Conventional Commits.

Read docs/TEST_GUIDELINES.md before writing or changing a test; the `test-scenarios` skill in `.agents/skills` gives the steps. Read docs/development.md and docs/README.md. Run formatting, generated-diagram drift, documentation link, and issue reference checks before review. Repository files state durable facts and never reference an issue or pull request. Git publication is authorized to the public danigutsch/PandaBear.SharedKernel repository. CI publishes a GitHub prerelease from every validated package-affecting push to `main`. Registry publication, stable releases, stable tags, and consumer adoption remain separate actions requiring their own authorization. Sign commits with the existing user configuration.

All packages remain preview (prerelease) for now. CI must calculate prerelease candidates only; do not create stable packages, tags, or releases without separate authorization. Agents do not create a prerelease by hand.

Prefer NativeAOT- and trimming-compatible library APIs where practical. Prefer explicit typed code and existing source generators over runtime reflection or dynamic code. Preserve inherited AOT/trim analysis; document justified project opt-outs and reflection requirements, and validate promised support with packed consumers on each claimed platform. Do not introduce a generator or abstraction solely to satisfy this preference.
