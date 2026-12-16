namespace SharedKernel.ContentRights;

/// <summary>Confirms that a content item that a credit names exists.</summary>
public interface IContentCreditSubjects
{
    /// <summary>Returns whether the content item exists.</summary>
    /// <param name="subjectId">The content item to look up.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns><see langword="true"/> when the content item exists.</returns>
    ValueTask<bool> Exists(Guid subjectId, CancellationToken ct);
}
