using System.Runtime.CompilerServices;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// A <see cref="FactAttribute"/> that runs only where POSIX file permissions bind the current user, and otherwise skips with
/// <see cref="PosixTestSupport.UnrestrictedReason"/>: the condition is <see cref="PosixTestSupport.CanRestrictPermissions"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class RestrictedPermissionsFactAttribute : FactAttribute
{
    /// <summary>Initializes a new instance of the <see cref="RestrictedPermissionsFactAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public RestrictedPermissionsFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(PosixTestSupport);
        SkipUnless = nameof(PosixTestSupport.CanRestrictPermissions);
        Skip = PosixTestSupport.UnrestrictedReason;
    }
}
