namespace SharedKernel.Inventory.Tool;

/// <summary>Raised when the signed-in Home Assistant account is not the declared one or has a privilege that does not fit the command; the message names the account and never carries a secret.</summary>
internal sealed class HomeAssistantRefusal : Exception
{
    /// <summary>Initializes a refusal without a message.</summary>
    public HomeAssistantRefusal()
    {
    }

    /// <summary>Initializes a refusal with the text that names the account.</summary>
    public HomeAssistantRefusal(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a refusal with the text that names the account and its cause.</summary>
    public HomeAssistantRefusal(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
