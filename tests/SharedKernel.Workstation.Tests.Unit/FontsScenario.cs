namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A Windows account that declares one font in its home directory.</summary>
internal sealed class FontsScenario : IDisposable
{
    /// <summary>The name of the entry of the font.</summary>
    public const string Entry = "Example (TrueType)";

    private readonly TemporaryDirectory _home = new();

    /// <summary>Gets the home directory.</summary>
    public string Home => _home.Path;

    /// <summary>Gets the path of the font.</summary>
    public string File => Path.Join(Home, "Example.ttf");

    /// <summary>Gets the registered fonts.</summary>
    public FakeFontStore Store { get; } = new();

    /// <summary>Puts the font into the home directory.</summary>
    public void Download() => System.IO.File.WriteAllText(File, string.Empty);

    /// <summary>Creates the step.</summary>
    public FontsStep Step() => new(new FontsDeclaration(["Example.ttf"]), Home, Store);

    /// <inheritdoc />
    public void Dispose() => _home.Dispose();
}
