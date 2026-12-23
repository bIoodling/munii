using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Munii;

internal sealed class InputSetting(string id, string name, string description,
    uint getAction, uint setAction, int minimum, int maximum, bool usePointer) : ISetting
{
    public string Id => id;
    public string Name => name;
    public string Description => description;
    public int Minimum => minimum;
    public int Maximum => maximum;

    public static InputSetting[] All => [
        new("mouse-speed", "Mouse pointer speed", "Controls desktop pointer movement. Raw-input games may ignore this setting.",
            0x70, 0x71, 1, 20, true),
        new("keyboard-speed", "Keyboard repeat speed", "Controls how quickly a held key repeats in Windows.",
            0x0A, 0x0B, 0, 31, false),
        new("keyboard-delay", "Keyboard repeat delay", "Controls how long before a held key begins repeating.",
            0x16, 0x17, 0, 3, false)
    ];

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Get(uint action, uint parameter, out int value, uint flags);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Set(uint action, uint parameter, IntPtr value, uint flags);

    public string Read()
    {
        if (!Get(getAction, 0, out int value, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return value.ToString(CultureInfo.InvariantCulture);
    }

    public void Write(string value)
    {
        int parsed = int.Parse(value, CultureInfo.InvariantCulture);
        if (parsed < minimum || parsed > maximum) throw new ArgumentOutOfRangeException(nameof(value));
        if (!Set(setAction, usePointer ? 0u : (uint)parsed, usePointer ? new IntPtr(parsed) : IntPtr.Zero, 3))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }
}
