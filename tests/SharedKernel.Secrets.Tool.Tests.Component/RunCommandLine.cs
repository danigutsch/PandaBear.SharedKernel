namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Command lines of <c>run</c> with the programs they start.</summary>
internal static class RunCommandLine
{
    /// <summary>Gets the required options.</summary>
    public static string[] Options => ["--identity", "/keys/id.txt", "--secret", SecretsToolScenario.SecretFile + "#db.password", "--variable", "CLIENT_KEY"];

    /// <summary>Runs <c>run</c> with the required options and further words.</summary>
    public static async Task<ToolRun> Run(SecretsToolScenario repository, IToolRunner runner, params string[] words) =>
        await SecretsToolHarness.Run(repository.Root, runner, SecretsToolHarness.ResolveAll, standardInput: null, variables: null, ["run", .. Options, .. words]);

    /// <summary>Writes a program and returns its path.</summary>
    public static string Program(SecretsToolScenario repository) => Script(repository, "client", "exit 0");

    /// <summary>Writes an executable script that only its owner can change and returns its path.</summary>
    public static string Script(SecretsToolScenario repository, string name, string content)
    {
        repository.Write(name, "#!/bin/sh\n" + content + "\n");
        var path = repository.PathOf(name);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return path;
    }
}
