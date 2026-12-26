using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace SharedKernel.Backups.Restic;

/// <summary>Recognizes the published worker, so that nobody approves the wrong file by mistake. Its digest is what makes it trusted.</summary>
internal static class WorkerImage
{
    /// <summary>Gets the text that every worker holds and prints for <c>--identity</c>.</summary>
    public static ReadOnlySpan<byte> Identity
    {
        // WHY: The bytes must stay one sequence in the native image, so that they can be found there.
        [MethodImpl(MethodImplOptions.NoInlining)]
        get => "SharedKernel.Backups.Worker NativeAOT 1"u8;
    }

    /// <summary>Reports whether a file is a native Windows x64 program with the identity, and neither a managed one nor a bundle.</summary>
    public static bool IsWorker(byte[] content)
    {
        try
        {
            using MemoryStream stream = new(content, writable: false);
            using PEReader reader = new(stream);
            return reader.PEHeaders is { IsDll: false, CorHeader: null, CoffHeader.Machine: Machine.Amd64 }
                && content.AsSpan().IndexOf(SHA256.HashData(".net core bundle\n"u8)) < 0
                && content.AsSpan().IndexOf(Identity) >= 0;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }
}
