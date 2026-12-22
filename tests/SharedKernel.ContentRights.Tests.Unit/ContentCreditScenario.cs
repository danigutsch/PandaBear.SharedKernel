namespace SharedKernel.ContentRights.Tests.Unit;

/// <summary>Builds content credits in the review states that the credit tests start from.</summary>
internal static class ContentCreditScenario
{
    /// <summary>Creates a valid credit that has been recorded and not yet approved.</summary>
    /// <param name="subjectId">The content item the credit belongs to.</param>
    public static ContentCredit Recorded(Guid subjectId) =>
        ContentCredit.Record(subjectId, ContentCreditTestFields.Valid()).ShouldBeSuccess();

    /// <summary>Creates a valid credit that has been approved and published.</summary>
    /// <param name="subjectId">The content item the credit belongs to.</param>
    public static ContentCredit Published(Guid subjectId)
    {
        var credit = Recorded(subjectId);
        credit.Approve().ShouldBeSuccess();
        credit.Publish().ShouldBeSuccess();
        return credit;
    }
}
