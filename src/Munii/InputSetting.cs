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

    public static InputSetting[] Desktop => [
        new("menu-animation", "Menu animation", "Controls animated appearance of native menus.", 0x1002, 0x1003, 0, 1, true),
        new("combo-animation", "Combo box animation", "Controls slide-open transitions in native combo boxes.", 0x1004, 0x1005, 0, 1, true),
        new("list-scroll", "List box smooth scrolling", "Controls animated scrolling in native list boxes.", 0x1006, 0x1007, 0, 1, true),
        new("selection-fade", "Menu selection fade", "Controls whether a selected native menu item fades away.", 0x1014, 0x1015, 0, 1, true),
        new("tooltip-animation", "Tooltip animation", "Controls animated appearance of native tooltips.", 0x1016, 0x1017, 0, 1, true),
        new("cursor-shadow", "Cursor shadow", "Controls the visual shadow on the Windows cursor.", 0x101a, 0x101b, 0, 1, true)
    ];

    public string Display(string value) => Minimum == 0 && Maximum == 1
        ? value == "0" ? "Off" : "On"
        : value;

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
