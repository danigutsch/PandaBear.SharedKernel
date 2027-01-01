using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharedKernel.IO;

namespace SharedKernel.Forge;

/// <summary>
/// The lock of the one train of a clone and the files beside it: the round that the running train published, and how the last
/// train ended. They live in the directory that every worktree of the clone shares.
/// </summary>
/// <param name="directory">The common Git directory of the clone.</param>
internal sealed class TrainJournal(string directory)
{
    /// <summary>Gets the file that a detached train writes its lines to.</summary>
    public string LogPath { get; } = Path.Combine(directory, "merge-train.log");

    private string LockPath { get; } = Path.Combine(directory, "merge-train.lock");

    private string RoundPath { get; } = Path.Combine(directory, "merge-train.state");

    private string EndPath { get; } = Path.Combine(directory, "merge-train.last");

    /// <summary>
    /// Takes the lock, or returns <see langword="null"/> when another train holds it. The operating system releases the lock
    /// when its holder ends, however it ends, so a killed train leaves nothing to clean up.
    /// </summary>
    public IDisposable? TryLock()
    {
        try
        {
            return new Held(new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None), RoundPath);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Publishes a round. The file is replaced in one step, so a reader sees a whole round.</summary>
    public void Publish(TrainRound round) => Write(RoundPath, round, TrainJournalJsonContext.Default.TrainRound);

    /// <summary>Reads the round that the running train published last, or <see langword="null"/>.</summary>
    public TrainRound? ReadRound() => Read(RoundPath, TrainJournalJsonContext.Default.TrainRound);

    /// <summary>Records how a train ended.</summary>
    public void RecordEnd(TrainEnd end) => Write(EndPath, end, TrainJournalJsonContext.Default.TrainEnd);

    /// <summary>Reads how the last train ended, or <see langword="null"/>.</summary>
    public TrainEnd? ReadEnd() => Read(EndPath, TrainJournalJsonContext.Default.TrainEnd);

    private static void Write<T>(string path, T value, JsonTypeInfo<T> type)
    {
        var temporary = path + ".new";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(value, type));
        File.Move(temporary, path, overwrite: true);
    }

    private static T? Read<T>(string path, JsonTypeInfo<T> type)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize(BoundedReader.ReadAllBytes(path, BoundedReader.TextFileLimit), type);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private sealed class Held(FileStream stream, string roundPath) : IDisposable
    {
        public void Dispose()
        {
            // WHY: only the holder clears the round. It says what a running train does, and this train is ending.
            File.Delete(roundPath);
            stream.Dispose();
        }
    }
}
