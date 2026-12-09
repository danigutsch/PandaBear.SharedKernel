using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks the guest's PostgreSQL 17 identity through the same native control-file header used by PostgreSQL.</summary>
public sealed class PaperlessDatabaseIdentityTests
{
    /// <summary>Indicates that the Linux native filesystem checks are available.</summary>
    public static bool Linux => OperatingSystem.IsLinux();

    [Theory(SkipUnless = nameof(Linux), Skip = "The managed guest uses POSIX storage and PostgreSQL.")]
    [InlineData("primary", true)]
    [InlineData("wrong-major", false)]
    [InlineData("standby.signal", false)]
    [InlineData("recovery.signal", false)]
    [InlineData("empty-header", false)]
    [InlineData("truncated", false)]
    [InlineData("control-link", false)]
    [InlineData("directory-link", false)]
    public async Task The_deployment_retains_a_complete_primary_control_file_from_the_qualified_major(string scenario, bool valid)
    {
        using var root = new TemporaryDirectory();
        var data = Path.Join(root.Path, "pg");
        var global = Directory.CreateDirectory(Path.Join(data, "global"));
        var control = Path.Join(global.FullName, "pg_control");
        const ulong identifier = 6_581_356_218_300_017_123;
        var bytes = new byte[scenario == "truncated" ? 9 : 8192];
        BitConverter.GetBytes(scenario == "empty-header" ? 0 : identifier).CopyTo(bytes, 0);
        await File.WriteAllBytesAsync(control, bytes, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(data, "PG_VERSION"), scenario == "wrong-major" ? "18" : "17", TestContext.Current.CancellationToken);
        if (scenario is "standby.signal" or "recovery.signal")
        {
            await File.WriteAllTextAsync(Path.Join(data, scenario), "", TestContext.Current.CancellationToken);
        }
        else if (scenario == "control-link")
        {
            File.Move(control, control + ".retained");
            File.CreateSymbolicLink(control, control + ".retained");
        }
        else if (scenario == "directory-link")
        {
            var link = Path.Join(root.Path, "linked");
            Directory.CreateSymbolicLink(link, data);
            data = link;
        }

        var command = ServiceGuest.Script(GuestPaperlessFiles.Inspect + "\npaperless_database_id \"$1\"", data);
        command.RedirectStandardOutput = true;
        var result = await new SystemProcessRunner().Run(command, null, TestContext.Current.CancellationToken);
        result.ExitCode.ShouldBe(valid ? 0 : 1);
        result.StandardOutput.ShouldBe(valid ? identifier.ToString(CultureInfo.InvariantCulture) : "");
    }
}
