namespace SharedKernel.Workstation;

/// <summary>The fonts that Windows has registered for one account.</summary>
internal interface IFontStore
{
    /// <summary>Returns the file of an entry, or <see langword="null"/> without one.</summary>
    string? Registered(string name);

    /// <summary>Registers a file for the next sign-in, and offers it to the programs that run now.</summary>
    void Register(string name, string file);
}
