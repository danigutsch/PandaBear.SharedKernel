# PandaBear.SharedKernel.AI.Agents

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Runs coding agents on a workspace: it asks a model, runs the tools that the model asks for, and keeps every step until the agent is
done or a limit is reached. Microsoft Agent Framework does the work inside, and does not appear in the public API.

## Usage

```csharp
using SharedKernel.AI.Agents;
using SharedKernel.Sandbox.Containers;

var files = new AgentWorkspace(workspace) { CanChange = path => path.StartsWith("tests/", StringComparison.Ordinal) };
var shell = new SandboxCommand(image, ["sh", "-c"], workspace, home);
var assignment = new AgentAssignment("tests", "Write failing tests first.\n\n" + await AgentInstructions.Read(trusted, cancellationToken), task)
{
    Tools = [.. AgentTools.ForReading(files), .. AgentTools.ForChanging(files), AgentTools.ForCommands(sandbox, shell)],
    Skills = new AgentSkills(Path.Join(trusted, ".agents/skills"), sandbox, shell),
    Limits = new AgentLimits { Rounds = 60 },
};
var result = await new AgentRunner(chatClient, TimeProvider.System).Run(assignment, log, cancellationToken);
```

`trusted` is a checkout that the agent cannot change, such as the default branch. An agent that could change its own instructions
or skills would write the rules for the next one.

## Skills from several places

Skills can come from several directories that are trusted to different degrees. The earlier place wins a name, so a less trusted
place cannot replace a skill of a more trusted one. A filter chooses what one agent is offered. It runs after names are settled, so
leaving a skill out never brings back the one that it shadows.

```csharp
var installed = SkillLock.Verify(operatorSkills);
AgentSkillSource[] sources =
[
    new("built-in", builtIn),
    new("operator", operatorSkills) { Only = installed.Verified },
    new("repository", Path.Join(trusted, ".agents/skills")),
];
var skills = new AgentSkills(sources, sandbox, shell)
{
    Filter = skill => skill.Source != "repository" || stage is "tests" or "implement",
};
var all = await AgentSkills.List(sources, cancellationToken);
```

- `AgentSkills.List` returns every skill with its place, directory and metadata. `ShadowedBy` names the earlier place that took the
  name of a skill, so an app can show it.
- `SkillLock.Verify` compares each skill of a directory with `skills.lock.json` in it, which records where a skill came from, at
  which commit, and the SHA-256 of its content. A skill that changed, has a link or is not in the file is refused with a reason.
  Without a lock file no skill is accepted, and a lock file with a mistake throws. `SkillLock.Hash` gives the value to record.

```json
{ "version": 1, "skills": { "release-notes": { "source": "example/skills", "commit": "0123abc", "sha256": "..." } } }
```

- `allowed-tools` of a skill has no effect: an agent only has the tools of its assignment.

## Tools

| Tool | What it does |
| --- | --- |
| `list_files`, `search_files`, `read_file` | Read the workspace in parts, with line numbers, and say what was left out |
| `edit_file` | Replaces text that must occur exactly once |
| `write_file`, `delete_file` | Create, replace or delete a file |
| `run_command` | Runs a command in the sandbox |
| `load_skill`, `read_skill_resource`, `run_skill_script` | Use skills. Scripts run in the sandbox, from the trusted copy |

A script needs no permission to execute. The program in its first line (`#!`) runs it, or without one `sh`, `python3` or `node` for
`.sh`, `.py` and `.js`. The image must have that program.

The file tools follow no links, never leave the workspace, and refuse the data of Git. They handle UTF-8 text up to 1 MiB. Tools of
your own are `AIFunction`s: throw an `AgentToolException` to explain a mistake to the model. An `ArgumentException` and a `JsonException`
are explained to it as well, because wrong arguments cause them. Any other exception ends the session. A tool that waits for an approval
is refused, because nobody is there to give it.

`CanChange` binds only the file tools. A command can change every file of the workspace, so check the changes after the session.

## How a session ends

`AgentResult.Outcome` says why: the agent finished, reached a limit of `AgentLimits`, had too many failed tool calls in a row, or its
answer was cut off or refused. A skill that does not exist does not count as a failed call. `Completed` means only that the agent stopped, so check its work yourself. A model, sandbox or log
that fails is an exception.

## The record

`IAgentLog` gets each step as it happens, before the next one starts: the instructions, the prompt, every answer, every tool call with
its result, the tokens, and the durations. Work that ends after a limit was reached is still kept.

- Tokens, connection strings and private keys in a known format are replaced by `[removed: ...]`. A password without such a format,
  such as `password = "summer"`, is not recognized, so protect the record like the repository itself.
- A private key is recognized by its first or last line. Lines from its middle alone are not.
- Text over 20,000 characters keeps its start and end.
- Agent Framework adds the names of the skills to the instructions, and the record does not show that.
- Only the record is cleaned. The model sees what the tools return, so do not give an agent a workspace with secrets.

Traces and metrics use the name `AgentTelemetry.SourceName`. They have names, durations and token counts, but no content.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AI.Agents`. C# namespace: `SharedKernel.AI.Agents`. Assembly/project identity: `SharedKernel.AI.Agents`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
