using System.Reflection;

namespace SharedKernel.Results.SourceGenerator.Tests.Unit;

/// <summary>
/// Tests that error factories built on <see cref="InvalidField"/> appear in the generated catalog as invalid errors whose detail template is
/// the message the factory produces.
/// </summary>
public sealed class InvalidFieldCatalogTests
{
    private const string Source = """
        namespace Demo
        {
            public static class CustomerErrors
            {
                public const int NotesLimit = 500;

                private const string Mobile = "Mobile";

                public static Result EmptyGender() => InvalidField.Required("Gender");

                public static Result EmptyBirthDate() => InvalidField.Required("BirthDate", label: "Birth date");

                public static Result EmptyMobile() => InvalidField.Required(Mobile);

                public static Result NotesTooLong() => InvalidField.TooLong("notes", NotesLimit, "Notes");

                public static Result NameTooLong() => InvalidField.TooLong("name", 128, "Name");

                public static Result ReasonTooShort() => InvalidField.TooShort("reason", 10, "Reason");

                public static Result InvalidBikeType() => InvalidField.NotDefined("BikeType");

                public static Result HeightOutOfRange() => InvalidField.OutOfRange("height", 50, 300, "Height (cm)");

                public static Result RateOutOfRange() => InvalidField.OutOfRange("rate", 0.5m, 1.25m);

                public static Result TextTooLong(string field, int maxLength) => InvalidField.TooLong(field, maxLength);

                public static Result LineTooLong(int number) => InvalidField.TooLong("line", 80, $"Line {number}");
            }
        }
        """;

    [Theory]
    [InlineData("EmptyGender", "Gender is required.")]
    [InlineData("EmptyBirthDate", "Birth date is required.")]
    [InlineData("NameTooLong", "Name cannot exceed 128 characters.")]
    [InlineData("NotesTooLong", "Notes cannot exceed 500 characters.")]
    [InlineData("EmptyMobile", "Mobile is required.")]
    [InlineData("ReasonTooShort", "Reason must be at least 10 characters.")]
    [InlineData("InvalidBikeType", "BikeType must be a defined selection.")]
    [InlineData("HeightOutOfRange", "Height (cm) must be between 50 and 300.")]
    [InlineData("RateOutOfRange", "rate must be between 0.5 and 1.25.")]
    public void A_factory_with_constant_arguments_is_documented_with_the_detail_it_returns(string member, string expected)
    {
        // Arrange
        var assembly = GeneratorTestHarness.LoadGeneratedAssembly(Source, "Catalog.InvalidField." + member);
        var providerType = assembly.GetType("Demo.CustomerErrors").ShouldNotBeNull();
        var factory = providerType.GetMethod(member, BindingFlags.Public | BindingFlags.Static).ShouldNotBeNull();

        // Act
        var entry = ResultErrorCatalog.Read([assembly]).Where(candidate => candidate.MemberName == member).ShouldHaveSingleItem();
        var returned = (Result)factory.Invoke(null, null).ShouldNotBeNull();

        // Assert
        entry.Status.ShouldBe(ResultStatus.Invalid);
        entry.Code.ShouldBe(ResultErrorCodes.Invalid);
        entry.DetailTemplate.ShouldBe(expected);
        returned.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe(expected);
    }

    [Theory]
    [InlineData("TextTooLong", "{field} cannot exceed {maxLength} characters.")]
    [InlineData("LineTooLong", "Line {number} cannot exceed 80 characters.")]
    public void A_factory_with_variable_arguments_names_them_in_the_template(string member, string expected)
    {
        // Arrange
        var assembly = GeneratorTestHarness.LoadGeneratedAssembly(Source, "Catalog.InvalidField.Variables." + member);

        // Act
        var entry = ResultErrorCatalog.Read([assembly]).Where(candidate => candidate.MemberName == member).ShouldHaveSingleItem();

        // Assert
        entry.DetailTemplate.ShouldBe(expected);
        entry.Status.ShouldBe(ResultStatus.Invalid);
    }
}
