using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds the Technitium v15 <c>user/login</c> answer with <c>includeInfo=true</c>, in the shape APIDOCS.md documents.</summary>
internal static class TechnitiumLogin
{
    private static readonly string[] Sections = ["Dashboard", "Zones", "Cache", "Allowed", "Blocked", "Apps", "DnsClient", "Settings", "DhcpServer", "Administration", "Logs"];

    /// <summary>Builds a login answer for a dedicated account: View, Modify and Delete on every section except Administration.</summary>
    /// <param name="token">The session token.</param>
    /// <param name="administration">The Administration rights granted, as View, Modify, Delete.</param>
    internal static string Json(string token, (bool View, bool Modify, bool Delete) administration = default)
    {
        var permissions = new JsonObject();
        foreach (var section in Sections)
        {
            var admin = section == "Administration";
            permissions[section] = new JsonObject
            {
                ["canView"] = !admin || administration.View,
                ["canModify"] = admin ? administration.Modify : section is "Zones" or "Settings" or "DhcpServer",
                ["canDelete"] = admin && administration.Delete
            };
        }

        return new JsonObject
        {
            ["displayName"] = "Service",
            ["username"] = "service",
            ["isSsoUser"] = false,
            ["totpEnabled"] = false,
            ["token"] = token,
            ["info"] = new JsonObject { ["version"] = "15.0", ["permissions"] = permissions },
            ["status"] = "ok"
        }.ToJsonString();
    }
}
