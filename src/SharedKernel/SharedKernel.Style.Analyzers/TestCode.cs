using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Analyzers;

/// <summary>Tells test code apart from production code. Several analyzer projects link this one source file.</summary>
internal static class TestCode
{
    private static readonly ImmutableArray<string> TestAttributes =
    [
        "Xunit.FactAttribute",
        "NUnit.Framework.TestAttribute",
        "Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute",
        "TUnit.Core.TestAttribute",
    ];

    // WHY: A search for a type by name goes through every reference, so only an assembly that can hold the attribute is searched.
    private static readonly ImmutableArray<string> FrameworkAssemblies =
    [
        "xunit",
        "nunit.framework",
        "Microsoft.VisualStudio.TestPlatform.TestFramework",
        "MSTest.TestFramework",
        "TUnit.Core",
    ];

    /// <summary>Returns whether the compilation declares or references a test attribute, which makes it test code.</summary>
    /// <param name="compilation">The compilation to search, with every assembly it references.</param>
    internal static bool DeclaresTests(Compilation compilation)
    {
        if (DeclaresTestAttribute(compilation.Assembly))
        {
            return true;
        }

        foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            if (IsFramework(assembly.Name) && DeclaresTestAttribute(assembly))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFramework(string assemblyName)
    {
        foreach (var framework in FrameworkAssemblies)
        {
            if (assemblyName.StartsWith(framework, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool DeclaresTestAttribute(IAssemblySymbol assembly)
    {
        foreach (var name in TestAttributes)
        {
            if (assembly.GetTypeByMetadataName(name) is not null)
            {
                return true;
            }
        }

        return false;
    }
}
