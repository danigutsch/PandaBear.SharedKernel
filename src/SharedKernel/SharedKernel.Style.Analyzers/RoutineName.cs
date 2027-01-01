using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers;

/// <summary>Spells the signature that identifies a routine in the reports and allowances of the code metrics.</summary>
internal static class RoutineName
{
    /// <summary>Returns the fully qualified signature of a routine.</summary>
    /// <param name="method">The declared routine.</param>
    /// <returns>A signature that differs between overloads.</returns>
    public static string Of(IMethodSymbol method)
    {
        var format = SymbolDisplayFormat.CSharpErrorMessageFormat;
        var parts = method.ToDisplayParts(format);
        for (int i = 1; i < parts.Length; i++)
        {
            if (parts[i].ToString() == "?" && parts[i - 1].Symbol is ITypeParameterSymbol { IsValueType: true })
            {
                // WHY: T? is also the display spelling of a nullable reference parameter. These overloads can coexist.
                return method.ToDisplayString(format.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.ExpandNullable));
            }
        }

        return parts.ToDisplayString();
    }
}
