# PandaBear.SharedKernel.Sandbox.ClaudeCode

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Writes the entries that [PandaBear.SharedKernel.Sandbox](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Sandbox/README.md) plans into a
[Claude Code settings file](https://code.claude.com/docs/en/settings), by default the shared project file
`.claude/settings.json`. The `dotnet sandbox settings` commands are a command-line wrapper over this package.

## Usage

```csharp
using SharedKernel.Sandbox;
using SharedKernel.Sandbox.ClaudeCode;

var desired = DesiredSettings.Build(configuration, flags, homeDirectories, enforce: true);
var file = ClaudeCodeSettingsFile.Locate(repositoryRoot, desired.Target);
var plan = await file.Plan(desired, cancellationToken);
if (plan.Changes.Count > 0)
{
    file.Write(plan);
}
```

- `Locate` resolves the target under the root, `DefaultTarget` when the configuration names none. It refuses a path
  that is not repository-relative, is not a `.json` file, or is or passes through a symbolic link.
- `Plan` reads the file as strict UTF-8 JSON of at most 1 MiB (no comments, trailing commas, or repeated properties) and
  maps the managed settings to these keys of the [settings reference](https://code.claude.com/docs/en/settings-reference):
  `sandbox.filesystem.allowWrite`, `sandbox.filesystem.denyWrite`, `sandbox.filesystem.denyRead`,
  `sandbox.network.allowedDomains`, `sandbox.excludedCommands`, `sandbox.network.allowAllUnixSockets`, `sandbox.enabled`, `sandbox.autoAllowBashIfSandboxed`,
  `permissions.deny`, and `env`. A
  managed key of the wrong type fails with the file name and JSON path; every other key stays as it is, and the
  rewritten text keeps the indentation, line endings, and final newline of the file.
- `Write` replaces the file atomically after checking that it still has the content the plan was made from, and leaves
  the original untouched on failure.

## Keys left alone

The settings reference also defines `allowUnsandboxedCommands`, `filesystem.allowRead`,
`network.allowUnixSockets` (macOS only), `allowLocalBinding`, `enableWeakerNestedSandbox`, and the credentials keys; the package never
writes them. Two behaviors were not verified and stay out of the package: what a `./` entry means in a user-level settings file
(documented as relative to `~/.claude`, not to a project), and whether an `env` entry in a project file overrides one set in the shell.
That `api.nuget.org` is the only host a plain restore needs was observed, not documented, and `builds.dotnet.microsoft.com` for SDK
downloads comes from the install-script documentation and was not exercised.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Sandbox.ClaudeCode`. C# namespace: `SharedKernel.Sandbox.ClaudeCode`. Assembly/project identity: `SharedKernel.Sandbox.ClaudeCode`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
