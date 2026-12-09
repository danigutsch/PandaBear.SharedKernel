using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using SharedKernel.CodeFixes;

namespace SharedKernel.Domain.CodeFixes;

/// <summary>
/// Registers the <c>SKDOM004</c> fix that renames a domain error class to end with <c>Errors</c>.
/// </summary>
internal static class RenameErrorClassCodeFix
{
    private const string ErrorSuffix = "Error";
    private const string ErrorClassSuffix = "Errors";

    /// <summary>
    /// Registers the rename for one <c>SKDOM004</c> diagnostic when the new name is free.
    /// </summary>
    public static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        await TopLevelTypeRename.Register(context, diagnostic, CreateName, "RenameErrorClass").ConfigureAwait(false);
    }

    /// <summary>
    /// Appends the suffix, completing a trailing <c>Error</c> so <c>OrderError</c> becomes <c>OrderErrors</c>.
    /// </summary>
    private static string CreateName(string name)
    {
        return name.EndsWith(ErrorSuffix, StringComparison.Ordinal) ? name + "s" : name + ErrorClassSuffix;
    }
}
