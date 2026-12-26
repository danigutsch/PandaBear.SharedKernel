namespace SharedKernel.Workstation;

/// <summary>The environment variables that select a container engine for the programs of a Windows account.</summary>
public interface IEngineClientEnvironment
{
    /// <summary>Returns the value that new programs of the account get, or <see langword="null"/>.</summary>
    /// <param name="name">The name of the variable.</param>
    /// <returns>The value for the account, or else the value for the host.</returns>
    string? Persistent(string name);

    /// <summary>Returns the value that this process has, or <see langword="null"/>.</summary>
    /// <param name="name">The name of the variable.</param>
    /// <returns>The value.</returns>
    string? Session(string name);

    /// <summary>Sets a variable for the new programs of the account.</summary>
    /// <param name="name">The name of the variable.</param>
    /// <param name="value">The value.</param>
    void SetPersistent(string name, string value);
}
