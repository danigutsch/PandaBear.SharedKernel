# Sandbox tool

Date: 2026-11-08. Status: accepted.

Coding agents run commands in a sandbox: on Linux a bubblewrap mount namespace, a seccomp filter, and a filtering network proxy. Several
.NET tools fail there with errors that do not say why. `dotnet format` in project mode and `dotnet test` crash with
`SocketException (13): Permission denied`, because a .NET named pipe is a Unix domain socket on Linux and macOS and the sandbox refuses to
create one. `dotnet sandbox doctor` tries the operations and reports what it found; the
[sandbox tool README](../../tools/SharedKernel.Sandbox.Tool/README.md) describes the probes and the configuration.

## Decision

- **Probe the real operation, stage by stage.** A socket probe creates a socket, binds it to a path in the temporary folder, connects a
  second socket, and exchanges a byte, as `dotnet test` and project-mode `dotnet format` do, and names the stage that was refused.
- **Sockets are advisory.** A denied socket is reported with its consequence and the workarounds that keep the sandbox strict, and does
  not fail the run. The write probes for the temporary and NuGet folders are required.
- **Exposure needs content.** A configured path counts as exposed only when content can be read from it. A path with nothing readable is
  skipped, because an empty, a hidden, and a missing path cannot be told apart.
- **Configured paths are absolute.** `deniedReadPaths` names places outside the repository, so it is the one configuration value of the
  tools that is absolute or starts with `~/`; the tool only probes such a path and never writes there.

## Rejected alternatives

- A probe that only creates a socket. A sandbox can refuse creation, binding, and connecting separately (a seccomp filter, Landlock
  rights, separate Seatbelt rules), so it would report "allowed" where the tools still fail.
- Failing the run on a denied socket. Allowing every Unix socket opens the container engine and the ssh and gpg agents to every command,
  so a sandbox may refuse them on purpose, and a failure would push users to open them.
- Counting a path that can be opened or listed as exposed. The first version did, and reported hidden credential folders as exposed.

## Cost

- A green `doctor` run does not mean `dotnet test` works: socket findings are information, not failures.
- A denied-read path that holds nothing readable is skipped, so an empty but exposed path is not reported.

## Deferred

- Probing the network, because it makes an outbound call and needs an opt-in.
