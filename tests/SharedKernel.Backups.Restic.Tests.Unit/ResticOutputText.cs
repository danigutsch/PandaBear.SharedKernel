using System.Text;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Reads texts in place of the output streams of restic.</summary>
internal static class ResticOutputText
{
    /// <summary>Reads a standard output and a standard error.</summary>
    public static async Task<ResticOutput> Read(string output = "", string error = "")
    {
        using MemoryStream outputStream = new(Encoding.UTF8.GetBytes(output));
        using MemoryStream errorStream = new(Encoding.UTF8.GetBytes(error));
        return await ResticOutput.Read(outputStream, errorStream, TestContext.Current.CancellationToken);
    }
}
