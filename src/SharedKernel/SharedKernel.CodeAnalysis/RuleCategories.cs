namespace SharedKernel.CodeAnalysis;

/// <summary>
/// The categories of the rules in <see cref="RuleIds"/>, for the first argument of a suppression attribute. The compiler requires the
/// argument but matches a suppression only by the identifier of its rule.
/// </summary>
public static class RuleCategories
{
    /// <summary>The <c>AOT</c> category.</summary>
    public const string Aot = "AOT";

    /// <summary>The <c>ApiDesign</c> category.</summary>
    public const string ApiDesign = "ApiDesign";

    /// <summary>The <c>Architecture</c> category.</summary>
    public const string Architecture = "Architecture";

    /// <summary>The <c>Aspire</c> category.</summary>
    public const string Aspire = "Aspire";

    /// <summary>The <c>SharedKernel.Testing.CallProxy</c> category.</summary>
    public const string CallProxy = "SharedKernel.Testing.CallProxy";

    /// <summary>The <c>Design</c> category.</summary>
    public const string Design = "Design";

    /// <summary>The <c>Documentation</c> category.</summary>
    public const string Documentation = "Documentation";

    /// <summary>The <c>SharedKernel.Domain.ModelSupport</c> category.</summary>
    public const string DomainModelSupport = "SharedKernel.Domain.ModelSupport";

    /// <summary>The <c>Globalization</c> category.</summary>
    public const string Globalization = "Globalization";

    /// <summary>The <c>IO</c> category.</summary>
    public const string InputOutput = "IO";

    /// <summary>The <c>Interoperability</c> category.</summary>
    public const string Interoperability = "Interoperability";

    /// <summary>The <c>Maintainability</c> category.</summary>
    public const string Maintainability = "Maintainability";

    /// <summary>The <c>SharedKernel.Messaging</c> category.</summary>
    public const string Messaging = "SharedKernel.Messaging";

    /// <summary>The <c>Naming</c> category.</summary>
    public const string Naming = "Naming";

    /// <summary>The <c>Performance</c> category.</summary>
    public const string Performance = "Performance";

    /// <summary>The <c>Reliability</c> category.</summary>
    public const string Reliability = "Reliability";

    /// <summary>The <c>Security</c> category.</summary>
    public const string Security = "Security";

    /// <summary>The <c>SingleFile</c> category.</summary>
    public const string SingleFile = "SingleFile";

    /// <summary>The <c>Style</c> category.</summary>
    public const string Style = "Style";

    /// <summary>The <c>Testing</c> category.</summary>
    public const string Testing = "Testing";

    /// <summary>The <c>Trimming</c> category.</summary>
    public const string Trimming = "Trimming";

    /// <summary>The <c>Usage</c> category.</summary>
    public const string Usage = "Usage";
}
