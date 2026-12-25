using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>Tells whether a program exists at its fixed system path.</summary>
internal static class SystemProgram
{
    /// <summary>Reports whether <c>/usr/bin/</c><paramref name="name"/> exists.</summary>
    public static async Task<bool> Exists(IProcessRunner observer, string name, CancellationToken cancellationToken)
    {
        var status = await AptBootstrap.Command(observer, "stat", ["--format=%f", "--", "/usr/bin/" + name], cancellationToken).ConfigureAwait(false);
        return status.IsSuccess;
    }
}
