using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A physical host with apt whose processor is from GenuineIntel.</summary>
[SupportedOSPlatform("linux")]
internal sealed class CpuScenario : IDisposable
{
    /// <summary>Creates a host without the package.</summary>
    public CpuScenario()
    {
        System.Write("proc/cpuinfo", "processor\t: 0\nvendor_id\t: GenuineIntel\n\nprocessor\t: 1\nvendor_id\t: GenuineIntel\n");
        System.Changed = _ => Package = new ProcessOutput(0, "installed");
        System.Reads = run => run.FileName switch
        {
            "/usr/bin/systemd-detect-virt" => Virtualization,
            "/usr/bin/dpkg-query" when run.Arguments is ["-W", "-f=${db:Status-Status}", "--", "intel-microcode"] => Package,
            _ => null,
        };
    }

    /// <summary>Gets the host.</summary>
    public SystemScenario System { get; } = new();

    /// <summary>Gets or sets what <c>systemd-detect-virt</c> prints.</summary>
    public ProcessOutput Virtualization { get; set; } = new(1, "none\n");

    /// <summary>Gets or sets what <c>dpkg-query</c> prints.</summary>
    public ProcessOutput Package { get; set; } = new(1, string.Empty, "no packages found");

    /// <summary>Creates the step.</summary>
    public CpuPackagesStep Step() =>
        new(new CpuPackagesDeclaration(new Dictionary<string, string> { ["GenuineIntel"] = "intel-microcode" }), System.Observer, System.Privileged)
        {
            SystemRoot = System.Root,
        };

    /// <inheritdoc />
    public void Dispose() => System.Dispose();
}
