namespace SharedKernel.Secrets;

/// <summary>The vault is locked, so nothing was read. The account can unlock it and run the command again.</summary>
public sealed class VaultLockedException : InvalidOperationException
{
    private const string Text = "The vault is locked, or its agent does not run. Unlock it, for example with rbw unlock, and run the command again.";

    /// <summary>Creates the exception with the message for the account.</summary>
    public VaultLockedException()
        : base(Text)
    {
    }

    /// <summary>Creates the exception with another message.</summary>
    /// <param name="message">The message.</param>
    public VaultLockedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with another message and its cause.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public VaultLockedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
