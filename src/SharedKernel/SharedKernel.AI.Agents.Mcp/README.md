# PandaBear.SharedKernel.AI.Agents.Mcp

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Gives agents of `SharedKernel.AI.Agents` the tools of [Model Context Protocol](https://modelcontextprotocol.io) servers. A server
is outside your code: its tools and their descriptions can change at any time, and a description is text that a model reads. So a
server is never trusted as a whole. An agent gets only the tools that a person granted, and only as long as they look the same.

## Usage

```csharp
using SharedKernel.AI.Agents.Mcp;

var settings = new McpServerSettings("docs") { Address = new Uri("https://mcp.example.com/mcp"), Authorization = "Bearer " + token };
await using var connection = await McpConnection.Open(settings, cancellationToken);
var tools = await connection.ListTools(cancellationToken);

// A person looks at a tool and grants it. Store the grant.
var grant = new McpToolGrant(tools[0].ToolName, tools[0].Fingerprint) { Writes = false };

// For every agent session: list again, and select with the stored grants.
var selection = McpTools.Select(await connection.ListTools(cancellationToken), [grant], readOnly: true);
var assignment = new AgentAssignment("review", instructions, task) { Tools = [.. ownTools, .. selection.Offered] };
```

## Rules

- **A tool that is not granted does not exist** for the agent. `McpToolSelection.All` says for every tool of the server why it is
  offered or not, for a page that shows it to a person.
- **A grant holds a fingerprint**: the SHA-256 hash of the name, the description and the schema of the arguments, with object
  properties in a fixed order. When the server changes one of them, the state is `Changed` and the tool is off until a person
  grants it again. Show the old and the new description when you ask.
- **The person says which tools write**, with `McpToolGrant.Writes`. What the server says about that does not count: the
  specification tells clients to treat tool annotations as untrusted. An agent selected with `readOnly: true`, such as one that
  reviews, gets no writing tool.
- **Answers are marked** as text from outside, in a block that the text cannot end, and cut to 16,000 characters. Content that
  is not text is left out and named.
- **Names.** A model sees `server__tool`. A tool whose name has other characters than letters, digits, `_` and `-`, or is longer
  than 64 characters with the server name, is not offered (`UnusableName`).
- **Limits.** The start of a server, listing its tools and one call each take at most `McpServerSettings.TimeLimit`.
- **Errors.** A server that does not start or does not answer throws `McpConnectionException`. A call that fails is an
  `AgentToolException`, which the agent reads. Neither message repeats text of the server.

## Local and remote servers

- A **local** server in a **container** is the safe way to run one. Set `McpServerSettings.Container`, and this package runs the
  image with rootless Podman and talks to the server through its standard streams:

  ```csharp
  var settings = new McpServerSettings("docs")
  {
      Container = new McpContainer("ghcr.io/example/docs-server:1.2") { Memory = 512L * 1024 * 1024, Processes = 64, Hosts = ["api.example.org"] },
  };
  ```

    - The container has no capabilities, cannot gain privileges, cannot change its files, and gets no directory of your machine.
      The image must be on the machine already: it is never downloaded.
    - `Memory` (1 GiB by default, without swap beside it) and `Processes` (256 by default) bound what it uses. Rootless Podman
      needs cgroups v2 with the `memory` and `pids` controllers delegated to the user for that, which systemd does by default.
      Without them Podman does not start the container, and opening the connection fails with `McpConnectionException`.
    - Without `Hosts` the container has no network at all. With hosts, it reaches port 443 of exactly these names through a
      `HostListProxy` of `SharedKernel.Sandbox.Containers`, and nothing else: no name resolves in it and no address is reachable.
      The server finds the proxy in `HTTPS_PROXY` and `HTTP_PROXY`. `McpConnection.Denials` lists what the proxy refused; the
      targets are text of the server, so show them as untrusted. The proxy ends with the connection.
    - The server in the container gets none of the environment variables of your process. Podman itself gets the few that it
      needs to find its programs, storage and registries (`PodmanEnvironment.Kept` of `SharedKernel.Sandbox.Containers`, such as
      `PATH` and `XDG_RUNTIME_DIR`), and the `containers.conf` settings of the machine do not apply.
- A **local** server as a **command** is for a server that you start in another way. This package starts the command and talks to
  it through its standard streams, and you decide where it runs. It gets only the environment variables in
  `McpServerSettings.Environment`, and none of your process.
- A **remote** server needs an `https://` address. `Authorization` is sent as the header of that name. It stays in your process:
  no model sees it, `McpServerSettings.ToString()` leaves it out, and this package writes no log.

## What this package does not do

- It does not store grants, and has no page to grant tools. The host does both.
- It uses tools only: no prompts, resources, sampling or elicitation of a server.
- It does not watch `notifications/tools/list_changed`. List the tools again for every session.

## Dependency

`SharedKernel.Sandbox.Containers` comes with `SharedKernel.AI.Agents` and has the proxy for the hosts of a container.

`ModelContextProtocol.Core` 1.4.2 (Apache-2.0), the official C# SDK. It is the reason that this is a package of its own:
`SharedKernel.AI.Agents` does not reference it. It depends on `Microsoft.Extensions.AI.Abstractions` and
`Microsoft.Extensions.Logging.Abstractions`. The version is the one that `Aspire.Hosting` brings in, so an application that
uses both gets one version of the SDK.
