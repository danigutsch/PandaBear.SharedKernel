using System.Runtime.CompilerServices;
using Xunit;

namespace SharedKernel.Testing;

/// <summary>
/// A <see cref="FactAttribute"/> that runs only where <c>/dev/shm</c> is a tmpfs, and otherwise skips with
/// <see cref="FileSystemProbes.SharedMemoryUnavailableReason"/>: the condition is <see cref="FileSystemProbes.IsSharedMemoryTmpfs"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class SharedMemoryFactAttribute : FactAttribute
{
    /// <summary>Initializes a new instance of the <see cref="SharedMemoryFactAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public SharedMemoryFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(FileSystemProbes);
        SkipUnless = nameof(FileSystemProbes.IsSharedMemoryTmpfs);
        Skip = FileSystemProbes.SharedMemoryUnavailableReason;
    }
}
