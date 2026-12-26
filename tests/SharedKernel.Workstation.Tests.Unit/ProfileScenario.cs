using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A managed PowerShell profile with one block.</summary>
internal static class ProfileScenario
{
    /// <summary>The profile that PowerShell reads outside Windows, so only one file is managed.</summary>
    public const string Target = ".config/powershell/Microsoft.PowerShell_profile.ps1";

    /// <summary>The content of the block.</summary>
    public const string Body = "Set-Alias example Get-ChildItem";

    /// <summary>Creates the step.</summary>
    public static HomeFilesStep Step(HomeScenario home, string source = Body) => home.WithSource("profile.ps1", source + "\n").Step(
        new HomeFilesDeclaration([new HomeFile("profile.ps1", Target, "powershell-profile")], powerShell: new PowerShellDeclaration("# BEGIN example", "# END example")));

    /// <summary>Returns the block as the step writes it.</summary>
    public static string Block(string newLine, string body = Body) =>
        $"# BEGIN example {AuthorizedKeysText.Digest(Encoding.UTF8.GetBytes(body))}{newLine}{body}{newLine}# END example";
}
