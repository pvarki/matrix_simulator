using System.Runtime.InteropServices;

namespace Twin.Acceptance.Tests.Performance;

/// <summary>
/// The CPU time the calling thread has used so far: the clock for the timed tests (<see cref="TimedTests"/>). Unlike
/// wall-clock time it does not count the time the thread waits for a core while other tests or processes use them all,
/// so it measures the simulation's own work. The simulation is single-threaded and does no I/O, so its whole cost runs
/// on the test's thread and shows here.
/// </summary>
/// <remarks>
/// Windows counts thread time in whole clock ticks, 15.6 ms by default, so a single measurement there is only that
/// exact. Every limit is many ticks long.
/// </remarks>
public static class ThreadCpuTime
{
    /// <summary>The calling thread's CPU time, user and kernel, since it started.</summary>
    public static TimeSpan Now()
    {
        if (OperatingSystem.IsWindows())
        {
            return NativeMethods.GetThreadTimes(NativeMethods.GetCurrentThread(), out _, out _, out var kernel, out var user) != 0
                ? TimeSpan.FromTicks(kernel + user) // FILETIME units, 100 ns: the same as TimeSpan ticks
                : throw new InvalidOperationException($"GetThreadTimes failed: {Marshal.GetLastPInvokeError()}");
        }

        // CLOCK_THREAD_CPUTIME_ID is 3 on Linux and 16 on macOS.
        var clock = OperatingSystem.IsMacOS() ? 16 : 3;
        return NativeMethods.clock_gettime(clock, out var time) == 0
            ? TimeSpan.FromTicks((time.Seconds * TimeSpan.TicksPerSecond) + (time.Nanoseconds / 100))
            : throw new InvalidOperationException($"clock_gettime failed: {Marshal.GetLastPInvokeError()}");
    }

    private static class NativeMethods
    {
        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern nint GetCurrentThread();

        [DllImport("kernel32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int GetThreadTimes(nint thread, out long creation, out long exit, out long kernel, out long user);

        [DllImport("libc", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        public static extern int clock_gettime(int clock, out Timespec time);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Timespec
    {
        public long Seconds;
        public long Nanoseconds;
    }
}
