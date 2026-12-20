using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.IntegrationTesting;

/// <summary>
/// One started application of an <see cref="AspireSystemFixture"/> profile. Disposing it stops the application and then, unless the whole
/// workspace is about to be removed, the profile's folder, so a restarted profile gets an empty folder again.
/// </summary>
/// <param name="application">The started application.</param>
/// <param name="removeFolder">Removes the profile's folder, or does nothing when the fixture removes the workspace instead.</param>
internal sealed class AspireProfileRun(AspireTestApplication application, Func<ValueTask> removeFolder) : IAsyncDisposable
{
    /// <summary>Gets the started application.</summary>
    public AspireTestApplication Application => application;

    /// <summary>Stops the application, then removes the profile's folder even when stopping failed.</summary>
    /// <returns>A task that completes when both are done.</returns>
    /// <exception cref="AggregateException">Stopping the application and removing its folder both failed.</exception>
    [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "The folder is removed before a stop failure is reported.")]
    public async ValueTask DisposeAsync()
    {
        Exception? stopFailure = null;
        try
        {
            await application.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            stopFailure = failure;
        }

        try
        {
            await removeFolder().ConfigureAwait(false);
        }
        catch (Exception folderFailure) when (stopFailure is not null)
        {
            throw new AggregateException("Stopping the application and removing its folder failed.", stopFailure, folderFailure);
        }

        if (stopFailure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(stopFailure);
        }
    }
}
