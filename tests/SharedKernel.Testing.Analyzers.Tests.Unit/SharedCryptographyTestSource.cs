namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Source with one member of a type that uses cryptography.</summary>
internal static class SharedCryptographyTestSource
{
    /// <summary>Puts the member into a class.</summary>
    /// <param name="member">The member to declare.</param>
    public static string Create(string member) => $$"""
        using System.Security.Cryptography;

        namespace Demo
        {
            public sealed class Keys
            {
                {{member}}
            }
        }
        """;
}
