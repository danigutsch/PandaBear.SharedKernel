using Microsoft.Extensions.AI;
using SharedKernel.Testing;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>A temporary workspace and its tools.</summary>
internal sealed class TestFiles : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Creates the directory.</summary>
    public TestFiles()
    {
        Root = Directory.CreateDirectory(Path.Join(_directory.Path, "work")).FullName;
        Workspace = new AgentWorkspace(Root);
    }

    /// <summary>Gets the path of the workspace.</summary>
    public string Root { get; }

    /// <summary>Gets or sets the workspace.</summary>
    public AgentWorkspace Workspace { get; set; }

    /// <summary>Returns the full path of a file.</summary>
    public string At(string path) => Path.Join(Root, path);

    /// <summary>Returns the content of a file.</summary>
    public string Text(string path) => File.ReadAllText(At(path));

    /// <summary>Writes a file and the directories above it.</summary>
    public TestFiles Add(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(path))!);
        File.WriteAllText(At(path), text);
        return this;
    }

    /// <summary>Calls a file tool.</summary>
    public async Task<string> Call(string tool, AIFunctionArguments arguments)
    {
        var tools = AgentTools.ForReading(Workspace).Concat(AgentTools.ForChanging(Workspace));
        var result = await tools.Single(function => function.Name == tool).InvokeAsync(arguments, TestContext.Current.CancellationToken);
        return result.ShouldBeOfType<string>();
    }

    /// <summary>Calls a file tool that refuses, and returns why.</summary>
    public async Task<string> Refusal(string tool, AIFunctionArguments arguments)
    {
        Func<Task> call = async () => await Call(tool, arguments);
        var exception = await call.ShouldThrow<AgentToolException>();
        return exception.Message;
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
