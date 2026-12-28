using System.ComponentModel;

namespace SharedKernel.Secrets;

/// <summary>Starts a program with one secret value in its environment. The value reaches no argument, no file and no other process.</summary>
internal static class RunOperation
{
    private const int NoSuchFile = 2;

    /// <summary>Runs the program and returns its exit code, or one of <see cref="RunExitCodes"/> with a line in <paramref name="error"/>.</summary>
    /// <exception cref="InvalidOperationException">The settings are invalid, the file does not match its creation rule, or the value cannot be read, decrypted or used.</exception>
    public static async Task<int> Run(string root, SecretsPrograms programs, RunSettings settings, TextWriter error, CancellationToken cancellationToken)
    {
        CheckSource(settings);
        RunEnvironment.CheckNames(settings);
        var rulesRoot = RulesLocation.Resolve(root, settings.RulesRoot);
        if (RunProgram.Problem(settings.Program) is { } problem)
        {
            _ = await EscapedOutput.Failure(error, problem.Message, cancellationToken).ConfigureAwait(false);
            return problem.ExitCode;
        }

        // WHY: Key material in an argument or a passed variable is refused without the value, so nothing is read or decrypted for it.
        _ = Request(settings, value: string.Empty);

        var value = settings.OpenValue is { } open
            ? await RunValue.Read(open, cancellationToken).ConfigureAwait(false)
            : await Decrypt(root, rulesRoot, programs, settings, cancellationToken).ConfigureAwait(false);
        var request = Request(settings, value);
        cancellationToken.ThrowIfCancellationRequested();

        // WHY: The decryption or the read of the input takes time, and the program can change meanwhile.
        if (RunProgram.Problem(settings.Program) is { } change)
        {
            _ = await EscapedOutput.Failure(error, change.Message, cancellationToken).ConfigureAwait(false);
            return change.ExitCode;
        }

        try
        {
            return await programs.Runner.RunAttached(request, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception) when (exception.InnerException is Win32Exception)
        {
            _ = await EscapedOutput.Failure(error, exception.Message, cancellationToken).ConfigureAwait(false);
            return exception.InnerException is Win32Exception { NativeErrorCode: NoSuchFile } ? RunExitCodes.NotFound : RunExitCodes.CannotStart;
        }
        catch (OperationCanceledException)
        {
            return RunExitCodes.Killed;
        }
    }

    private static async Task<string> Decrypt(string root, string rulesRoot, SecretsPrograms programs, RunSettings settings, CancellationToken cancellationToken)
    {
        var identity = AgeIdentityRef.Create(settings.IdentityPath);
        var reference = SecretRef.Create(settings.Secret);
        if (identity.IsFailure || reference.IsFailure)
        {
            throw new InvalidOperationException((identity.ErrorDetails ?? reference.ErrorDetails)!.Detail);
        }

        var rules = await SecretsConfigurationFile.Read(rulesRoot, cancellationToken).ConfigureAwait(false);
        var document = await VerifiedSopsDocument.Read(root, reference.Value.File, rules, VerifiedSopsDocument.MaxBytes, cancellationToken).ConfigureAwait(false);
        if (document.IsFailure)
        {
            throw new InvalidOperationException(document.ErrorDetails.Detail);
        }

        var decrypted = await document.Value.DecryptValue(programs.Sops(), reference.Value, identity.Value, cancellationToken).ConfigureAwait(false);
        if (decrypted.IsFailure)
        {
            throw new InvalidOperationException(decrypted.ErrorDetails.Detail);
        }

        // WHY: The program can run for days, so the bytes are cleared before it starts. The text itself cannot be cleared.
        using var secret = decrypted.Value;
        return RunValue.Text(secret.AsSpan(), "The decrypted value");
    }

    private static void CheckSource(RunSettings settings)
    {
        if (settings.Secret is null == settings.OpenValue is null)
        {
            throw new InvalidOperationException("Set either the secret of an encrypted file or the stream that holds the value.");
        }

        if (settings.OpenValue is not null && (settings.IdentityPath ?? settings.RulesRoot) is not null)
        {
            throw new InvalidOperationException("An identity and a root of the rules belong to an encrypted file, not to a stream that holds the value.");
        }
    }

    private static ToolRequest Request(RunSettings settings, string value)
    {
        try
        {
            return new ToolRequest(settings.Program, settings.Arguments, RunEnvironment.Create(settings, value)) { EndsGracefully = true, HasEndedInput = settings.OpenValue is not null };
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException("The program does not receive age key material, neither as an argument nor in a variable.", exception);
        }
    }
}
