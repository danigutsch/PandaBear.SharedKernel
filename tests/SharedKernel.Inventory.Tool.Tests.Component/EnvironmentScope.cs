namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Sets environment variables for the length of a test and puts back what was there.</summary>
internal sealed class EnvironmentScope : IDisposable
{
    private readonly Dictionary<string, string?> before;

    /// <summary>Remembers the current value of each variable.</summary>
    /// <param name="names">The variable names.</param>
    internal EnvironmentScope(params string[] names) => before = names.ToDictionary(static name => name, static name => Environment.GetEnvironmentVariable(name), StringComparer.Ordinal);

    /// <summary>Gets the names of the variables.</summary>
    internal IEnumerable<string> Names => before.Keys;

    /// <summary>Gives every variable the same value.</summary>
    /// <param name="value">The value.</param>
    internal void SetAll(string value)
    {
        foreach (var name in before.Keys)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }

    /// <summary>Restores every variable.</summary>
    public void Dispose()
    {
        foreach (var (name, value) in before)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }
}
