using System.ComponentModel;
using System.Text;

namespace SharedKernel.Secrets;

/// <summary>Starts a program with one decrypted value in its environment. The value reaches no argument, no file and no other process.</summary>
internal static class RunOperation
{
    private const int MaxValueBytes = 64 * 1024;
    private const int NoSuchFile = 2;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Runs the program and returns its exit code, or one of <see cref="RunExitCodes"/> with a line in <paramref name="error"/>.</summary>
    /// <exception cref="InvalidOperationException">The settings are invalid, the file does not match its creation rule, or the value cannot be decrypted or used.</exception>
    public static async Task<int> Run(string root, SecretsPrograms programs, RunSettings settings, TextWriter error, CancellationToken cancellationToken)
    {
        RunEnvironment.CheckNames(settings);
        var rulesRoot = RulesLocation.Resolve(root, settings.RulesRoot);
        if (RunProgram.Problem(settings.Program) is { } problem)
        {
            _ = await EscapedOutput.Failure(error, problem.Message, cancellationToken).ConfigureAwait(false);
            return problem.ExitCode;
        }

        var request = Request(settings, await Value(root, rulesRoot, programs, settings, cancellationToken).ConfigureAwait(false));
        cancellationToken.ThrowIfCancellationRequested();

        // WHY: The decryption takes time, and the program can change meanwhile.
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

    private static async Task<string> Value(string root, string rulesRoot, SecretsPrograms programs, RunSettings settings, CancellationToken cancellationToken)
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
        return Text(secret);
    }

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
        try
        {
            return new ToolRequest(settings.Program, settings.Arguments, RunEnvironment.Create(settings, value)) { EndsGracefully = true };
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException("The program does not receive age key material, neither as an argument nor in a variable.", exception);
        }
    }
}
