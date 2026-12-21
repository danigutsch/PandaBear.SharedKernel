using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Runs the actual executable when only one standard stream is attached to a Linux terminal.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class TerminalRedirectionTests
{
    /// <summary>The skip reason of a test that needs Linux <c>script</c>, <c>dotnet</c>, and a memory-backed directory.</summary>
    public const string UnavailableReason = "Requires Linux script, dotnet and a memory-backed directory.";

    /// <summary>Gets whether util-linux can create a pseudo-terminal for the framework-dependent executable.</summary>
    public static bool Available => OperatingSystem.IsLinux() && FileSystemProbes.IsSharedMemoryTmpfs && File.Exists("/usr/bin/script") && RealPrograms.Find("dotnet") is not null;

    [Theory(SkipUnless = nameof(Available), Skip = UnavailableReason)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task One_redirected_stream_keeps_the_browser_in_metadata_mode_and_refuses_the_private_editor(bool redirectInput, bool privateEditor)
    {
        // Arrange
        using var root = MemoryRoot.Create();
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(root.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        string buffer = Path.Combine(root.Path, "buffer");
        const string example = "synthetic-document";
        await File.WriteAllTextAsync(buffer, example, TestContext.Current.CancellationToken);
        var environment = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["SHELL"] = "/bin/sh",
            ["HOME"] = root.Path,
            ["TMPDIR"] = root.Path,
            ["DOTNET_RUNNER"] = RealPrograms.Find("dotnet")!,
            ["CLI_DLL"] = Path.Combine(AppContext.BaseDirectory, "SharedKernel.Secrets.Tool.dll"),
        };

        // WHY: script allocates both terminal descriptors; the POSIX redirection changes just the selected one.
        // Paths are carried in environment variables and expanded as single arguments.
        string invocation = privateEditor ? "--edit-sops-buffer \"$HOME/buffer\"" : "browse --root \"$HOME\"";
        string command = redirectInput
            ? $"exec </dev/null; test -t 1 && exec \"$DOTNET_RUNNER\" \"$CLI_DLL\" {invocation}"
            : $"exec >\"$HOME/output\"; test -t 0 && exec \"$DOTNET_RUNNER\" \"$CLI_DLL\" {invocation}";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        // Act
        using var result = await new SystemToolRunner().Run(new ToolRequest("/usr/bin/script", ["-qec", command, "/dev/null"], environment), timeout.Token);

        // Assert
        result.ExitCode.ShouldBe(privateEditor ? ToolExitCodes.NoResult : ToolExitCodes.Success, result.StandardError);
        string preserved = await File.ReadAllTextAsync(buffer, TestContext.Current.CancellationToken);
        preserved.ShouldBe(example);
        string output = redirectInput ? Encoding.UTF8.GetString(result.StandardOutput.AsSpan()) : await File.ReadAllTextAsync(Path.Combine(root.Path, "output"), TestContext.Current.CancellationToken);
        if (!privateEditor)
        {
            output.ShouldContain("No encrypted files found.", StringComparison.Ordinal);
        }
        output.ShouldNotContain(example, StringComparison.Ordinal);
    }
}
