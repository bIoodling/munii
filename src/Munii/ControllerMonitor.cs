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
