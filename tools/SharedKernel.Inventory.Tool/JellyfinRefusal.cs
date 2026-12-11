namespace SharedKernel.Inventory.Tool;

/// <summary>Raised when the signed-in Jellyfin account is not the declared administrator or is not an administrator; the message names the account and never carries a secret.</summary>
internal sealed class JellyfinRefusal : Exception
{
    /// <summary>Initializes a refusal without a message.</summary>
    public JellyfinRefusal()
    {
    }

    /// <summary>Initializes a refusal with the text that names the account.</summary>
    public JellyfinRefusal(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a refusal with the text that names the account and its cause.</summary>
    public JellyfinRefusal(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
