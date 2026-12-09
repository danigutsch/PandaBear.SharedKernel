using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>endpoints</c> commands against a declaration and the files next to it, and keeps the transcript of each run.</summary>
internal sealed class EndpointsFixture : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the directory that the declaration and its files are written to.</summary>
    internal string Directory => directory.Path;

    /// <summary>Gets the moment that the clock of every run reports, with whole seconds.</summary>
    internal DateTimeOffset Now { get; } = DateTimeOffset.FromUnixTimeSeconds(TimeProvider.System.GetUtcNow().ToUnixTimeSeconds());

    /// <summary>Gets or sets the transport that link checks use, or <see langword="null"/> for the real one.</summary>
    internal Func<HttpMessageHandler>? Transport { get; set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    internal int Transports { get; private set; }

    /// <summary>Writes a file next to the declaration.</summary>
    /// <param name="name">The relative path, with <c>/</c> separators.</param>
    /// <param name="content">The text.</param>
    internal void Write(string name, string content)
    {
        var path = Path.Join(directory.Path, name);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Runs <c>endpoints &lt;kind&gt; verify</c> and returns the exit code and the complete transcript.</summary>
    /// <param name="kind"><c>certificates</c>, <c>listeners</c> or <c>links</c>.</param>
    /// <param name="declaration">The declaration to write.</param>
    /// <param name="timeout">The deadline argument.</param>
    /// <param name="missing">Points the command at a declaration that does not exist.</param>
    internal async Task<(int ExitCode, string Output)> Run(string kind, string declaration, string timeout = "5", bool missing = false)
    {
        var path = Path.Join(directory.Path, "private-endpoints.yml");
        if (!missing)
        {
            await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        }

        var operation = new EndpointsOperator(Transport is null ? null : Open, new FixedTimeProvider(Now));
        var root = new RootCommand { EndpointsCommandLine.Create(operation) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["endpoints", kind, "verify", "--site", path, "--timeout", timeout]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain("private-endpoints", StringComparison.Ordinal);
        transcript.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        return (result, transcript);

        HttpMessageHandler Open()
        {
            Transports++;
            return Transport!();
        }
    }

    /// <summary>Removes the temporary files.</summary>
    public void Dispose() => directory.Dispose();
}
