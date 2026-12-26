using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A host whose systemd reports one unit.</summary>
[SupportedOSPlatform("linux")]
internal sealed class DropInScenario : IDisposable
{
    /// <summary>The path of the drop-in file of <see cref="Step"/>.</summary>
    public const string Target = "etc/systemd/system/tmp.mount.d/50-example.conf";

    /// <summary>The content that <see cref="Step"/> installs.</summary>
    public const string Content =
        "# Written by the systemd-dropins step of SharedKernel.Workstation. Changes by hand are replaced.\n[Mount]\nOptions=mode=1777,nosuid,nodev,size=50%%\n";

    /// <summary>Creates a host with a mount of a tmpfs.</summary>
    public DropInScenario()
    {
        System.Reads = run =>
        {
            if (run.FileName != "/usr/bin/systemctl")
            {
                return null;
            }

            run.Arguments.ShouldBe(["show", "--property=Id,LoadState,NeedDaemonReload,Type", "--", "tmp.mount"]);
            return Unit;
        };
    }

    /// <summary>Gets the host.</summary>
    public SystemScenario System { get; } = new();

    /// <summary>Gets or sets what systemd reports about the unit.</summary>
    public ProcessOutput Unit { get; set; } = State();

    /// <summary>Returns what systemd reports.</summary>
    public static ProcessOutput State(string load = "loaded", string type = "tmpfs", string reload = "no") =>
        new(0, $"Id=tmp.mount\nType={type}\nLoadState={load}\nNeedDaemonReload={reload}\n");

    /// <summary>Creates the step for a drop-in file with the options of a tmpfs.</summary>
    public SystemdDropInsStep Step() => new(
        new SystemdDropInsDeclaration([new SystemdDropInEntry("tmp.mount", "50-example.conf", IdleStep.Settings("Mount", "Options", "mode=1777,nosuid,nodev,size=50%"))]),
        System.RuntimeDirectory,
        System.Observer,
        System.Privileged)
    {
        SystemRoot = System.Root,
    };

    /// <inheritdoc />
    public void Dispose() => System.Dispose();
}
