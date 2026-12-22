using SharedKernel.Observability.Npgsql;
using SharedKernel.Testing;
using static SharedKernel.Observability.Tests.Unit.PostgreSqlIndexEvidenceScenarios;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Tests how PostgreSqlIndexHealthRecommendationPolicy maps index and table evidence to an action and reason.</summary>
[TestScope(TestScope.Unit)]
[Trait(TestTraits.ComponentName, TestTraits.PostgreSqlObservabilityComponent)]
public sealed class PostgreSqlIndexHealthRecommendationPolicyTests
{
    [Fact]
    public void Assess_returns_insufficient_evidence_when_the_statistics_window_is_too_short()
    {
        // Arrange
        var evidence = IdleIndex() with { StatisticsWindow = TimeSpan.FromDays(1) };

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.InsufficientEvidence,
            PostgreSqlIndexHealthRecommendationReason.StatisticsWindowTooShort);
    }

    [Fact]
    public void Assess_returns_insufficient_evidence_when_statistics_are_unavailable()
    {
        // Arrange
        var evidence = SequentiallyScannedTable() with { StatisticsWindow = null };

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.InsufficientEvidence,
            PostgreSqlIndexHealthRecommendationReason.StatisticsUnavailable);
    }

    [Fact]
    public void Assess_returns_insufficient_evidence_when_statistics_are_unreliable()
    {
        // Arrange
        var evidence = SequentiallyScannedTable() with { StatisticsAreReliable = false };

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.InsufficientEvidence,
            PostgreSqlIndexHealthRecommendationReason.StatisticsWindowTooShort);
    }

    [Fact]
    public void Assess_returns_insufficient_evidence_for_a_small_table()
    {
        // Arrange
        var evidence = SequentiallyScannedTable() with { TuplesRead = 99_990, EstimatedRows = 9_999 };

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.InsufficientEvidence,
            PostgreSqlIndexHealthRecommendationReason.TableTooSmall);
    }

    [Fact]
    public void Assess_does_not_recommend_removing_a_protected_index()
    {
        // Arrange
        var evidence = IdleIndex() with { IsProtected = true };

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.InsufficientEvidence,
            PostgreSqlIndexHealthRecommendationReason.ProtectedIndex);
    }

    [Fact]
    public void Assess_does_not_recommend_removing_an_index_without_a_per_object_observation_window()
    {
        // Arrange
        var evidence = IdleIndex();

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.InsufficientEvidence,
            PostgreSqlIndexHealthRecommendationReason.PerObjectStatisticsWindowUnavailable);
    }

    [Fact]
    public void Assess_does_not_recommend_changing_a_partial_or_expression_index()
    {
        // Arrange
        var evidence = IdleIndex() with { IsSimple = false };

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.InsufficientEvidence,
            PostgreSqlIndexHealthRecommendationReason.UnsupportedIndexShape);
    }

    [Fact]
    public void Assess_does_not_recommend_changing_an_unusable_index()
    {
        // Arrange
        var evidence = ReadHeavyIndex() with { IsUsable = false };

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.InsufficientEvidence,
            PostgreSqlIndexHealthRecommendationReason.UnsupportedIndexShape);
    }

    [Fact]
    public void Assess_does_not_recommend_changing_an_index_below_the_activity_threshold()
    {
        // Arrange
        var evidence = ReadHeavyIndex() with { ScanCount = 99 };

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.InsufficientEvidence,
            PostgreSqlIndexHealthRecommendationReason.InsufficientActivity);
    }

    [Fact]
    public void Assess_recommends_human_review_for_high_index_read_volume()
    {
        // Arrange
        var evidence = ReadHeavyIndex();

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.ReviewModification,
            PostgreSqlIndexHealthRecommendationReason.HighIndexReadVolume);
    }

    [Fact]
    public void Assess_recommends_human_review_for_high_sequential_scan_volume()
    {
        // Arrange
        var evidence = SequentiallyScannedTable();

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.ReviewCreation,
            PostgreSqlIndexHealthRecommendationReason.HighSequentialScanVolume);
    }

    [Fact]
    public void Assess_does_not_recommend_creating_an_index_below_the_activity_threshold()
    {
        // Arrange
        var evidence = SequentiallyScannedTable() with { ScanCount = 999 };

        // Act
        var assessment = PostgreSqlIndexHealthRecommendationPolicy.Assess(evidence);

        // Assert
        assessment.ShouldRecommend(
            PostgreSqlIndexHealthRecommendationAction.InsufficientEvidence,
            PostgreSqlIndexHealthRecommendationReason.InsufficientActivity);
    }
}
