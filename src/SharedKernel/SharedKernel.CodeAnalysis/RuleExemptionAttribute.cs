namespace SharedKernel.CodeAnalysis;

/// <summary>
/// Exempts the type or member it is applied to, and the code declared inside it, from one SharedKernel analyzer or generator
/// rule, for a declaration that the rule cannot tell apart from a mistake by its shape.
/// </summary>
/// <remarks>
/// <para>
/// Only the rules that document support for this attribute read it; any other rule still reports the declaration. A rule
/// ignores an exemption whose reason is empty or white space, and <c>SKSTYLE029</c> reports an empty rule identifier, a
/// rule that does not read exemptions, an empty reason, and a placeholder such as <c>TODO</c>.
/// </para>
/// <para>
/// Prefer changing the rule so it recognizes a legitimate shape. Use this attribute for the cases that only a reason can
/// justify, on the narrowest declaration that needs it.
/// </para>
/// </remarks>
/// <param name="ruleId">The identifier of the exempted rule, such as <c>SKSTYLE021</c>.</param>
/// <param name="reason">Why the rule does not apply to this declaration.</param>
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Constructor
    | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Event,
    AllowMultiple = true,
    Inherited = false)]
public sealed class RuleExemptionAttribute(string ruleId, string reason) : Attribute
{
    /// <summary>Gets the identifier of the exempted rule.</summary>
    public string RuleId { get; } = ruleId;

    /// <summary>Gets why the rule does not apply to the declaration.</summary>
    public string Reason { get; } = reason;
}
