using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Secrets;

/// <summary>
/// Stores a value under a key that <c>.config/sharedkernel-secrets-registry.json</c> declares and records the UTC date of
/// the change in that file. The encrypted file is written first: a date without its value would claim a change that did
/// not happen, while a value without its date only makes the credential look older than it is.
/// </summary>
internal static class RegistrySetOperation
{
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>Stores the value, writes one line that tells whether it changed, and returns 0.</summary>
    /// <exception cref="InvalidOperationException">
    /// The key is not declared or declared for more than one file, the value is not text that the file can hold, the file is refused, sops
    /// failed, or the value was stored and the registry could not be written.
    /// </exception>
    public static async Task<int> Run(string root, SecretsPrograms programs, RegistrySetSettings settings, TextWriter output, CancellationToken cancellationToken)
    {
        var credentials = await RegistryFile.Read(root, cancellationToken).ConfigureAwait(false);
        var index = Find(credentials, settings);
        var credential = credentials[index];
        var name = $"{credential.File.Value}#{credential.Key}";

        var text = await RunValue.Read(settings.OpenValue, cancellationToken).ConfigureAwait(false);
        var value = GC.AllocateUninitializedArray<byte>(Encoding.UTF8.GetByteCount(text), pinned: true);
        bool changed;
        try
        {
            Encoding.UTF8.GetBytes(text, value);
            changed = await RegistryValueStore.Store(root, programs, credential, settings.IdentityPath, value, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(value);
        }

        if (!changed)
        {
            await EscapedOutput.Line(output, $"{name}: unchanged, the file already stores this value. The recorded date stays as it is.", cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        var today = DateOnly.FromDateTime(settings.TimeProvider.GetUtcNow().UtcDateTime).ToString(DateFormat, CultureInfo.InvariantCulture);
        try
        {
            await RegistryFile.RecordChange(root, credential.File.Value, credential.Key, today, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new InvalidOperationException($"{name}: stored, but {RegistryFile.RelativePath} could not be written: {exception.Message} Set lastChanged of the entry to {today}.", exception);
        }

        await EscapedOutput.Line(output, $"{name}: stored, changed {today}.", cancellationToken).ConfigureAwait(false);
        return ToolExitCodes.Success;
    }

    private static int Find(IReadOnlyList<RegistryCredential> credentials, RegistrySetSettings settings)
    {
        List<int> found = [];
        for (var index = 0; index < credentials.Count; index++)
        {
            if (string.Equals(credentials[index].Key, settings.Key, StringComparison.Ordinal) && (settings.File is null || string.Equals(credentials[index].File.Value, settings.File, StringComparison.Ordinal)))
            {
                found.Add(index);
            }
        }

        return found.Count switch
        {
            1 => found[0],
            0 when settings.File is null => throw new InvalidOperationException($"{RegistryFile.RelativePath} declares no key {settings.Key}. Nothing was read or written."),
            0 => throw new InvalidOperationException($"{RegistryFile.RelativePath} declares no key {settings.Key} for {settings.File}. Nothing was read or written."),
            _ => throw new InvalidOperationException(
                $"{RegistryFile.RelativePath} declares the key {settings.Key} for {string.Join(" and ", found.Select(index => credentials[index].File.Value))}. Name one with --file. Nothing was read or written."),
        };
    }
}
