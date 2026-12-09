namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Sets a process environment variable for one test and removes it afterwards.</summary>
internal sealed class ScopedEnvironmentVariable : IDisposable
{
    private readonly string name;

    /// <summary>Sets the variable.</summary>
    /// <param name="name">The unique variable name.</param>
    /// <param name="value">The value.</param>
    internal ScopedEnvironmentVariable(string name, string value)
    {
        this.name = name;
        Environment.SetEnvironmentVariable(name, value);
    }

    /// <summary>Removes the variable.</summary>
    public void Dispose() => Environment.SetEnvironmentVariable(name, null);
}
