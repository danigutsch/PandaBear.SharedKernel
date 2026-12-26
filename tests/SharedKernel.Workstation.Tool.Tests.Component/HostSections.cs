namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Creates a physical Linux host that differs from every section about the desktop and the host.</summary>
internal static class HostSections
{
    /// <summary>Creates the host.</summary>
    public static WorkstationHarness Create()
    {
        // WHY: Podman is declared by an absolute path, which must exist on every system that runs the tests.
        var podman = typeof(HostSections).Assembly.Location.Replace("\\", "/", StringComparison.Ordinal);
        WorkstationHarness harness = new(
            $$"""
            "dconf": { "settings": { "/org/example/theme": "'dark'" } },
            "account": { "groups": ["render"] },
            "systemdDropIns": {
              "files": [{ "unit": "example.service", "name": "50-example.conf", "settings": { "Service": { "MemoryMax": "1G" } } }]
            },
            "markerFiles": { "paths": ["/etc/containers/nodocker"] },
            "cpuPackages": { "vendors": { "ExampleVendor": "example-microcode" } },
            "podmanMachine": { "program": "{{podman}}" }
            """,
            Answer);
        harness.Write("usr/bin/dconf", string.Empty);
        harness.Write("proc/cpuinfo", "vendor_id\t: ExampleVendor\n");
        return harness;
    }

    private static ProcessOutput Answer(RecordedProcessRun run) => (Path.GetFileName(run.FileName), run.Arguments is [.., var last] ? last : null) switch
    {
        ("id", _) => new ProcessOutput(0, "1000\n"),
        ("getent", "1000") => new ProcessOutput(0, "example:x:1000:1000::/home/example:/bin/bash\n"),
        ("getent", _) => new ProcessOutput(0, "render:x:990:\n"),
        ("systemctl", _) => new ProcessOutput(0, "LoadState=loaded\nNeedDaemonReload=no\n"),
        ("systemd-detect-virt", _) => new ProcessOutput(1, "none\n"),
        ("dpkg-query", _) => new ProcessOutput(1, string.Empty),
        _ => new ProcessOutput(0, string.Empty),
    };
}
