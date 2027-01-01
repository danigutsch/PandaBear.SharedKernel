using SharedKernel.InputNormalization;
using SharedKernel.Vault.Import;

namespace SharedKernel.Vault.Workflows;

/// <summary>Checks the input files before a command asks for a password or reads any vault.</summary>
public static class InputChecks
{
    /// <summary>
    /// Detects the format of each input, and checks the envelope and key derivation settings of a password-protected one,
    /// so an input that cannot be read is named before any password is asked. Writes one line per input that cannot be
    /// read to <paramref name="error"/>.
    /// </summary>
    /// <param name="inputs">Input files.</param>
    /// <param name="error">Receives the problems, each starting with the input file name.</param>
    /// <returns>The format of each input, or <see langword="null"/> for an input that cannot be read.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static VaultFileFormat?[] Detect(IReadOnlyList<string> inputs, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(error);
        var formats = new VaultFileFormat?[inputs.Count];
        for (int index = 0; index < inputs.Count; index++)
        {
            string input = inputs[index];
            try
            {
                formats[index] = VaultFileReader.CheckInput(input);
            }
            catch (Exception exception) when (IsFileProblem(exception))
            {
                error.WriteLine(PrintableText.OneLine($"{Path.GetFileName(input)}: {exception.Message}"));
            }
        }

        return formats;
    }

    /// <summary>
    /// Checks that the password of every password-protected input can be asked: standard input must be a terminal. Writes
    /// one line per input that needs a password otherwise.
    /// </summary>
    /// <param name="inputs">Input files.</param>
    /// <param name="formats">Detected formats, aligned with <paramref name="inputs"/>.</param>
    /// <param name="isInteractive">Whether standard input is a terminal.</param>
    /// <param name="error">Receives the problems.</param>
    /// <returns><see langword="true"/> when every password the inputs need can be asked.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static bool PasswordsCanBeAsked(IReadOnlyList<string> inputs, IReadOnlyList<VaultFileFormat?> formats, bool isInteractive, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(formats);
        ArgumentNullException.ThrowIfNull(error);
        if (isInteractive)
        {
            return true;
        }

        bool canAsk = true;
        for (int index = 0; index < inputs.Count; index++)
        {
            if (formats[index] == VaultFileFormat.BitwardenJsonPasswordProtected)
            {
                error.WriteLine(PrintableText.OneLine($"{Path.GetFileName(inputs[index])} is password-protected, and standard input is not a terminal to type its password in. Run the command in a terminal."));
                canAsk = false;
            }
        }

        return canAsk;
    }

    /// <summary>
    /// Whether an exception reports an input or output problem: a file that cannot be read or written, or content that is
    /// unsupported, malformed, or account-restricted, or whose password is wrong. Their messages name no vault values.
    /// </summary>
    /// <param name="exception">Exception.</param>
    /// <returns><see langword="true"/> for <see cref="IOException"/>, <see cref="InvalidDataException"/>, and <see cref="UnauthorizedAccessException"/>.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static bool IsFileProblem(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception is IOException or InvalidDataException or UnauthorizedAccessException;
    }

    /// <summary>
    /// Checks that the password of every password-protected input and of the written export can be asked. Writes one line
    /// per password that cannot be asked.
    /// </summary>
    /// <param name="inputs">Input files.</param>
    /// <param name="formats">Detected formats, aligned with <paramref name="inputs"/>.</param>
    /// <param name="plaintext">Whether no password-protected export is written.</param>
    /// <param name="writtenVault">What messages call the written vault.</param>
    /// <param name="isInteractive">Whether standard input is a terminal.</param>
    /// <param name="error">Receives the problems.</param>
    /// <returns><see langword="true"/> when every password can be asked.</returns>
    internal static bool PasswordsCanBeAsked(IReadOnlyList<string> inputs, IReadOnlyList<VaultFileFormat?> formats, bool plaintext, string writtenVault, bool isInteractive, TextWriter error)
    {
        bool canAsk = PasswordsCanBeAsked(inputs, formats, isInteractive, error);
        if (isInteractive || plaintext)
        {
            return canAsk;
        }

        error.WriteLine($"The {writtenVault} is written as a password-protected export, and standard input is not a terminal to type its password in. Run the command in a terminal, or pass --plaintext to write unencrypted JSON.");
        return false;
    }
}
