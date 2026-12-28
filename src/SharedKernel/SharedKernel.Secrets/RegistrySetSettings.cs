namespace SharedKernel.Secrets;

/// <summary>What <see cref="SecretsRepository.RegistrySet"/> stores, and under which declared key.</summary>
public sealed record RegistrySetSettings
{
    /// <summary>Gets the key to store, as <c>.config/sharedkernel-secrets-registry.json</c> declares it.</summary>
    public required string Key { get; init; }

    /// <summary>Gets the declared file of the key, relative to the root, or <see langword="null"/> when only one file declares the key.</summary>
    public string? File { get; init; }

    /// <summary>Gets the absolute path of an identity file that can decrypt the data key of the file.</summary>
    public required string IdentityPath { get; init; }

    /// <summary>
    /// Gets what opens the input that holds the value: UTF-8 text of 1 byte to 64 KiB without null characters. One line end
    /// after it is not part of the value. It is opened only after the key was found in the registry.
    /// </summary>
    public required Func<Stream> OpenValue { get; init; }

    /// <summary>Gets the clock; the UTC date of a change is what the registry records. The default is the system clock.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;
}
