using Microsoft.Extensions.Logging;

namespace SharedKernel.ChangeSignals.Tests.Unit;

/// <summary>A logger factory that creates every logger from one provider, so a test needs no logging package.</summary>
internal sealed class SingleProviderLoggerFactory(ILoggerProvider provider) : ILoggerFactory
{
    /// <inheritdoc />
    public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => provider.CreateLogger(categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
