namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how an answer is classified as resolving or blocked for each native blocking type.</summary>
public sealed class AdblockAnswerTests
{
    [Theory]
    [InlineData("NoError", 1, "192.0.2.7", true, false)]
    [InlineData("NoError", 1, "0.0.0.0", false, true)]
    [InlineData("noerror", 2, "::", false, true)]
    [InlineData("NoError", 0, "", false, false)]
    [InlineData("NxDomain", 0, "", false, false)]
    [InlineData("NoError", 2, "0.0.0.0,192.0.2.7", true, false)]
    public void Resolution_requires_noerror_and_an_answer_that_is_not_purely_the_sinkhole(string rcode, int count, string addresses, bool resolves, bool sinkhole)
    {
        // Act
        var answer = new AdblockAnswer(rcode, count, string.IsNullOrEmpty(addresses) ? [] : addresses.Split(','));

        // Assert
        answer.Resolves.ShouldBe(resolves);
        answer.SinkholeOnly.ShouldBe(sinkhole);
    }

    [Theory]
    [InlineData("AnyAddress", "NoError", 1, "0.0.0.0", true)]
    [InlineData("AnyAddress", "NoError", 0, "", true)]
    [InlineData("AnyAddress", "NxDomain", 0, "", false)]
    [InlineData("AnyAddress", "NoError", 1, "192.0.2.7", false)]
    [InlineData("NxDomain", "NxDomain", 0, "", true)]
    [InlineData("NxDomain", "NoError", 1, "0.0.0.0", false)]
    [InlineData("CustomAddress", "NxDomain", 0, "", true)]
    [InlineData("CustomAddress", "NoError", 0, "", true)]
    [InlineData("CustomAddress", "NoError", 1, "::", true)]
    [InlineData("CustomAddress", "NoError", 1, "192.0.2.7", false)]
    public void A_blocked_shape_is_the_one_the_configured_type_produces(string type, string rcode, int count, string addresses, bool blocked)
    {
        // Arrange
        var answer = new AdblockAnswer(rcode, count, string.IsNullOrEmpty(addresses) ? [] : addresses.Split(','));

        // Act, Assert
        answer.LooksBlocked(type).ShouldBe(blocked);
    }
}
