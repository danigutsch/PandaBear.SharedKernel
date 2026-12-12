using System.Reflection;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for the attribute that exempts a declaration from one rule.</summary>
public sealed class RuleExemptionAttributeTests
{
    [Fact]
    public void The_attribute_keeps_the_rule_and_the_reason()
    {
        // Act
        var exemption = new RuleExemptionAttribute("SKSTYLE021", "Callers rely on the synchronous argument check.");

        // Assert
        exemption.RuleId.ShouldBe("SKSTYLE021");
        exemption.Reason.ShouldBe("Callers rely on the synchronous argument check.");
    }

    [Fact]
    public void The_attribute_applies_to_types_and_members_but_not_to_an_assembly_or_module()
    {
        // Act
        var usage = typeof(RuleExemptionAttribute).GetCustomAttribute<AttributeUsageAttribute>().ShouldNotBeNull();

        // Assert
        usage.ValidOn.HasFlag(AttributeTargets.Method).ShouldBeTrue();
        usage.ValidOn.HasFlag(AttributeTargets.Class).ShouldBeTrue();
        usage.ValidOn.HasFlag(AttributeTargets.Assembly).ShouldBeFalse();
        usage.ValidOn.HasFlag(AttributeTargets.Module).ShouldBeFalse();
        usage.AllowMultiple.ShouldBeTrue();
        usage.Inherited.ShouldBeFalse();
    }
}
