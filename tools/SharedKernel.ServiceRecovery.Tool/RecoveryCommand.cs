using System.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.ServiceRecovery.Tool;

/// <summary>Builds the recovery commands used on trusted controllers.</summary>
internal static class RecoveryCommand
{
    /// <summary>Constructs the operator command tree.</summary>
    internal static RootCommand Create()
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
            var token = new Option<string>("--token-env") { DefaultValueFactory = _ => "SERVICE_RECOVERY_TOKEN", Description = "Name of the variable holding the resolved read-only Forgejo API token." };
            var identity = new Option<string>("--identity") { Required = true, Description = "Operator-selected age archive identity file." };
            command.Options.Add(archive);
            command.Options.Add(token);
            if (name is "restore" or "verify")
            {
                command.Options.Add(identity);
            }

            command.SetAction(async (parsed, ct) =>
            {
                try
                {
                    var deployment = await primary.Read(parsed, ct).ConfigureAwait(false);
                    var bearer = Environment.GetEnvironmentVariable(parsed.GetValue(token)!) ?? throw new InvalidOperationException("The API token reference is unavailable.");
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
                    return 0;
                }
                catch (RecoveryException ex)
                {
                    await parsed.InvocationConfiguration.Error.WriteLineAsync(ex.Message.AsMemory(), ct).ConfigureAwait(false);
                    return 1;
                }
                catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or TimeoutException
                    or FormatException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception)
                {
                    await parsed.InvocationConfiguration.Error.WriteLineAsync("Service recovery failed. Check the selected deployment, custody, source fence and target state.".AsMemory(), ct).ConfigureAwait(false);
                    return 1;
                }
            });
            root.Subcommands.Add(command);
        }

        return root;
    }
}
