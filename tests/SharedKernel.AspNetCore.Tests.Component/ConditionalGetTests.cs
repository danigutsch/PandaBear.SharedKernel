using Microsoft.Net.Http.Headers;
using SharedKernel.HttpCaching.AspNetCore;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Tests the <c>If-None-Match</c> check that answers a conditional read with 304.</summary>
public sealed class ConditionalGetTests
{
    [Theory]
    [InlineData("\"a\"", "\"a\"", true)]
    [InlineData("W/\"a\"", "\"a\"", true)]
    [InlineData("\"a\"", "W/\"a\"", true)]
    [InlineData("\"b\", \"a\"", "\"a\"", true)]
    [InlineData("*", "\"anything\"", true)]
    [InlineData("\"b\"", "\"a\"", false)]
    [InlineData("\"A\"", "\"a\"", false)]
    public void The_condition_matches_by_weak_comparison(string ifNoneMatch, string current, bool expected)
    {
        // Arrange
        var context = ConditionalRequests.Create("GET", ifNoneMatch);

        // Act
        var notModified = ConditionalGet.IsNotModified(context, EntityTagHeaderValue.Parse(current));

        // Assert
        notModified.ShouldBe(expected);
    }

    [Fact]
    public void The_current_entity_tag_is_written_whether_or_not_it_matches()
    {
        // Arrange
        var context = ConditionalRequests.Create("GET", "\"other\"");
        var current = EntityTagHeaderValue.Parse("W/\"v1\"");

        // Act
        var notModified = ConditionalGet.IsNotModified(context, current);

        // Assert
        notModified.ShouldBeFalse();
        context.Response.Headers.ETag.ToString().ShouldBe("W/\"v1\"");
    }

    [Fact]
    public void A_request_without_a_condition_is_never_not_modified()
    {
        // Arrange
        var context = ConditionalRequests.Create("GET", null);

        // Act
        var notModified = ConditionalGet.IsNotModified(context, EntityTagHeaderValue.Parse("\"a\""));

        // Assert
        notModified.ShouldBeFalse();
    }

    [Fact]
    public void A_malformed_condition_never_matches()
    {
        // Arrange
        var context = ConditionalRequests.Create("GET", "not an entity tag");

        // Act
        var notModified = ConditionalGet.IsNotModified(context, EntityTagHeaderValue.Parse("\"a\""));

        // Assert
        notModified.ShouldBeFalse();
    }

    [Fact]
    public void A_head_request_can_be_answered_with_304()
    {
        // Arrange
        var context = ConditionalRequests.Create("HEAD", "\"a\"");

        // Act
        var notModified = ConditionalGet.IsNotModified(context, EntityTagHeaderValue.Parse("\"a\""));

        // Assert
        notModified.ShouldBeTrue();
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public void Only_get_and_head_can_be_answered_with_304(string method)
    {
        // Arrange
        var context = ConditionalRequests.Create(method, "\"a\"");

        // Act
        var notModified = ConditionalGet.IsNotModified(context, EntityTagHeaderValue.Parse("\"a\""));

        // Assert
        notModified.ShouldBeFalse();
    }

    [Fact]
    public void Missing_arguments_are_refused()
    {
        // Arrange
        var context = ConditionalRequests.Create("GET", null);

        // Act
        Action noContext = () => ConditionalGet.IsNotModified(null!, EntityTagHeaderValue.Any);
        Action noTag = () => ConditionalGet.IsNotModified(context, null!);

        // Assert
        noContext.ShouldThrow<ArgumentNullException>();
        noTag.ShouldThrow<ArgumentNullException>();
    }
}
