using System.Diagnostics;
using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// Proves that an application reads a restored file: its own read command gets a copy in a new private home directory, with a cleared
/// environment, a time limit, and the output limit of the runner. The settings choose one of these names and never a program or an argument.
/// </summary>
/// <param name="host">The host.</param>
/// <param name="root">The repository root.</param>
[SupportedOSPlatform("linux")]
internal sealed class ApplicationReader(BackupHost host, string root)
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromMinutes(1);

    /// <summary>Lets the declared application read a copy of the content.</summary>
    /// <param name="content">The content of the restored file.</param>
    /// <param name="proof">The declaration, which has a reader.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The finding, which holds neither the content nor the output of the application.</returns>
    public async Task<BackupFinding> Check(byte[] content, RestoreProofDeclaration proof, CancellationToken cancellationToken)
    {
        var reader = proof.Reader!;
        var command = reader switch { ApplicationReaders.NuGetSources => TrustedPrograms.Dotnet, ApplicationReaders.Zoxide => TrustedPrograms.Zoxide, _ => "flatpak" };
        if ((host.ReaderPrograms ?? new TrustedPrograms(host.Home)).Find(command) is not { } program)
        {
            return Found(BackupVerdict.Refused, $"The {reader} reader has no trusted {command} program on this machine.");
        }

        string? created = null;
        try
        {
            // WHY: Some applications keep a cache or write their file again, so each gets a copy and a home directory of its own.
            using var home = RestoreDestination.Create(new RestoreOutput(), host.TemporaryDirectory, host.Home, root);
            created = home.Path;
            return await Read(created).ConfigureAwait(false);
        }
        catch (Exception exception) when (created is not null && (exception is IOException or UnauthorizedAccessException))
        {
            // WHY: Read handles its own failures, so this is the removal, and the copy that is left can hold secrets.
            return Found(BackupVerdict.Refused, $"The private home {created} of the {reader} reader could not be removed. It can hold a copy of the restored file, so delete it.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return NoCopy();
        }

        async Task<BackupFinding> Read(string directory)
        {
            ProcessStartInfo startInfo;
            try
            {
                startInfo = StartInfo(program, directory, reader, Path.GetFileName(proof.Path), content, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return NoCopy();
            }

            return await Run(startInfo, proof, cancellationToken).ConfigureAwait(false);
        }

        BackupFinding NoCopy() => Found(BackupVerdict.Refused, $"The {reader} reader has no private directory for a copy of the restored file.");
        BackupFinding Found(BackupVerdict verdict, string message) => new(proof.Path, verdict, message);
    }

    /// <summary>Runs the application and judges its output.</summary>
    private async Task<BackupFinding> Run(ProcessStartInfo startInfo, RestoreProofDeclaration proof, CancellationToken cancellationToken)
    {
        var reader = proof.Reader!;
        try
        {
            using CancellationTokenSource limit = new(TimeLimit, host.Time);
            using var execution = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
            var output = await host.Runner.Run(startInfo, null, execution.Token).ConfigureAwait(false);
            if (output.ExitCode != 0)
            {
                return Found(BackupVerdict.Failed, $"The {reader} reader does not read the restored file.");
            }

            var lines = output.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return ShowsSetting(reader, lines)
                ? Found(BackupVerdict.Passed, $"The {reader} reader reads the restored file.")
                : Found(BackupVerdict.Failed, $"The {reader} reader finds no setting in the restored file.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return NoAnswer();
        }
        catch (Exception exception) when (exception is TimeoutException or InvalidOperationException or IOException)
        {
            return NoAnswer();
        }

        BackupFinding NoAnswer() => Found(BackupVerdict.Refused, $"The {reader} reader did not start, did not end in time, or wrote too much.");
        BackupFinding Found(BackupVerdict verdict, string message) => new(proof.Path, verdict, message);
    }

    /// <summary>Writes the copy where the application looks for it and returns how the application starts.</summary>
    private static ProcessStartInfo StartInfo(string program, string home, string reader, string name, byte[] content, CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new(program) { WorkingDirectory = home, UseShellExecute = false };
        var environment = startInfo.Environment;
        environment.Clear();
        environment["HOME"] = home;
        environment["PATH"] = "/usr/bin:/bin";
        environment["LC_ALL"] = "C";
        environment["TMPDIR"] = home;
        environment["XDG_DATA_HOME"] = Path.Join(home, ".local/share");
        environment["XDG_RUNTIME_DIR"] = home;
        environment["DBUS_SESSION_BUS_ADDRESS"] = "unix:path=" + Path.Join(home, "no-session-bus");
        environment["DBUS_SYSTEM_BUS_ADDRESS"] = "unix:path=" + Path.Join(home, "no-system-bus");
        string copy;
        string[] arguments;
        switch (reader)
        {
            case ApplicationReaders.NuGetSources:
                environment["DOTNET_CLI_HOME"] = home;
                environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
                environment["DOTNET_CLI_UI_LANGUAGE"] = "en-US";
                environment["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false";
                environment["DOTNET_NOLOGO"] = "1";

                // WHY: The first run of an SDK otherwise checks its workloads, which can download packages from the sources of a NuGet.Config.
                environment["DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK"] = "true";

                // WHY: dotnet takes the SDK from the first global.json at or above the working directory, and another account can write one to /tmp.
                SecureFile.WriteAllBytes(Path.Join(home, "global.json"), "{}"u8, overwrite: false, cancellationToken);

                // WHY: Only the command itself reads the copy: NuGet looks for a NuGet.Config by itself in the working directory and above it.
                copy = Path.Join(Directory.CreateDirectory(Path.Join(home, "settings")).FullName, "NuGet.Config");
                arguments = ["nuget", "list", "source", "--configfile", copy, "--format", "Short"];
                break;
            case ApplicationReaders.Zoxide:
                environment["_ZO_DATA_DIR"] = home;
                copy = Path.Join(home, "db.zo");
                arguments = ["query", "--all", "--list"];
                break;
            default:
                copy = Path.Join(Directory.CreateDirectory(Path.Join(home, ".local/share/flatpak/overrides")).FullName, name);
                arguments = ["override", "--user", "--show", name];
                break;
        }

        SecureFile.WriteAllBytes(copy, content, overwrite: false, cancellationToken);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    private static bool ShowsSetting(string reader, string[] lines) => reader switch
    {
        ApplicationReaders.NuGetSources => lines.Any(IsSource),
        ApplicationReaders.Zoxide => lines.Any(Path.IsPathFullyQualified),
        _ => ShowsPermission(lines),
    };

    /// <summary>Reports whether a line is a source: E or D for enabled or disabled, then optional marks, a space, and the address.</summary>
    private static bool IsSource(string line) =>
        line.Split(' ', 2) is [{ Length: > 0 } legend, { Length: > 0 }] && legend[0] is 'E' or 'D' && legend[1..].All(static mark => mark is 'M' or 'O');

    private static bool ShowsPermission(string[] lines)
    {
        // WHY: Flatpak prints the file without checking the permissions in it, so this looks for the name of a known permission in what it prints.
        var section = string.Empty;
        foreach (var line in lines)
        {
            if (line is ['[', .. var name, ']'])
            {
                section = name;
            }
            else if (line.Split('=', 2) is [{ Length: > 0 } key, var value] && IsPermission(section, key, value))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPermission(string section, string key, string value) => section switch
    {
        "Environment" => ApplicationReaders.IsIdentifier(key),
        "Context" => value.Length > 0 && key is "shared" or "sockets" or "devices" or "features" or "filesystems" or "persistent" or "unset-environment",
        "Session Bus Policy" or "System Bus Policy" => value is "own" or "talk" or "see" or "none",
        _ => false,
    };
}
