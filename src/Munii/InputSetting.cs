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
            0x16, 0x17, 0, 3, false),
        new("mouse-hover-time", "Mouse hover delay", "Time before native hover events are generated, in milliseconds.", 0x66, 0x67, 10, 5000, false),
        new("mouse-hover-width", "Mouse hover width", "Horizontal movement tolerance for native hover events, in pixels.", 0x62, 0x63, 1, 100, false),
        new("mouse-hover-height", "Mouse hover height", "Vertical movement tolerance for native hover events, in pixels.", 0x64, 0x65, 1, 100, false),
        new("wheel-scroll-lines", "Vertical wheel scroll lines", "Suggested vertical scroll lines per wheel movement. -1 scrolls one page.", 0x68, 0x69, -1, 100, false),
        new("wheel-scroll-chars", "Horizontal wheel scroll characters", "Suggested horizontal scroll characters per wheel movement.", 0x6c, 0x6d, 0, 100, false),
        new("mouse-trails", "Pointer trails", "Controls the number of pointer trail cursors. Zero or one disables trails.", 0x5e, 0x5d, 0, 7, false),
        new("mouse-snap", "Snap to default button", "Moves the pointer to the default button of supported dialogs.", 0x5f, 0x60, 0, 1, false),
        new("mouse-sonar", "Find pointer with Ctrl", "Shows a pointer locator when Ctrl is pressed.", 0x101c, 0x101d, 0, 1, true),
        new("mouse-vanish", "Hide pointer while typing", "Hides the desktop pointer during typing in supported apps.", 0x1020, 0x1021, 0, 1, true),
        new("keyboard-cues", "Always show keyboard cues", "Displays underlined access keys in supported menus.", 0x100a, 0x100b, 0, 1, true)
    ];

    public static InputSetting[] Desktop => [
        new("menu-animation", "Menu animation", "Controls animated appearance of native menus.", 0x1002, 0x1003, 0, 1, true),
        new("combo-animation", "Combo box animation", "Controls slide-open transitions in native combo boxes.", 0x1004, 0x1005, 0, 1, true),
        new("list-scroll", "List box smooth scrolling", "Controls animated scrolling in native list boxes.", 0x1006, 0x1007, 0, 1, true),
        new("selection-fade", "Menu selection fade", "Controls whether a selected native menu item fades away.", 0x1014, 0x1015, 0, 1, true),
        new("tooltip-animation", "Tooltip animation", "Controls animated appearance of native tooltips.", 0x1016, 0x1017, 0, 1, true),
        new("cursor-shadow", "Cursor shadow", "Controls the visual shadow on the Windows cursor.", 0x101a, 0x101b, 0, 1, true),
        new("menu-fade", "Menu fade", "Uses fading rather than slide effects in supported menus when menu animation is active.", 0x1012, 0x1013, 0, 1, true),
        new("tooltip-fade", "Tooltip fade", "Controls fade effects when tooltip animation is active.", 0x1018, 0x1019, 0, 1, true),
        new("client-animation", "Window client-area animation", "Controls animations in supported application client areas.", 0x1042, 0x1043, 0, 1, true),
        new("window-shadow", "Window drop shadows", "Controls native window drop shadow preference.", 0x1024, 0x1025, 0, 1, true),
        new("gradient-captions", "Gradient window captions", "Enables gradient title bars in compatible classic controls.", 0x1008, 0x1009, 0, 1, true),
        new("hot-tracking", "Hot tracking", "Highlights supported controls when the pointer passes over them.", 0x100e, 0x100f, 0, 1, true)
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
