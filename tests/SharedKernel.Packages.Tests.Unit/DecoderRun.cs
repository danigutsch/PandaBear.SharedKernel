using System.Diagnostics;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>One run of a decoding program.</summary>
/// <param name="StartInfo">How the program was started.</param>
/// <param name="MaxOutputBytes">The most bytes that the program may write.</param>
internal sealed record DecoderRun(ProcessStartInfo StartInfo, long MaxOutputBytes);
