namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Reads a command line of the GitHub CLI as the bridge for <c>github.com</c> does.</summary>
internal static class BridgedCommandLine
{
    /// <summary>Splits at every space.</summary>
    public static string[] Words(string commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        return commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Splits at every <c>|</c> without spaces around it.</summary>
    public static string[] Split(string commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        var arguments = commandLine.Replace(" | ", "\0", StringComparison.Ordinal).Split('|');
        return [.. arguments.Select(static argument => argument.Replace("\0", " | ", StringComparison.Ordinal))];
    }

    /// <summary>Reports whether the bridge lets the arguments pass.</summary>
    public static bool Passes(params string[] arguments)
    {
        try
        {
            _ = new GitHubCliArguments("github.com").IsAuthentication(arguments);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
