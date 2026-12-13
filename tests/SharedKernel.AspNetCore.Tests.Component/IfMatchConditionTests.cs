using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using SharedKernel.HttpCaching.AspNetCore;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>
/// Tests the RFC 9110 <c>If-Match</c> condition: strict parsing of <c>*</c> or a list of entity tags, strong comparison against the current
/// tag, and the 428/400 problems for a missing or unusable header.
/// </summary>
public sealed class IfMatchConditionTests
{
    private const string CodeMember = "code";

    [Theory]
    [InlineData("\"a\"", "\"a\"", true)]
    [InlineData("\"a\", \"b\"", "\"b\"", true)]
    [InlineData("\"a\"", "\"b\"", false)]
    [InlineData("W/\"a\"", "\"a\"", false)]
    [InlineData("\"a\"", "W/\"a\"", false)]
    [InlineData("*", "\"anything\"", true)]
    public void A_condition_matches_the_current_tag_by_strong_comparison(string header, string current, bool expected)
    {
        // Arrange
        IfMatchCondition.TryParse(header, out var condition).ShouldBeTrue();

        // Act
        var matches = condition!.Matches(EntityTagHeaderValue.Parse(current));

        // Assert
        matches.ShouldBe(expected);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("\"a\"")]
    public void No_condition_matches_a_resource_that_does_not_exist(string header)
    {
        // Arrange
        IfMatchCondition.TryParse(header, out var condition).ShouldBeTrue();

        // Act
        var matches = condition!.Matches((EntityTagHeaderValue?)null);

        // Assert
        matches.ShouldBeFalse();
    }

    [Fact]
    public void The_current_tag_can_be_given_as_its_quoted_text()
    {
        // Arrange
        IfMatchCondition.TryParse("\"7-12\"", out var condition).ShouldBeTrue();

        // Act
        var same = condition!.Matches("\"7-12\"");
        var other = condition.Matches("\"7-13\"");

        // Assert
        same.ShouldBeTrue();
        other.ShouldBeFalse();
    }

    [Fact]
    public void A_parsed_condition_exposes_the_wildcard_or_its_tags()
    {
        // Act
        IfMatchCondition.TryParse("*", out var any).ShouldBeTrue();
        IfMatchCondition.TryParse(new StringValues(["\"a\"", "\"b\""]), out var list).ShouldBeTrue();

        // Assert
        any!.MatchesAny.ShouldBeTrue();
        any.EntityTags.ShouldBeEmpty();
        list!.MatchesAny.ShouldBeFalse();
        list.EntityTags.Select(tag => tag.Tag.Value).ShouldBe(["\"a\"", "\"b\""]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("\"a\", b")]
    [InlineData("*, \"a\"")]
    public void An_unusable_header_value_is_not_a_condition(string header)
    {
        // Act
        var parsed = IfMatchCondition.TryParse(header, out var condition);

        // Assert
        parsed.ShouldBeFalse();
        condition.ShouldBeNull();
    }

    [Theory]
    [InlineData("\"7\"", 7, true)]
    [InlineData("\"6\", \"7\"", 7, true)]
    [InlineData("*", 7, true)]
    [InlineData("\"6\"", 7, false)]
    [InlineData("W/\"7\"", 7, false)]
    [InlineData("\"007\"", 7, false)]
    public void A_condition_matches_the_current_version_of_a_record(string header, long version, bool expected)
    {
        // Arrange
        IfMatchCondition.TryParse(header, out var condition).ShouldBeTrue();

        // Act
        var matches = condition!.Matches(version);

        // Assert
        matches.ShouldBe(expected);
    }

    [Fact]
    public void Reading_a_request_without_the_header_answers_428()
    {
        // Arrange
        var context = new DefaultHttpContext();

        // Act
        var read = IfMatchCondition.TryRead(context.Request, out var condition, out var problem);

        // Assert
        read.ShouldBeFalse();
        condition.ShouldBeNull();
        var result = problem.ShouldNotBeNull();
        result.StatusCode.ShouldBe(StatusCodes.Status428PreconditionRequired);
        result.ProblemDetails.Status.ShouldBe(StatusCodes.Status428PreconditionRequired);
        result.ProblemDetails.Detail.ShouldBe(PreconditionProblems.RequiredDetail);
        result.ProblemDetails.Extensions[CodeMember].ShouldBe("precondition_required");
    }

    [Fact]
    public void Reading_a_request_with_an_unusable_header_answers_400()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Headers.IfMatch = "not-a-tag";

        // Act
        var read = IfMatchCondition.TryRead(context.Request, out var condition, out var problem);

        // Assert
        read.ShouldBeFalse();
        condition.ShouldBeNull();
        var result = problem.ShouldNotBeNull();
        result.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        result.ProblemDetails.Detail.ShouldBe(PreconditionProblems.InvalidIfMatchDetail);
        result.ProblemDetails.Extensions[CodeMember].ShouldBe("invalid_if_match");
    }

    [Fact]
    public void Reading_a_request_with_a_usable_header_returns_the_condition_and_no_problem()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Headers.IfMatch = VersionEntityTag.Format(3);

        // Act
        var read = IfMatchCondition.TryRead(context.Request, out var condition, out var problem);

        // Assert
        read.ShouldBeTrue();
        problem.ShouldBeNull();
        condition.ShouldNotBeNull().Matches(3).ShouldBeTrue();
    }

    [Fact]
    public void Reading_an_optional_header_that_is_missing_returns_no_condition_and_no_problem()
    {
        // Arrange
        var context = new DefaultHttpContext();

        // Act
        var read = IfMatchCondition.TryReadOptional(context.Request, out var condition, out var problem);

        // Assert
        read.ShouldBeTrue();
        condition.ShouldBeNull();
        problem.ShouldBeNull();
    }

    [Theory]
    [InlineData("not-a-tag")]
    [InlineData("")]
    public void Reading_an_optional_header_that_is_unusable_answers_400(string header)
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Headers.IfMatch = new StringValues([header]);

        // Act
        var read = IfMatchCondition.TryReadOptional(context.Request, out var condition, out var problem);

        // Assert
        read.ShouldBeFalse();
        condition.ShouldBeNull();
        problem.ShouldNotBeNull().StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public void Reading_an_optional_header_that_is_usable_returns_the_condition()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Headers.IfMatch = VersionEntityTag.Format(3);

        // Act
        var read = IfMatchCondition.TryReadOptional(context.Request, out var condition, out var problem);

        // Assert
        read.ShouldBeTrue();
        problem.ShouldBeNull();
        condition.ShouldNotBeNull().Matches(3).ShouldBeTrue();
    }

    [Fact]
    public void Reading_an_optional_header_requires_a_request()
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => IfMatchCondition.TryReadOptional(null!, out _, out _)));

        // Assert
        exception.ParamName.ShouldBe("request");
    }

    [Fact]
    public void Reading_the_header_requires_a_request()
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => IfMatchCondition.TryRead(null!, out _, out _)));

        // Assert
        exception.ParamName.ShouldBe("request");
    }
}
