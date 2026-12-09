using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Stands in for <c>sops filestatus</c>: it answers by file name, records every start and can be absent.</summary>
internal sealed class FakeSops : IProcessRunner, IExecutableResolver
{
    private readonly Dictionary<string, (int Exit, string Output, string Error)> answers = new(StringComparer.Ordinal);

    /// <summary>Gets or sets whether <c>sops</c> is on the path.</summary>
    internal bool Present { get; set; } = true;

    /// <summary>Gets or sets whether starting the program fails.</summary>
    internal bool Crashes { get; set; }

    /// <summary>Gets the start information of every run.</summary>
    internal List<ProcessStartInfo> Starts { get; } = [];

    /// <summary>Makes the program answer for one file name.</summary>
    internal void Answer(string name, int exit, string output, string error = "") => answers[name] = (exit, output, error);

    /// <inheritdoc />
    public string? Find(string command) => Present && command == "sops" ? Path.Join(Path.GetTempPath(), "fake-sops") : null;

    /// <inheritdoc />
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        Starts.Add(startInfo);
        if (Crashes)
        {
            throw new InvalidOperationException("private start failure");
        }

        var (exit, output, error) = answers.GetValueOrDefault(Path.GetFileName(startInfo.ArgumentList[^1]), (0, "{\"encrypted\":true}", string.Empty));
        return Task.FromResult(new ProcessOutput(exit, output, error));
    }
}
