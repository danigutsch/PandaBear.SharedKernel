using Microsoft.Extensions.AI;
using Microsoft.Extensions.Time.Testing;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>A session with a scripted model, a clock that stands still, and one tool.</summary>
internal sealed class TestSession
{
    /// <summary>Gets the model.</summary>
    public ScriptedModel Model { get; } = new();

    /// <summary>Gets the steps.</summary>
    public MemoryLog Log { get; } = new();

    /// <summary>Gets the clock.</summary>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero));

    /// <summary>Gets or sets the assignment. Its tool <c>echo</c> returns what <see cref="Echo"/> makes of its text.</summary>
    public AgentAssignment Assignment { get; set; }

    /// <summary>Gets or sets what the tool does.</summary>
    public Func<string, string> Echo { get; set; } = static text => text;

    /// <summary>Creates the assignment.</summary>
    public TestSession() => Assignment = new AgentAssignment("plan", "Be careful.", "Do it.")
    {
        Tools = [AIFunctionFactory.Create((string text) => Echo(text), "echo", "Returns the text.")],
    };

    /// <summary>Creates a call of the tool.</summary>
    public static FunctionCallContent Call(string id, string text = "hi") => ScriptedModel.Call(id, "echo", new() { ["text"] = text });

    /// <summary>Runs the session.</summary>
    public async Task<AgentResult> Run(CancellationToken? ct = null) => await new AgentRunner(Model, Clock).Run(Assignment, Log, ct ?? TestContext.Current.CancellationToken);
}
