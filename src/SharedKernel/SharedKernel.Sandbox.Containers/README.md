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

| | `Isolated` (default) | `Restore` | `Setup` |
| --- | --- | --- | --- |
| Network | None | Only HTTPS to the hosts in `RestoreHosts`, through a proxy | Internet, local network, and services of this machine that listen on more than loopback |
| Workspace, at `/workspace` | Read and write | Read and write | Read and write |
| Home directory, at `/home/agent` | Read and write, but changes are thrown away | Read and write, and changes are kept | Read and write, and changes are kept |
| Rest of the image | Read only, `/tmp` is in memory | Read only, `/tmp` is in memory | Read only, `/tmp` is in memory |

Use `Restore` to download packages, and `Setup` only for trusted commands on trusted code that need more than that. Everything
an agent starts or influences runs `Isolated`.

## Restore: a list of hosts

```csharp
var restore = new SandboxCommand(image, ["dotnet", "restore"], workspace, home)
{
    Access = SandboxAccess.Restore,
    RestoreHosts = ["api.nuget.org"],
};
var result = await sandbox.Run(restore, cancellationToken);
foreach (var denial in result.Denials)
{
    Console.WriteLine($"{denial.Target}: {denial.Reason}");
}
```

- The container has only its loopback. No name resolves in it, and no address is reachable, also not this machine. One port
  of its loopback leads to a proxy that the sandbox starts for this command on the loopback of this machine and stops afterwards.
- The command gets the address of the proxy in `HTTPS_PROXY` and `HTTP_PROXY` (and in lower case), which package managers such as
  NuGet, npm, pip and cargo follow. It cannot set these variables itself.
- The proxy opens a tunnel (`CONNECT`) only to port 443 of a host on the list, by its exact name: no wildcards, no addresses. It
  resolves the name itself and connects only to a public address, so a name that points to this machine or to a private network
  is refused. Plain HTTP and every other port are refused.
- `PublicAddress.Is` is that check as a public member, for a host that connects to names it did not choose itself.
- Every refusal is in `Denials` of the result, each target and reason once and at most 100. The target is text of the command:
  show it as untrusted.
- The proxy does not look into the tunnel. A listed host can serve anything, so list only hosts that you trust to serve packages,
  and still treat what was downloaded as untrusted.
- It needs a `pasta` with the option `--splice-only` (passt 2025 or later). With an older one, Podman fails to start the command.

### The same list for a container of your own

`HostListProxy` is that proxy for a container that the sandbox does not start, such as a server that runs as long as a
session. Start it with the hosts, give `podman run` its network and its variables, and dispose it when the container has ended:

```csharp
await using var proxy = HostListProxy.Start(["api.example.org"]);
string[] arguments =
[
    "run", "--rm", "--http-proxy=false", $"--network={proxy.PodmanNetwork}",
    .. proxy.Variables.Select(variable => $"--env={variable.Key}={variable.Value}"), image,
];
// Start podman with the arguments. Afterwards, proxy.Denials has what was refused.
```

`HostListProxy.IsHostName` says whether a text can be on the list, to check what a person entered before anything starts.

Set `Assets` to show a command a directory that it can read and run programs from, but not change, at `/assets`.

Every command runs without capabilities and cannot gain privileges. It sees only the variables it was given and a hosts file with
`localhost`, never the variables or host names of the machine. The `containers.conf` settings of the machine do not apply.
`SandboxLimits` bounds its time, memory, processes and kept output, and the disk space it uses.

## Disk space

Podman can cap the disk space of a container only for root on XFS with project quotas, and never for a mounted directory, so
the sandbox watches instead, as the kubelet of Kubernetes does with
[local ephemeral storage](https://kubernetes.io/docs/concepts/storage/ephemeral-storage/):

- A command does not start while the disk of its workspace, its home directory or the containers of Podman has less than
  `FreeDisk` free, 4 GiB by default.
- While it runs, the sandbox looks every second. It stops the command when the files of the workspace and the home directory hold
  more than `Disk` bytes, 16 GiB by default, or when one of those disks drops below `FreeDisk`. Links do not count.
- Changes to an isolated home directory are kept with the container, so only the free space of that disk bounds them.
- A command can write between two looks. Keep `FreeDisk` above what the disk can take in a second.
- A file that the command deleted but still holds open, and a directory that it made unreadable, do not count towards `Disk`; they
  still take free space.
- `/tmp` is in memory and counts towards `Memory`.

When the calling process is killed, nothing removes the container. The command then goes on until 30 seconds after its time limit
and can still change the workspace, so do not reuse the workspace before. The stopped container stays and has the label
`sharedkernel.sandbox`.

## What it does not protect

- **The workspace**: a command can change or fill it. Links in it can point anywhere, so a program of the host must not follow
  them. Keep the `.git` directory outside of it, or a command could plant hooks and settings for Git on the host. Keep the sockets
  of programs of the host outside too, because a command can connect to them. Give other users no access to it, because a command
  can leave files there that run as you.
- **Names in paths**: a command can read the paths of its mounted directories on the host, which often hold a user name.
- **Secrets in variables**: other processes of the same user can read them on the host.
- **The kernel**: containers share it with the host.

## Results

A command that fails or reaches its time or disk limit is a `SandboxResult`; `TimedOut` and `DiskLimitReached` tell which limit
stopped it. An `InvalidOperationException` means that the sandbox does not work, for example because Podman is missing, has root
privileges, or cannot start the container, or that a disk has less than `FreeDisk` free before the command starts. The command
then never runs outside of a container. An exit code counts only when Podman confirms that the container ended with it. A program
that does not exist is a failed command.

Only rootless Podman on Linux is supported.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Sandbox.Containers`. C# namespace: `SharedKernel.Sandbox.Containers`. Assembly/project identity: `SharedKernel.Sandbox.Containers`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
