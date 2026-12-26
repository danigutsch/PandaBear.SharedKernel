namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>An account whose environment selects no container engine, whatever the process of the tests has. A test that sets a variable fails.</summary>
internal sealed class EmptyEngineEnvironment : IEngineClientEnvironment
{
    /// <inheritdoc />
    public string? Persistent(string name) => null;

    /// <inheritdoc />
    public string? Session(string name) => null;

    /// <inheritdoc />
    public void SetPersistent(string name, string value) => throw new InvalidOperationException($"The host got {name}.");
}
