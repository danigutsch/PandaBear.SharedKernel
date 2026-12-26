using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Android;

/// <summary>Runs adb once with bytes for its standard input, and keeps at most <paramref name="maxOutputBytes"/> of its output.</summary>
internal delegate Task<CapturedProcessOutput> AdbRun(ProcessStartInfo startInfo, ReadOnlyMemory<byte> standardInput, int maxOutputBytes, CancellationToken cancellationToken);
