using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that manage an OpenCloud file server's app tokens and verify a restored instance.</summary>
internal static class OpenCloudCommandLine
{
    /// <summary>Creates <c>opencloud token mint|revoke|verify</c> and <c>opencloud restore verify</c>.</summary>
    internal static Command Create(OpenCloudHost? host = null)
    {
        host ??= new();
        var token = new Command("token", "Mint, revoke and verify WebDAV app tokens from a private versioned declaration.");
        OpenCloudMintOperator.AddCommand(token, host);
        OpenCloudRevokeOperator.AddCommand(token, host);
        OpenCloudVerifyOperator.AddCommand(token, host);
        var restore = new Command("restore", "Verify a restored OpenCloud instance by logging in to it.");
        OpenCloudRestoreOperator.AddCommands(restore, host);
        return new Command("opencloud", "Manage OpenCloud app tokens and verify restores.") { token, restore };
    }
}
