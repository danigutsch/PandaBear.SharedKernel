using SharedKernel.Observability.Npgsql;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Assertions on index-health assessments.</summary>
internal static class PostgreSqlIndexHealthAssessmentShouldExtensions
{
    /// <summary>Asserts the assessment carries the action and the reason.</summary>
    /// <param name="assessment">The assessment.</param>
    /// <param name="action">The expected action.</param>
    /// <param name="reason">The expected reason.</param>
    public static void ShouldRecommend(
        this PostgreSqlIndexHealthAssessment assessment,
        PostgreSqlIndexHealthRecommendationAction action,
        PostgreSqlIndexHealthRecommendationReason reason)
    {
        assessment.Action.ShouldBe(action);
        assessment.Reason.ShouldBe(reason);
    }
}
