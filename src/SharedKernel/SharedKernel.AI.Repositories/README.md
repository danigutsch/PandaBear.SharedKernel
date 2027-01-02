# PandaBear.SharedKernel.AI.Repositories

What a repository tells coding agents: its settings for them, and whether an issue is ready for one.

## Install

```sh
dotnet add package PandaBear.SharedKernel.AI.Repositories --prerelease
```

## Use

- **Work for coding agents:** `WorkItemReader.Read` decides whether an issue is ready for an agent: open, labelled
  `agent: ready`, opened by an allowed account, with a `Goal` section and at least one checkbox under
  `Acceptance criteria`. `WorkItemReading.Explain` returns a comment that says what is missing. HTML comments, link
  reference definitions and invisible characters are removed, also inside code, because readers of the page do not see
  them. The remaining text is still untrusted.
  `WorkItemLabels.All` holds the labels, which `RepositoryLabelSync` of
  `PandaBear.SharedKernel.Repositories` can write without a checkout.

### Agent settings

`AgentConfigurationFile` reads `.config/sharedkernel-agents.json`. Read it from the default branch, never from the changes
of an agent, because it decides what runs:

```json
{
  "version": 1,
  "image": "registry.example/sdk:11.0@sha256:<64 hexadecimal digits>",
  "setup": [["dotnet", "restore", "--locked-mode"]],
  "test": ["dotnet", "test", "--no-restore"],
  "testPaths": ["tests"],
  "checks": [{ "name": "format", "command": ["dotnet", "format", "--verify-no-changes"] }]
}
```

Every property above is required; `setup` and `checks` may be empty. A command is a program and its arguments, and no
shell interprets it. `testPaths` names directories and files, without wildcards.

Version 2 adds optional properties for what only the repository knows:

```json
{
  "version": 2,
  "ecosystems": ["dotnet"],
  "riskPaths": { "auth": ["src/App/Auth/**", "**/*Token*.cs"] },
  "scans": [{ "name": "analyzers", "command": ["dotnet", "build", "--no-restore"], "sarif": "artifacts/build.sarif" }],
  "restoreHosts": ["packages.example.org"],
  "skills": { "disabled": ["legacy-notes"] }
}
```

| Property | Meaning |
| --- | --- |
| `ecosystems` | The package ecosystems, in place of the ones that `RepositoryEcosystem.Detect` finds. |
| `riskPaths` | Classes of files whose change needs more care, each with `RepositoryGlob` patterns. `AgentConfiguration.RiskClasses` returns the classes of a path. |
| `scans` | Scanners that run on a change. Each command writes SARIF 2.1.0 to the path in `sarif`. |
| `restoreHosts` | Hosts beside the registries of the ecosystems that restoring packages needs: DNS names in lower case, without a scheme, a port or a wildcard. |
| `skills.disabled` | Names of skills that agents are not offered for this repository. |

A version 1 file that uses one of them is refused. The file can only describe and narrow: `restoreHosts` is a request,
and whoever runs the agents decides whether a host is allowed. A `RepositoryGlob` pattern is a relative path in which `*`
stands for any characters of one segment, `?` for one character, and a segment `**` for any number of segments, with at
least one at the end (`src/**` is everything below `src`). Patterns match whole paths without regard to case.

### Ecosystems

`RepositoryEcosystem.Detect` names the package ecosystems of a repository from the paths of its files: `dotnet`
(`*.csproj`, `*.slnx`, `global.json`), `npm` (`package.json`), `python` (`pyproject.toml`), `rust` (`Cargo.toml`) and `go`
(`go.mod`). A marker file below a directory that conventionally holds the code of others, such as `node_modules`,
`vendor`, `third_party` or `testdata`, does not count. Pass the files of the default branch, so that a change cannot add
or hide an ecosystem.
