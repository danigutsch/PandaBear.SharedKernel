using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Secrets;

/// <summary>Starts a program with one decrypted value in its environment. The value reaches no argument, no file and no other process.</summary>
internal static class RunOperation
{
    private const int MaxValueBytes = 64 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Runs the program and returns its exit code.</summary>
    /// <exception cref="InvalidOperationException">The settings are invalid, the file does not match its creation rule, the value cannot be decrypted or used, or the program cannot be started.</exception>
    public static async Task<int> Run(string root, SecretsPrograms programs, RunSettings settings, CancellationToken cancellationToken)
    {
        CheckNames(settings);
        if (!Path.IsPathFullyQualified(settings.Program))
        {
            throw new InvalidOperationException("The program must be an absolute path.");
        }

        var identity = AgeIdentityRef.Create(settings.IdentityPath);
        var reference = SecretRef.Create(settings.Secret);
        if (identity.IsFailure || reference.IsFailure)
        {
            throw new InvalidOperationException((identity.ErrorDetails ?? reference.ErrorDetails)!.Detail);
        }

        var document = await VerifiedSopsDocument.Read(root, reference.Value.File, VerifiedSopsDocument.MaxBytes, cancellationToken).ConfigureAwait(false);
        if (document.IsFailure)
        {
            throw new InvalidOperationException(document.ErrorDetails.Detail);
        }

        var decrypted = await document.Value.DecryptValue(programs.Sops(), reference.Value, identity.Value, cancellationToken).ConfigureAwait(false);
        if (decrypted.IsFailure)
        {
            throw new InvalidOperationException(decrypted.ErrorDetails.Detail);
        }

        using var secret = decrypted.Value;
        return await programs.Runner.RunAttached(Request(settings, Text(secret)), cancellationToken).ConfigureAwait(false);
    }

    private static void CheckNames(RunSettings settings)
    {
        if (settings.VariableNames.Count == 0 || !settings.VariableNames.Concat(settings.PassedVariableNames).All(IsName))
        {
            throw new InvalidOperationException("A variable name needs letters, digits or '_', and does not start with a digit. Name at least one variable for the value.");
        }

        if (settings.VariableNames.Any(name => RunSettings.InheritedVariableNames.Contains(name, StringComparer.OrdinalIgnoreCase) || settings.PassedVariableNames.Contains(name, StringComparer.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("A variable cannot hold both the value and the content that the host gives it.");
        }

        if (settings.VariableNames.Concat(settings.PassedVariableNames).Any(ProcessEnvironment.IsForgeTokenVariable))
        {
            throw new InvalidOperationException($"No child process receives a forge token variable ({string.Join(", ", ProcessEnvironment.ForgeTokenVariableNames)}).");
        }
    }

    private static bool IsName(string name) =>
        name.Length is > 0 and <= 256 && !char.IsAsciiDigit(name[0]) && name.All(static character => char.IsAsciiLetterOrDigit(character) || character == '_');

    private static string Text(SecretBytes secret)
    {
        try
        {
            var text = secret.Length is > 0 and <= MaxValueBytes ? StrictUtf8.GetString(secret.AsSpan()) : string.Empty;
            return text.Length > 0 && !text.Contains('\0', StringComparison.Ordinal)
                ? text
                : throw new InvalidOperationException("The decrypted value must be text of 1 byte to 64 KiB without null characters.");
        }
        catch (DecoderFallbackException)
        {
            // WHY: The exception holds the bytes that could not be decoded.
            throw new InvalidOperationException("The decrypted value is not UTF-8 text.");
        }
    }

    private static ToolRequest Request(RunSettings settings, string value)
    {
        Dictionary<string, string> environment = new(StringComparer.Ordinal);
        foreach (var name in RunSettings.InheritedVariableNames.Concat(settings.PassedVariableNames))
        {
            if (settings.HostEnvironment.TryGetValue(name, out var held))
            {
                environment[name] = name == "PATH" ? AbsoluteDirectories(held) : held;
            }
        }

        foreach (var name in settings.VariableNames)
        {
            environment[name] = value;
        }

        try
        {
            return new ToolRequest(settings.Program, settings.Arguments, environment);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException("The program does not receive age key material, neither as an argument nor in a variable.", exception);
        }
    }

    private static string AbsoluteDirectories(string path) =>
        string.Join(Path.PathSeparator, path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Where(Path.IsPathFullyQualified));
}
