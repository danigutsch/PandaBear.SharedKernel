namespace SharedKernel.Workstation;

/// <summary>The environment variables of the Windows account that runs the process. On another system nothing is persistent.</summary>
public sealed class WindowsEngineClientEnvironment : IEngineClientEnvironment
{
    /// <inheritdoc />
    public string? Persistent(string name) =>
        Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User) ?? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine);

    /// <inheritdoc />
    public string? Session(string name) => Environment.GetEnvironmentVariable(name);

    /// <inheritdoc />
    public void SetPersistent(string name, string value) => Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.User);
}
