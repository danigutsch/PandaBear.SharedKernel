namespace SharedKernel.Workstation;

/// <summary>The process that serves a named pipe.</summary>
/// <param name="Id">The number of the process, or 0 when Windows did not tell it.</param>
/// <param name="Program">The path of its program, or <see langword="null"/> when the account may not know it.</param>
/// <param name="CommandLine">Its command line, or <see langword="null"/> when the account may not know it.</param>
/// <param name="IsBusy">Whether the pipe accepted no connection in time, so that Windows could not tell its process.</param>
internal sealed record PipeOwner(int Id, string? Program = null, string? CommandLine = null, bool IsBusy = false);
