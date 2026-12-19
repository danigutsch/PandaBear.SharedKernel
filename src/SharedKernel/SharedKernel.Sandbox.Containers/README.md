# PandaBear.SharedKernel.Sandbox.Containers

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Runs commands that are not trusted, such as those of a coding agent, each in its own rootless Podman container that is
removed afterwards.

## Usage

```csharp
using SharedKernel.Sandbox.Containers;

ICommandSandbox sandbox = new PodmanSandbox();
await sandbox.Prepare(image, cancellationToken);

var restore = new SandboxCommand(image, ["dotnet", "restore"], workspace, home) { Access = SandboxAccess.Setup };
await sandbox.Run(restore, cancellationToken);

var test = new SandboxCommand(image, ["dotnet", "test"], workspace, home);
var result = await sandbox.Run(test, cancellationToken);
```

The image must be pinned by a digest. `Prepare` downloads it when it is missing; `Run` never downloads anything.

## What a command can do

| | `Isolated` (default) | `Setup` |
| --- | --- | --- |
| Network | None | Internet, local network, and services of this machine that listen on more than loopback |
| Workspace, at `/workspace` | Read and write | Read and write |
| Home directory, at `/home/agent` | Read and write, but changes are thrown away | Read and write, and changes are kept |
| Rest of the image | Read only, `/tmp` is in memory | Read only, `/tmp` is in memory |

Use `Setup` only for trusted commands on trusted code, such as restoring the packages of the default branch before an agent
starts. Everything an agent starts or influences runs `Isolated`.

Set `Assets` to show a command a directory that it can read and run programs from, but not change, at `/assets`.

Every command runs without capabilities and cannot gain privileges. It sees only the variables it was given and a hosts file with
`localhost`, never the variables or host names of the machine. The `containers.conf` settings of the machine do not apply.
`SandboxLimits` bounds its time, memory, processes and kept output.

When the calling process is killed, nothing removes the container. The command then goes on until 30 seconds after its time limit
and can still change the workspace, so do not reuse the workspace before. The stopped container stays and has the label
`sharedkernel.sandbox`.

## What it does not protect

- **The workspace**: a command can change or fill it. Links in it can point anywhere, so a program of the host must not follow
  them. Keep the `.git` directory outside of it, or a command could plant hooks and settings for Git on the host. Keep the sockets
  of programs of the host outside too, because a command can connect to them. Give other users no access to it, because a command
  can leave files there that run as you.
- **Disk space**: an isolated command writes changes to its home directory to the disk of the host until it ends.
- **Names in paths**: a command can read the paths of its mounted directories on the host, which often hold a user name.
- **Secrets in variables**: other processes of the same user can read them on the host.
- **The kernel**: containers share it with the host.

## Results

A command that fails or reaches its time limit is a `SandboxResult`. An `InvalidOperationException` means that the sandbox does not
work, for example because Podman is missing, has root privileges, or cannot start the container. The command then never runs outside
of a container. An exit code counts only when Podman confirms that the container ended with it. A program that does not exist is a
failed command.

Only rootless Podman on Linux is supported.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Sandbox.Containers`. C# namespace: `SharedKernel.Sandbox.Containers`. Assembly/project identity: `SharedKernel.Sandbox.Containers`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
