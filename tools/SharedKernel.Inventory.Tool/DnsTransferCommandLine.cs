using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Configures an explicitly paired Technitium primary and secondary.</summary>
internal static class DnsTransferCommandLine
{
    /// <summary>Creates read-only verification and explicit transfer reconciliation.</summary>
    internal static Command Create(DnsTransferOperator? operation = null)
    {
        operation ??= new();
        var root = new Command("dns-transfer", "Verify or reconcile TSIG-authenticated replication between two authoritative servers.");
        var site = Required("--site", "Versioned transfer pair declaration with repository-relative file and credential references.");
        var describe = new Command("describe", "Validate the site declaration and emit its controller bindings.") { site };
        describe.SetAction((p, ct) => DnsTransferDeclaration.Describe(p.InvocationConfiguration, p.GetRequiredValue(site), ct));
        root.Subcommands.Add(describe);
        foreach (var mode in new[] { "verify", "apply" })
        {
            var records = Required("--records", "Site's native DNS zone and record declaration.");
            var primaryApi = Required("--primary-api", "Primary administration HTTP(S) origin.");
            var secondaryApi = Required("--secondary-api", "Secondary administration HTTP(S) origin.");
            var primary = Required("--primary-address", "Primary authoritative DNS address.");
            var secondary = Required("--secondary-address", "Secondary authoritative DNS address.");
            var key = Required("--key-name", "TSIG key name used by this transfer pair.");
            var primaryUser = new Option<string>("--primary-user") { DefaultValueFactory = _ => "admin", Description = "Administrator account of the primary server." };
            var secondaryUser = new Option<string>("--secondary-user") { DefaultValueFactory = _ => "admin", Description = "Administrator account of the secondary server." };
            var action = new Command(mode, mode == "verify" ? "Read administrative policy, authoritative SOAs and records." : "Reconcile the selected zones and verify their transfers.")
                { records, primaryApi, secondaryApi, primary, secondary, key, primaryUser, secondaryUser };
            action.SetAction((p, ct) => operation.Run(p.InvocationConfiguration, mode == "apply", p.GetRequiredValue(records),
                new(p.GetRequiredValue(primaryApi), p.GetRequiredValue(secondaryApi), p.GetRequiredValue(primary), p.GetRequiredValue(secondary),
                    p.GetRequiredValue(key), p.GetRequiredValue(primaryUser), p.GetRequiredValue(secondaryUser)), ct));
            root.Subcommands.Add(action);
        }

        return root;
    }

    private static Option<string> Required(string name, string help) => new(name) { Required = true, Description = help };
}
