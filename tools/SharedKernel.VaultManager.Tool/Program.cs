using System.CommandLine;
using SharedKernel.Vault.Workflows;
using SharedKernel.VaultManager.Tool;

RootCommand rootCommand = VaultCommandLine.Create(VaultEnvironment.FromConsole());
return await VaultCommandLine.Invoke(rootCommand, args, new InvocationConfiguration(), CancellationToken.None).ConfigureAwait(false);
