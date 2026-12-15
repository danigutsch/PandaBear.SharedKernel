using System.CommandLine;
using SharedKernel.Custody;
using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.ServiceRecovery.Tool;

/// <summary>Builds the recovery commands used on trusted controllers.</summary>
internal static class RecoveryCommand
{
    /// <summary>The credential name of the read-only Forgejo API token, taken from the environment or the credentials document.</summary>
    internal const string TokenName = "SERVICE_RECOVERY_TOKEN";

    /// <summary>Constructs the operator command tree.</summary>
    /// <param name="custodyTools">The programs that read the site store, or <see langword="null"/> for the ones on the path.</param>
    internal static RootCommand Create(SiteStoreTools? custodyTools = null)
    {
        var root = new RootCommand("Back up, fence, restore and verify a Forgejo service declared by the site.");
        foreach (var name in new[] { "backup", "fence", "restore", "verify" })
        {
            var command = new Command(name, name switch
            {
                "backup" => "Quiesce, encrypt and resume the source.",
                "fence" => "Capture the final encrypted archive and leave both source writers fenced.",
                "restore" => "Restore onto an independently selected fresh target.",
                _ => "Verify the protected Git content against the encrypted archive."
            });
            var primary = new RecoverySelection("");
            primary.Add(command);
            var source = new RecoverySelection("source-");
            if (name == "restore")
            {
                source.Add(command);
            }

            var archive = new Option<string>("--archive") { Required = true, Description = "Encrypted archive path." };
            var identity = new Option<string>("--identity") { Required = true, Description = "Operator-selected age archive identity file." };
            command.Options.Add(archive);
            if (name is "restore" or "verify")
            {
                command.Options.Add(identity);
            }

            command.SetAction(async (parsed, ct) =>
            {
                try
                {
                    var deployment = await primary.Read(parsed, ct).ConfigureAwait(false);
                    var bearer = SiteCustody.Read(TokenName) is { Length: > 0 } value ? value : throw new InvalidOperationException("The API token reference is unavailable.");
                    var file = Path.GetFullPath(parsed.GetValue(archive)!);
                    var engine = new RecoveryEngine(new SystemToolRunner(TimeSpan.FromHours(2)), PathExecutableResolver.Default);
                    if (name is "backup" or "fence")
                    {
                        await engine.Backup(deployment, file, bearer, name == "fence", ct).ConfigureAwait(false);
                    }
                    else
                    {
                        var key = AgeIdentityRef.Create(Path.GetFullPath(parsed.GetValue(identity)!));
                        if (key.IsFailure)
                        {
                            throw new ArgumentException("The archive identity path is invalid.");
                        }

                        if (name == "restore")
                        {
                            await engine.Restore(await source.Read(parsed, ct).ConfigureAwait(false), deployment, file, key.Value, bearer, ct).ConfigureAwait(false);
                        }
                        else
                        {
                            await engine.Verify(deployment, file, key.Value, bearer, ct).ConfigureAwait(false);
                        }
                    }

                    await parsed.InvocationConfiguration.Output.WriteLineAsync("Service recovery operation completed.".AsMemory(), ct).ConfigureAwait(false);
                    return ToolExitCodes.Success;
                }
                catch (RecoveryException ex)
                {
                    await parsed.InvocationConfiguration.Error.WriteLineAsync(ex.Message.AsMemory(), ct).ConfigureAwait(false);
                    return ToolExitCodes.Failed;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or TimeoutException
                    or FormatException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception)
                {
                    await parsed.InvocationConfiguration.Error.WriteLineAsync("Service recovery failed. Check the selected deployment, custody, source fence and target state.".AsMemory(), ct).ConfigureAwait(false);
                    return ToolExitCodes.NoResult;
                }
            });
            root.Subcommands.Add(command);
        }

        new CustodyOptions().Attach(root, custodyTools ?? SiteStoreTools.System);
        root.Directives.Add(new DiagramDirective());
        return root;
    }
}
