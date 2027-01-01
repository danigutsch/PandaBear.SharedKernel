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

    /// <summary>Returns whether the compilation declares or references a test attribute, which makes it test code.</summary>
    /// <param name="compilation">The compilation to search, with every assembly it references.</param>
    internal static bool DeclaresTests(Compilation compilation) =>
        TestAttributes.Any(name => !compilation.GetTypesByMetadataName(name).IsEmpty);
}
