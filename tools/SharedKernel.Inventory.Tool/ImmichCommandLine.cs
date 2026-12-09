using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that converge an Immich instance and check or import its photographs from a private declaration.</summary>
internal static class ImmichCommandLine
{
    /// <summary>Creates <c>immich admin plan|apply|verify</c>, <c>immich photos verify-window</c> and <c>immich photos import</c>.</summary>
    internal static Command Create(ImmichAdminOperator? admin = null, ImmichWindowOperator? window = null, ImmichImportOperator? import = null)
    {
        var accounts = new Command("admin", "Plan, apply and verify the first administrator and the declared server settings.");
        ImmichAdminOperator.AddCommands(accounts, admin);
        var photos = new Command("photos", "Prove that exported photographs are on the server, and import a folder of them.");
        ImmichWindowOperator.AddCommand(photos, window);
        ImmichImportOperator.AddCommand(photos, import);
        return new Command("immich", "Govern an Immich instance from a private versioned declaration.") { accounts, photos };
    }
}
