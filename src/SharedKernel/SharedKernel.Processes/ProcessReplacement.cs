using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Processes;

/// <summary>
/// Replaces the running Linux process with another program (<c>execv</c>), for a wrapper that prepares the environment of one program and
/// then becomes it. The program keeps the process ID, the terminal, the open standard streams, and the parent that reads its exit status.
/// </summary>
[SupportedOSPlatform("linux")]
public static partial class ProcessReplacement
{
    private const string Library = "libc";
    private const int BrokenPipe = 13;
    private const uint OwnerOnly = 0x3F;

    /// <summary>
    /// Replaces this process with <paramref name="program"/>, which gets the last <paramref name="argumentCount"/> arguments of this
    /// process as their original bytes, so an argument that is not valid UTF-8 arrives unchanged. It returns only by throwing. The
    /// changes to the environment then stay in this process, which should report the failure and exit.
    /// </summary>
    /// <param name="program">The absolute path of the program.</param>
    /// <param name="argumentCount">How many arguments at the end of the command line of this process the program gets.</param>
    /// <param name="environment">The variables to set, or to remove with <see langword="null"/>. The others are inherited.</param>
    /// <param name="ownerOnlyFiles">Whether only the owner can use the files that the program creates (<c>umask 077</c>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="program"/> or <paramref name="environment"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="program"/> is not an absolute path or has a null character, or a variable cannot be set.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="argumentCount"/> is negative or more than this process has.</exception>
    /// <exception cref="Win32Exception">The program cannot be started. The exception holds the error of the operating system.</exception>
    [DoesNotReturn]
    public static void ForwardArguments(string program, int argumentCount, IReadOnlyDictionary<string, string?> environment, bool ownerOnlyFiles = false)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentOutOfRangeException.ThrowIfNegative(argumentCount);
        if (!Path.IsPathFullyQualified(program) || program.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("The program must be an absolute path.", nameof(program));
        }

        // WHY: The managed argument strings can hold replacement characters, so the bytes come from the kernel.
        var commandLine = BoundedReader.ReadAllBytes("/proc/self/cmdline", BoundedReader.TextFileLimit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(argumentCount, commandLine.AsSpan().Count((byte)0) - 1);
        var start = Tail(commandLine, argumentCount);
        Apply(environment);
        var mask = ownerOnlyFiles ? SetFileMask(OwnerOnly) : 0;

        // WHY: .NET ignores SIGPIPE, and an ignored signal stays ignored in the new program. A handled signal gets its default
        // action there. Setting the default action here would let a write to a closed pipe on another thread end this process
        // while the start can still fail. abs takes the signal number as its argument and changes nothing, so it is a handler that
        // any thread can run.
        var handler = SetSignalHandler(BrokenPipe, NativeLibrary.GetExport(NativeLibrary.GetMainProgramHandle(), "abs"));
        var error = Execute(program, commandLine.AsSpan(start), argumentCount);
        _ = SetSignalHandler(BrokenPipe, handler);
        if (ownerOnlyFiles)
        {
            _ = SetFileMask(mask);
        }

        throw new Win32Exception(error, $"Failed to start {program}: {Marshal.GetPInvokeErrorMessage(error)}");
    }

    /// <summary>Returns where the last <paramref name="count"/> arguments start; every argument ends with a null byte.</summary>
    private static int Tail(ReadOnlySpan<byte> commandLine, int count)
    {
        var start = commandLine.Length;
        for (var index = 0; index < count; index++)
        {
            start = commandLine[..(start - 1)].LastIndexOf((byte)0) + 1;
        }

        return start;
    }

    private static void Apply(IReadOnlyDictionary<string, string?> environment)
    {
        foreach (var (name, value) in environment)
        {
            // WHY: Environment.SetEnvironmentVariable changes only the managed copy, which execv does not read.
            var isUsable = !name.Contains('\0', StringComparison.Ordinal) && value?.Contains('\0', StringComparison.Ordinal) != true;
            if (!isUsable || (value is null ? UnsetVariable(name) : SetVariable(name, value, 1)) != 0)
            {
                throw new ArgumentException($"The environment variable {name} cannot be set.", nameof(environment));
            }
        }
    }

    private static unsafe int Execute(string program, ReadOnlySpan<byte> arguments, int count)
    {
        var path = Encoding.UTF8.GetBytes(program + '\0');
        var pointers = new nint[count + 2];
        fixed (byte* executable = path, first = arguments)
        fixed (nint* vector = pointers)
        {
            pointers[0] = (nint)executable;
            var offset = 0;
            for (var index = 0; index < count; index++)
            {
                pointers[index + 1] = (nint)(first + offset);
                offset += arguments[offset..].IndexOf((byte)0) + 1;
            }

            _ = ExecuteProgram(executable, vector);
            return Marshal.GetLastPInvokeError();
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Library, EntryPoint = "execv", SetLastError = true)]
    private static unsafe partial int ExecuteProgram(byte* program, nint* arguments);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Library, EntryPoint = "setenv", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int SetVariable(string name, string value, int overwrite);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Library, EntryPoint = "unsetenv", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int UnsetVariable(string name);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Library, EntryPoint = "umask")]
    private static partial uint SetFileMask(uint mask);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Library, EntryPoint = "signal")]
    private static partial nint SetSignalHandler(int signal, nint handler);
}
