using System.Runtime.CompilerServices;
using Xunit;

namespace SharedKernel.Testing;

/// <summary>
/// A <see cref="FactAttribute"/> that runs only where removing the permissions of a file makes it unreadable to the process, and otherwise skips with
/// <see cref="FileSystemProbes.AccessDenialUnavailableReason"/>: the condition is <see cref="FileSystemProbes.CanDenyAccess"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class AccessDenialFactAttribute : FactAttribute
{
    /// <summary>Initializes a new instance of the <see cref="AccessDenialFactAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public AccessDenialFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(FileSystemProbes);
        SkipUnless = nameof(FileSystemProbes.CanDenyAccess);
        Skip = FileSystemProbes.AccessDenialUnavailableReason;
    }
}
