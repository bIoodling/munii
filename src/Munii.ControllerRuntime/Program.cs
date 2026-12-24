using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Munii;

internal static class Program
{
    private static readonly HashSet<DesktopKey> Held = new();
    private static readonly object InputLock = new();
    private static readonly ConsoleHandler ShutdownHandler = Shutdown;
    private static volatile bool interrupted;

    private static int Main(string[] arguments)
    {
        if (arguments.Length != 4 || !uint.TryParse(arguments[1], out uint slot) || slot >= 4 ||
            !int.TryParse(arguments[2], out int ownerId) || !Guid.TryParseExact(arguments[3], "N", out var token))
            return 2;
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "munii", "controller-runtime");
        string path = Path.GetFullPath(arguments[0]);
        if (!string.Equals(path, Path.Combine(root, token.ToString("N") + ".json"), StringComparison.OrdinalIgnoreCase))
            return 2;
        try
        {
            using var owner = Process.GetProcessById(ownerId);
            if (owner.HasExited || !string.Equals(owner.ProcessName, "munii", StringComparison.OrdinalIgnoreCase)) return 3;
            using var stop = EventWaitHandle.OpenExisting("Local\\MuniiController-" + token.ToString("N"));
            var profile = ControllerProfiles.Read(path);
            if (!profile.HasDesktopBindings) return 4;
            Console.Title = "munii optional desktop controller";
            Console.WriteLine($"Controller desktop mapping · {profile.DesktopTarget}");
            Console.WriteLine("Input is active only while the selected supported desktop application has focus.");
            Console.WriteLine("Close Controller studio, press Stop in munii or use Ctrl+C here to stop.");
            if (!SetConsoleCtrlHandler(ShutdownHandler, true)) return 5;
            uint previousProcess = 0;
            bool eligible = false;
            long nextTargetCheck = 0;
            var clock = Stopwatch.StartNew();
            while (!interrupted && !owner.HasExited && !stop.WaitOne(10))
            {
                var window = GetForegroundWindow();
                GetWindowThreadProcessId(window, out uint target);
                if (target != previousProcess || clock.ElapsedMilliseconds >= nextTargetCheck)
                {
                    if (target != previousProcess) ReleaseAll();
                    previousProcess = target;
                    eligible = IsTarget(target, profile.DesktopTarget);
                    nextTargetCheck = clock.ElapsedMilliseconds + 500;
                }
                var raw = eligible ? ControllerMonitor.Read(slot) : null;
                if (raw is null)
                {
                    ReleaseAll();
                    continue;
                }
                var desired = Desired(profile, raw.Value);
                lock (InputLock)
                {
                    if (interrupted) break;
                    foreach (var key in Held.Where(k => !desired.Contains(k)).ToArray()) Release(key);
                    if (GetForegroundWindow() != window)
                    {
                        ReleaseAll();
                        continue;
                    }
                    foreach (var key in desired)
                    {
                        if (interrupted || GetForegroundWindow() != window) break;
                        if (Held.Contains(key) || (GetAsyncKeyState((int)key) & 0x8000) != 0) continue;
                        if (!Send(key, false)) throw new InvalidOperationException("Windows rejected the input event.");
                        Held.Add(key);
                    }
                }
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
        finally
        {
            interrupted = true;
            ReleaseAll();
            SetConsoleCtrlHandler(ShutdownHandler, false);
        }
    }

    private static HashSet<DesktopKey> Desired(ControllerProfile profile, ControllerMonitor.State raw)
    {
        var result = new HashSet<DesktopKey>();
        var buttons = profile.Remap(raw.Pressed);
        foreach (var binding in profile.DesktopBindings)
            if ((binding.Key & buttons) != 0 && binding.Value != DesktopKey.Disabled) result.Add(binding.Value);
        void Stick(DesktopStickMode mode, (double X, double Y) stick)
        {
            if (mode == DesktopStickMode.Disabled) return;
            var keys = mode == DesktopStickMode.ArrowKeys
                ? (DesktopKey.Left, DesktopKey.Right, DesktopKey.Down, DesktopKey.Up)
                : (DesktopKey.A, DesktopKey.D, DesktopKey.S, DesktopKey.W);
            double threshold = profile.DesktopStickThreshold;
            if (stick.X <= -threshold) result.Add(keys.Item1);
            if (stick.X >= threshold) result.Add(keys.Item2);
            if (stick.Y <= -threshold) result.Add(keys.Item3);
            if (stick.Y >= threshold) result.Add(keys.Item4);
        }
        Stick(profile.DesktopLeftStick, profile.Left.Transform(raw.LeftX, raw.LeftY));
        Stick(profile.DesktopRightStick, profile.Right.Transform(raw.RightX, raw.RightY));
        if (profile.DesktopLeftTrigger != DesktopKey.Disabled &&
            profile.LeftTrigger.Transform(raw.LeftTrigger) >= Math.Max(.01, profile.LeftTrigger.Activation))
            result.Add(profile.DesktopLeftTrigger);
        if (profile.DesktopRightTrigger != DesktopKey.Disabled &&
            profile.RightTrigger.Transform(raw.RightTrigger) >= Math.Max(.01, profile.RightTrigger.Activation))
            result.Add(profile.DesktopRightTrigger);
        return result;
    }

    private static bool IsTarget(uint pid, DesktopApp target)
    {
        if (pid == 0) return false;
        IntPtr process = OpenProcess(0x1000, false, pid);
        if (process == IntPtr.Zero) return false;
        try
        {
            var buffer = new StringBuilder(32768);
            uint size = (uint)buffer.Capacity;
            if (!QueryFullProcessImageName(process, 0, buffer, ref size)) return false;
            string path = buffer.ToString();
            string executable = Path.GetFileName(path);
            string windows = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) + Path.DirectorySeparatorChar;
            string apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + Path.DirectorySeparatorChar;
            var identity = target switch
            {
                DesktopApp.Notepad => ("notepad.exe", "Microsoft.WindowsNotepad_"),
                DesktopApp.Paint => ("mspaint.exe", "Microsoft.Paint_"),
                DesktopApp.Calculator => ("CalculatorApp.exe", "Microsoft.WindowsCalculator_"),
                _ => ("", "")
            };
            if (target == DesktopApp.Calculator && string.Equals(executable, "calc.exe", StringComparison.OrdinalIgnoreCase))
                return path.StartsWith(windows, StringComparison.OrdinalIgnoreCase);
            if (!string.Equals(executable, identity.Item1, StringComparison.OrdinalIgnoreCase)) return false;
            return path.StartsWith(windows, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(apps + identity.Item2, StringComparison.OrdinalIgnoreCase);
        }
        finally { CloseHandle(process); }
    }

    private static bool Send(DesktopKey key, bool up)
    {
        uint flags = up ? 2u : 0u;
        if ((int)key is >= 33 and <= 40) flags |= 1;
        var input = new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { VirtualKey = (ushort)key, Flags = flags } } };
        return SendInput(1, new[] { input }, Marshal.SizeOf<Input>()) == 1;
    }

    private static void Release(DesktopKey key)
    {
        if (Send(key, true)) Held.Remove(key);
    }

    private static void ReleaseAll()
    {
        lock (InputLock)
            foreach (var key in Held.ToArray()) Release(key);
    }

    private static bool Shutdown(uint control)
    {
        interrupted = true;
        ReleaseAll();
        return true;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool ConsoleHandler(uint control);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetConsoleCtrlHandler(ConsoleHandler handler, [MarshalAs(UnmanagedType.Bool)] bool add);

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputData Data; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public HardwareInput Hardware;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HardwareInput { public uint Message; public ushort ParamLow, ParamHigh; }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] input, int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref uint capacity);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
