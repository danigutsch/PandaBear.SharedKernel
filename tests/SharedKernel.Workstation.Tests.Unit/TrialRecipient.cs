using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Reads synthetic documents that say where a notification goes.</summary>
internal static class TrialRecipient
{
    /// <summary>The address that the settings have by default.</summary>
    public const string Address = "https://notify.example.invalid/topic";

    /// <summary>Reads a document together with an address and a user of the settings.</summary>
    public static WslHealthRecipient Parse(string document, string? address = Address, string? user = null) =>
        WslHealthRecipient.ParseDocument(Encoding.UTF8.GetBytes(document), new WslHealthDeclaration(4, notifyAddress: address, notifyUser: user));

    /// <summary>Returns a document with an address and a token.</summary>
    public static string WithAddress(string address) => new JsonObject { ["address"] = address, ["token"] = "example-secret" }.ToJsonString();
}
