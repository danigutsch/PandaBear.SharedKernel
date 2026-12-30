namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>The registered fonts of an account, in memory.</summary>
internal sealed class FakeFontStore : IFontStore
{
    /// <summary>Gets the files by the names of their entries.</summary>
    public Dictionary<string, string> Entries { get; } = [];

    /// <summary>Gets or sets whether Windows reports success for an entry that it does not keep.</summary>
    public bool LosesWrites { get; set; }

    /// <inheritdoc />
    public string? Registered(string name) => Entries.GetValueOrDefault(name);

    /// <inheritdoc />
    public void Register(string name, string file)
    {
        if (!LosesWrites)
        {
            Entries[name] = file;
        }
    }
}
