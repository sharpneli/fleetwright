using System.Runtime.InteropServices;

namespace Fleetwright.Sim;

/// <summary>Windows 11 runs a process slower while its window isn't the one in front, or when it has none (its "power
/// throttling", by the scheduler's quality of service): the sim lost a quarter of its speed when the game wasn't focused, and
/// every headless bench ran so (docs/profiling.md "The game against the sim alone"). A process can ask not to be.</summary>
public static class FullSpeed
{
    const int ProcessPowerThrottling = 4;
    const uint Version = 1, ExecutionSpeed = 1;

    [StructLayout(LayoutKind.Sequential)]
    struct ThrottlingState
    {
        public uint Version, ControlMask, StateMask;
    }

    [DllImport("kernel32.dll")]
    static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetProcessInformation(nint process, int what, in ThrottlingState state, int size);

    /// <summary>Asks for full speed whatever window is in front, for this process's life. False where Windows has no such
    /// setting (before 10's 1709) or refuses, and on other systems, where there's nothing to ask: all goes on as before.</summary>
    public static bool Ask()
    {
        if (!OperatingSystem.IsWindows())
            return false;
        // the speed is ours to control (the mask), and not throttled (the state's bit clear)
        var state = new ThrottlingState { Version = Version, ControlMask = ExecutionSpeed, StateMask = 0 };
        try
        {
            return SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, in state, Marshal.SizeOf<ThrottlingState>());
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }
}
