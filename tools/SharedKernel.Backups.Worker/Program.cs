using System.Runtime.CompilerServices;
using SharedKernel.Backups.Restic;

// WHY: Only a NativeAOT build is one file that a single digest approves. Another build loads assemblies that the digest does not cover.
if (RuntimeFeature.IsDynamicCodeSupported)
{
    await Console.Error.WriteLineAsync("The backup worker must be published with NativeAOT.").ConfigureAwait(false);
    return 2;
}

return await WindowsBackupWorker.Run(args, Console.Out, Console.Error, CancellationToken.None).ConfigureAwait(false);
