using System.Runtime.CompilerServices;
using Xunit;

namespace SharedKernel.Testing;

/// <summary>
/// A <see cref="FactAttribute"/> that runs only on a Unix host in a process without privileges, where file modes bind the test, and otherwise skips with
/// <see cref="PlatformProbes.PermissionsNotBindingReason"/>: the condition is <see cref="PlatformProbes.IsUnprivilegedUnix"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class UnprivilegedUnixFactAttribute : FactAttribute
{
    /// <summary>Initializes a new instance of the <see cref="UnprivilegedUnixFactAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public UnprivilegedUnixFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(PlatformProbes);
        SkipUnless = nameof(PlatformProbes.IsUnprivilegedUnix);
        Skip = PlatformProbes.PermissionsNotBindingReason;
    }
}
