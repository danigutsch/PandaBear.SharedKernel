namespace SharedKernel.AI.Agents;

/// <summary>Has no services. The skill tools refuse to work without a provider, but ask it for nothing.</summary>
internal sealed class NoServices : IServiceProvider
{
    /// <inheritdoc />
    public object? GetService(Type serviceType) => null;
}
