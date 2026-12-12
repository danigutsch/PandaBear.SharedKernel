using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Custody.Tests.Component;

/// <summary>
/// Stands in for sops. A "ciphertext" is a plain YAML file, so a test can read what it wrote; the fake answers a key only when it is given the identity that the
/// test names, as the real program does, and it records every key it was asked for.
/// </summary>
internal sealed class FakeSopsTool(string expectedIdentity) : ISopsTool
{
    /// <summary>Marks a file whose content is not a document the fake can read.</summary>
    internal const string Unreadable = "#unreadable";

    /// <summary>Gets every reference that was decrypted or tried, in order.</summary>
    internal List<string> Asked { get; } = [];

    /// <inheritdoc />
    public async Task<Result<SecretBytes>> DecryptValue(string root, SecretRef reference, AgeIdentityRef presented, CancellationToken cancellationToken)
    {
        Asked.Add(reference.ToString());
        if (presented.Path != expectedIdentity)
        {
            return Result.Error<SecretBytes>("sops exited with code 128: identity did not match any of the recipients");
        }

        var file = reference.File.ResolveUnder(root).Value;
        var text = File.Exists(file) ? await File.ReadAllTextAsync(file, cancellationToken) : null;
        if (text is null || text.StartsWith(Unreadable, StringComparison.Ordinal))
        {
            return Result.Error<SecretBytes>("sops exited with code 128: failed to parse the file");
        }

        var found = Navigate(FakeSopsDocument.From(YamlDocument.Read(text)), reference.KeyPath);
        if (found.Missing)
        {
            return Result.Error<SecretBytes>("sops exited with code 1: component ['" + reference.KeyPath + "'] not found");
        }

        var rendered = new System.Text.StringBuilder();
        if (FakeSopsDocument.Text(found.Value) is { } scalar)
        {
            rendered.Append(scalar);
        }
        else
        {
            FakeSopsDocument.Write(rendered, found.Value);
        }

        return Result.Ok(SecretBytes.CopyOf(System.Text.Encoding.UTF8.GetBytes(rendered.ToString())));
    }

    /// <summary>Gets the references that were set, in order; never the values.</summary>
    internal List<string> Set { get; } = [];

    /// <summary>Gets or sets what happens while a value is being set, such as another writer changing the file.</summary>
    internal Action? WhileSetting { get; set; }

    /// <summary>Gets or sets whether the fake stores something other than what it was given.</summary>
    internal bool Corrupts { get; set; }

    /// <summary>Gets or sets whether a trial decryption fails.</summary>
    internal bool TrialFails { get; set; }

    /// <summary>Gets or sets whether setting a value fails.</summary>
    internal bool SetFails { get; set; }

    /// <summary>Gets the value arrays that were passed to <see cref="SetValue"/>, so that a test can see them zeroed.</summary>
    internal List<byte[]> SetArrays { get; } = [];

    /// <summary>Gets or sets a whole document that <see cref="SetValue"/> returns instead of its own.</summary>
    internal string? SetResult { get; set; }

    /// <inheritdoc />
    public Task<Result<string>> SetValue(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef presented, SecretRef reference, ReadOnlyMemory<byte> value, CancellationToken cancellationToken)
    {
        Set.Add(reference.ToString());
        if (System.Runtime.InteropServices.MemoryMarshal.TryGetArray(value, out var segment) && segment.Array is { } array)
        {
            SetArrays.Add(array);
        }

        WhileSetting?.Invoke();
        if (SetFails)
        {
            return Task.FromResult(Result.Error<string>("sops exited with code 1: cannot set"));
        }

        var tree = FakeSopsDocument.From(YamlDocument.Read(System.Text.Encoding.UTF8.GetString(document.Span))) as JsonObject ?? [];
        var names = reference.KeyPath.Split('.');
        var current = tree;
        foreach (var name in names[..^1])
        {
            if (!current.TryGetPropertyValue(name, out var next) || next is not JsonObject child)
            {
                child = [];
                current[name] = child;
            }

            current = child;
        }

        current[names[^1]] = System.Text.Encoding.UTF8.GetString(value.Span) + (Corrupts ? "-corrupted" : string.Empty);
        var rendered = new System.Text.StringBuilder();
        FakeSopsDocument.Write(rendered, tree);
        return Task.FromResult(Result.Ok(SetResult ?? rendered.ToString()));
    }

    /// <inheritdoc />
    public Task<Result<string>> Encrypt(SopsFormat format, AgeRecipientSet recipients, ReadOnlyMemory<byte> plaintext, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<SecretBytes>> Decrypt(string absoluteFile, AgeIdentityRef presented, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<string>> UpdateKeys(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef presented, AgeRecipientSet recipients, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<string>> Rotate(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef presented, AgeRecipientSet recipients, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<string>> Edit(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef presented, SopsEditSession session, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<SopsTrial> TrialDecrypt(string absoluteFile, AgeIdentityRef presented, CancellationToken cancellationToken)
        => Task.FromResult(TrialFails || presented.Path != expectedIdentity ? new SopsTrial(SopsTrialOutcome.NoMatchingIdentity, "no match") : new SopsTrial(SopsTrialOutcome.Decrypted, string.Empty));

    /// <inheritdoc />
    public Task<Result<SopsFileRecipients>> ListRecipients(string absoluteFile, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<RecipientVerification>> VerifyRecipients(string absoluteFile, SopsCreationRule rule, CancellationToken cancellationToken) => throw new NotSupportedException();

    private static (bool Missing, JsonNode? Value) Navigate(JsonNode? current, string keyPath)
    {
        foreach (var step in keyPath.Split('.'))
        {
            var bracket = step.IndexOf('[', StringComparison.Ordinal);
            var name = bracket < 0 ? step : step[..bracket];
            if (current is not JsonObject mapping || !mapping.TryGetPropertyValue(name, out current))
            {
                return (true, null);
            }

            if (bracket >= 0)
            {
                var index = int.Parse(step[(bracket + 1)..^1], System.Globalization.CultureInfo.InvariantCulture);
                if (current is not JsonArray list || index >= list.Count)
                {
                    return (true, null);
                }

                current = list[index];
            }
        }

        return (false, current);
    }
}
