using System;
using System.Runtime.InteropServices;

namespace Munii;

internal static class ControllerMonitor
{
    [Flags]
    internal enum Buttons : ushort
    {
        DPadUp = 1, DPadDown = 2, DPadLeft = 4, DPadRight = 8,
        Start = 16, Back = 32, LeftStick = 64, RightStick = 128,
        LeftBumper = 256, RightBumper = 512, A = 4096, B = 8192, X = 16384, Y = 32768
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct State
    {
        public uint Packet;
        public Buttons Pressed;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint index, out State state);

    [StructLayout(LayoutKind.Sequential)]
    private struct Gamepad
    {
        public ushort Pressed;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Vibration
    {
        public ushort Low, High;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Capabilities
    {
        public byte Type, Subtype;
        public ushort Flags;
        public Gamepad Gamepad;
        public Vibration Vibration;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Battery
    {
        public byte Type, Level;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetCapabilities(uint index, uint flags, out Capabilities caps);
    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetBatteryInformation(uint index, byte deviceType, out Battery battery);
    [DllImport("xinput1_4.dll")]
    private static extern uint XInputSetState(uint index, ref Vibration vibration);

    internal sealed record DeviceInfo(string Type, string Connection, string Battery, bool HasVibration);

    public static DeviceInfo? Info(uint slot)
    {
        uint result = XInputGetCapabilities(slot, 0, out var capabilities);
        if (result == 1167) return null;
        if (result != 0) throw new System.ComponentModel.Win32Exception((int)result);
        string type = capabilities.Subtype switch
        {
            1 => "XInput gamepad",
            2 => "Racing wheel",
            3 => "Arcade stick",
            4 => "Flight stick",
            5 => "Dance pad",
            6 => "Guitar",
            7 => "Alternate guitar",
            8 => "Drum kit",
            11 => "Bass guitar",
            19 => "Arcade pad",
            _ => "XInput device"
        };
        string connection = (capabilities.Flags & 2) != 0 ? "Wireless (driver reported)" : "Wired or virtual";
        string battery = "Unavailable";
        if (XInputGetBatteryInformation(slot, 0, out var charge) == 0)
        {
            battery = charge.Type switch
            {
                0 => "Disconnected",
                1 => "Wired",
                255 => "Unknown battery type",
                _ => charge.Level switch { 0 => "Empty", 1 => "Low", 2 => "Medium", 3 => "Full", _ => "Unknown" }
            };
        }
        return new DeviceInfo(type, connection, battery, (capabilities.Flags & 1) != 0 ||
            capabilities.Vibration.Low != 0 || capabilities.Vibration.High != 0);
    }

    public static void Vibrate(uint slot, double low, double high)
    {
        if (slot >= 4 || !double.IsFinite(low) || low < 0 || low > 1 ||
            !double.IsFinite(high) || high < 0 || high > 1) throw new ArgumentOutOfRangeException(nameof(low));
        var vibration = new Vibration { Low = (ushort)(low * ushort.MaxValue), High = (ushort)(high * ushort.MaxValue) };
        uint result = XInputSetState(slot, ref vibration);
        if (result != 0) throw new System.ComponentModel.Win32Exception((int)result);
    }

    public static State? Read(uint index)
    {
        if (index >= 4) throw new ArgumentOutOfRangeException(nameof(index));
        uint result = XInputGetState(index, out var state);
        if (result == 1167) return null;
        if (result != 0) throw new System.ComponentModel.Win32Exception((int)result);
        return state;
    }

    public static (double X, double Y) Normalize(short x, short y, double deadzone)
    {
        if (deadzone < 0 || deadzone >= 1 || !double.IsFinite(deadzone))
            throw new ArgumentOutOfRangeException(nameof(deadzone));
        double nx = x / (x < 0 ? 32768d : 32767d);
        double ny = y / (y < 0 ? 32768d : 32767d);
        double length = Math.Sqrt(nx * nx + ny * ny);
        if (length <= deadzone) return (0, 0);
        double magnitude = (Math.Min(1, length) - deadzone) / (1 - deadzone);
        return (nx / length * magnitude, ny / length * magnitude);
    }
}
