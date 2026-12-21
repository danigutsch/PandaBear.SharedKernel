namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Sets environment variables for the length of a test and puts back what was there.</summary>
/// <remarks>Remembers the current value of each variable.</remarks>
/// <param name="names">The variable names.</param>
internal sealed class EnvironmentScope(params string[] names) : IDisposable
{
    private readonly Dictionary<string, string?> before = names.ToDictionary(static name => name, static name => Environment.GetEnvironmentVariable(name), StringComparer.Ordinal);

    /// <summary>Gets the names of the variables.</summary>
    public IEnumerable<string> Names => before.Keys;

    /// <summary>Gives every variable the same value.</summary>
    /// <param name="value">The value.</param>
    public void SetAll(string value)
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
