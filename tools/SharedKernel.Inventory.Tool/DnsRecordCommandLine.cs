using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Previews, explicitly reconciles and verifies the site's primary authoritative DNS records.</summary>
internal static class DnsRecordCommandLine
{
    /// <summary>Creates the DNS summary, preview, verify and apply commands.</summary>
    public static Command Create(DnsRecordOperator? operation = null, DnsRecoveryOperator? recovery = null)
    {
        operation ??= new DnsRecordOperator();
        var command = new Command("dns-records", "Reconcile primary A, TXT and SRV records and verify authoritative DNS answers.");
        foreach (var mode in new[] { "summary", "plan", "verify", "apply" })
        {
            var records = new Option<string>("--records") { Required = true, Description = "Path to the site's technitium_dns declaration." };
            var action = new Command(mode, mode switch
            {
                "summary" => "Validate and summarize the local declaration.",
                "plan" => "Read the administration API and print all drift without changing DNS.",
                "verify" => "Verify administrative state, unmanaged records and independent authoritative answers.",
                _ => "Create and update declared records, re-plan and verify them through authoritative DNS."
            }) { records };
            var api = new Option<string>("--api") { Required = true, Description = "Origin of the site's administration API." };
            var user = new Option<string>("--user") { Required = true, Description = "DNS account to sign in with. It must hold no Administration permission; see the README for the rights to grant." };
            var credential = new Option<string>("--password-env") { DefaultValueFactory = _ => "TECHNITIUM_PASSWORD", Description = "Environment variable holding the account password." };
            var server = new Option<string>("--dns-server") { Required = true, Description = "IP address of the independent authoritative DNS listener." };
            var port = new Option<int>("--dns-port") { DefaultValueFactory = _ => 53, Description = "TCP port of the authoritative DNS listener." };
            if (mode != "summary")
            {
                action.Options.Add(api);
                action.Options.Add(user);
                action.Options.Add(credential);
                if (mode != "plan")
                {
                    action.Options.Add(server);
                    action.Options.Add(port);
                }
            }

            action.SetAction(async (p, ct) => await operation.Run(p.InvocationConfiguration, new(mode, p.GetRequiredValue(records), mode == "summary" ? null : p.GetValue(api),
                mode == "summary" ? null : p.GetValue(user), mode == "summary" ? null : p.GetValue(credential),
                mode is "verify" or "apply" ? p.GetValue(server) : null, mode is "verify" or "apply" ? p.GetValue(port) : 0), ct).ConfigureAwait(false));
            command.Subcommands.Add(action);
        }

        command.Subcommands.Add(DnsRecoveryCommandLine.Create(recovery));
        return command;
    }
}
