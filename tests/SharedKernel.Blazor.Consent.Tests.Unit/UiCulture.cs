using System.Globalization;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Sets the current UI culture of the test and puts the previous one back when disposed.</summary>
internal sealed class UiCulture : IDisposable
{
    private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

    /// <summary>Initializes the scope.</summary>
    /// <param name="name">The culture name.</param>
    public UiCulture(string name) => CultureInfo.CurrentUICulture = new CultureInfo(name);

    /// <inheritdoc />
    public void Dispose() => CultureInfo.CurrentUICulture = _previous;
}
