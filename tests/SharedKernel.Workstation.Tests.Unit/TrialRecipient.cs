using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Reads synthetic documents that say where a notification goes.</summary>
internal static class TrialRecipient
{
    /// <summary>The address that the settings have by default.</summary>
    public const string Address = "https://notify.example.invalid/topic";

    /// <summary>Reads a document together with an address and a user of the settings.</summary>
    public static NotificationRecipient Parse(string document, string? address = Address, string? user = null) =>
        NotificationRecipient.ParseDocument(Encoding.UTF8.GetBytes(document), address, user, "wsl.health.notifyAddress");

    /// <summary>Returns a document with an address and a token.</summary>
    public static string WithAddress(string address) => new JsonObject { ["address"] = address, ["token"] = "example-secret" }.ToJsonString();
}
