namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which variables PowerShell gets on Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "PowerShellProfile")]
public sealed class PowerShellEnvironmentTests
{
    [Fact]
    public void A_windows_shell_gets_only_the_variables_that_it_needs()
    {
        // Arrange
        PowerShellEnvironment environment = new(@"C:\Windows", @"C:\Windows\System32", @"C:\Users\example", @"C:\Local", @"C:\Roaming", @"C:\Programs");

        // Act
        var variables = environment.Variables(@"C:\Temporary");

        // Assert
        variables.Select(static pair => $"{pair.Key}={pair.Value}").Order(StringComparer.Ordinal).ToArray().ShouldBe(
        [
            @"APPDATA=C:\Roaming",
            @"LOCALAPPDATA=C:\Local",
            @"PATH=C:\Windows\System32;C:\Windows",
            @"ProgramFiles=C:\Programs",
            @"SystemRoot=C:\Windows",
            @"TEMP=C:\Temporary",
            @"TMP=C:\Temporary",
            @"USERPROFILE=C:\Users\example",
            @"windir=C:\Windows",
        ]);
    }

    [Fact(SkipType = typeof(PowerShellEnvironmentTests), SkipUnless = nameof(IsWindowsWithPowerShell), Skip = "Windows with PowerShell 7.4 or later is not available.")]
    public async Task The_real_shell_reads_a_profile_with_the_reduced_environment()
    {
        // Arrange
        PowerShellProgram program = new(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        // Act
        var profile = await program.Profile(TestContext.Current.CancellationToken);
        var syntax = await program.Read(". 'C:\\example.ps1'\r\nreturn", TestContext.Current.CancellationToken);

        // Assert
        profile.ShouldEndWith(@"\PowerShell\Microsoft.PowerShell_profile.ps1", StringComparison.Ordinal);
        profile.ShouldStartWith(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), StringComparison.OrdinalIgnoreCase);
        syntax.Sources.ShouldBe([@"C:\example.ps1"]);
        syntax.Stop.ShouldBe(20);
    }

    /// <summary>Gets whether the real shell of a Windows is there.</summary>
    public static bool IsWindowsWithPowerShell => OperatingSystem.IsWindows() && PowerShell.IsAvailable;
}
