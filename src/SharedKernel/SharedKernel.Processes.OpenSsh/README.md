# Pinned OpenSSH processes

Use `PinnedSshRunner` on a controller with OpenSSH 8.5 or later (8.7 or later for `Upload`) to run Linux commands as a selected login or through noninteractive sudo. Supply an IP address, port, user, absolute login identity path and a dedicated known_hosts file. Obtain the public Ed25519 host key through an independent channel, such as a guest console. Use the IP alone for port 22 and `[address]:port` for another port.

```csharp
var target = new SshTarget(address, port, user, hostPinFile, loginIdentityFile);
var opened = await PinnedSshRunner.Open(target, executables, processes, false, cancellationToken);
using var ssh = opened.Value;
var query = new ProcessStartInfo("/usr/bin/id");
query.ArgumentList.Add("-un");
var observed = await ssh.Run(query, null, cancellationToken);
```

Open snapshots the public host key for the session. Each client invocation requires that pin and the selected identity. Supply guest arguments individually. The guest inherits its login environment and receives the invariant locale. A working directory applies on the guest. The transport also accepts the package manager's noninteractive frontend setting.

Use `Upload` for SFTP transfers into a staging directory writable by the login account. A provider can check the received file digest before privileged installation. For bounded binary input or output, pass `CreateCommand(query)` to `BoundedProcessRunner.Capture` and keep the session open until the client exits.

An overload of `Open` takes a proxy command: the absolute path of a program and its first arguments, which carries the connection over its standard input and output. The address and the port follow them. Each word arrives unchanged, because the runner quotes it for `/bin/sh`, which starts it whatever the login shell of the account is, and escapes its percent signs for OpenSSH. Control characters and backslashes are refused.

```csharp
var opened = await PinnedSshRunner.Open(target, executables, processes, false, ["/usr/bin/example-relay", "sandboxbr0"], cancellationToken);
```

Every client ignores configuration files, `KnownHostsCommand`, and connection sharing, and forwards no port, agent, or display.
