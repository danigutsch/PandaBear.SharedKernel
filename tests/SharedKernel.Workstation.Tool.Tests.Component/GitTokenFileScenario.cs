using System.Text;
using SharedKernel.GitHubApp;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>A host with a token file, and Git that asks the helper for the credential of one user of one address.</summary>
internal sealed class GitTokenFileScenario : IDisposable
{
    /// <summary>The lines with which Git names the address of the token.</summary>
    public const string Description = "protocol=https\nhost=forge.example.invalid\n";

    /// <summary>The token that no message may have.</summary>
    public const string Token = "synthetic-token";

    private readonly WorkstationHarness _harness = new(string.Empty);

    /// <summary>Creates the host and the token file.</summary>
    public GitTokenFileScenario()
    {
        File = Path.Combine(_harness.Root, "token");
        TokenFile.Write(File, Token);
    }

    /// <summary>Gets the directory of the host.</summary>
    public string Root => _harness.Root;

    /// <summary>Gets or sets the address of the token.</summary>
    public string Address { get; set; } = "https://forge.example.invalid";

    /// <summary>Gets or sets the user of the token.</summary>
    public string UserName { get; set; } = "example-agent";

    /// <summary>Gets or sets the file that the helper reads.</summary>
    public string File { get; set; }

    /// <summary>Runs the helper as Git does, with the description of a credential on standard input.</summary>
    /// <param name="operation">The operation that Git names.</param>
    /// <param name="description">The lines of Git.</param>
    /// <returns>The run, whose output is what the helper answered to Git.</returns>
    public async Task<CommandRun> Ask(string operation, string description)
    {
        _harness.Input = description;
        _harness.OutputStream.SetLength(0);
        var run = await _harness.Run("git-token-file", "--address", Address, "--username", UserName, "--file", File, operation);
        return new CommandRun(run.ExitCode, run.Output + Encoding.UTF8.GetString(_harness.OutputStream.ToArray()), run.Error);
    }

    /// <inheritdoc />
    public void Dispose() => _harness.Dispose();
}
