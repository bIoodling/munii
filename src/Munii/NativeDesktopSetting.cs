using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace Munii;

internal enum DesktopParameterStyle { Ui, Value, Reference, Animation, MetricUi, DoubleClickUi }
internal sealed record DesktopOption(int Value, string Label)
{
    public override string ToString() => Label;
}
internal sealed record DesktopParameter(string Id, string Name, string Category, string Description,
    uint GetAction, uint SetAction, DesktopParameterStyle Style, int Minimum, int Maximum, string Unit = "",
    int Metric = 0, DesktopOption[]? Options = null, bool Boolean = false);

internal sealed class NativeDesktopSetting(DesktopParameter parameter) : ICompareSetting
{
    private const string Source = "https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow";
    private static DesktopParameter Flag(string id, string name, string category, string description, uint get, uint set, DesktopParameterStyle style) =>
        new(id, name, category, description, get, set, style, 0, 1,
            Options: [new(0, "Off"), new(1, "On")], Boolean: true);

    public static IReadOnlyList<DesktopParameter> Definitions { get; } =
    [
        Flag("full-window-drag", "Show contents while dragging", "Desktop effects",
            "Displays the window contents during a native drag. Turning it off uses the outline where supported.",
            0x26, 0x25, DesktopParameterStyle.Ui),
        Flag("minimize-animation", "Minimize and maximize animations", "Desktop effects",
            "Controls the native minimize/maximize animation, separately from application client-area animations.",
            0x48, 0x49, DesktopParameterStyle.Animation),
        Flag("font-smoothing", "Font smoothing", "Desktop effects",
            "Controls font antialiasing in applications that use Windows system text preferences. Disabling can reduce readability.",
            0x4A, 0x4B, DesktopParameterStyle.Ui),
        new("font-smoothing-type", "Font smoothing method", "Desktop effects",
            "Selects grayscale or ClearType text smoothing when system font smoothing is enabled.",
            0x200A, 0x200B, DesktopParameterStyle.Value, 1, 2,
            Options: [new(1, "Standard"), new(2, "ClearType")]),
        new("font-smoothing-contrast", "ClearType contrast", "Desktop effects",
            "Controls ClearType text contrast where preferred by the display and application.",
            0x200C, 0x200D, DesktopParameterStyle.Value, 1000, 2200),
        new("font-smoothing-orientation", "ClearType subpixel orientation", "Desktop effects",
            "Selects the panel's RGB or BGR subpixel orientation for system text rendering.",
            0x2012, 0x2013, DesktopParameterStyle.Value, 0, 1,
            Options: [new(0, "BGR"), new(1, "RGB")]),
        Flag("icon-title-wrap", "Wrap desktop icon titles", "Desktop effects",
            "Allows long icon labels to wrap in supported large-icon views.",
            0x19, 0x1A, DesktopParameterStyle.Ui),
        new("horizontal-icon-spacing", "Horizontal icon spacing", "Desktop effects",
            "Changes the width of a native large-icon layout cell.",
            0x0D, 0x0D, DesktopParameterStyle.Ui, 32, 500, "px"),
        new("vertical-icon-spacing", "Vertical icon spacing", "Desktop effects",
            "Changes the height of a native large-icon layout cell.",
            0x18, 0x18, DesktopParameterStyle.Ui, 32, 500, "px"),
        new("menu-show-delay", "Submenu opening delay", "Desktop effects",
            "Controls how long a hovered submenu waits before appearing.",
            0x6A, 0x6B, DesktopParameterStyle.Ui, 0, 5000, "ms"),
        Flag("window-arrangement", "Window arrangement", "Window behavior",
            "Enables Windows desktop docking and sizing behavior.",
            0x82, 0x83, DesktopParameterStyle.Value),
        Flag("dock-window", "Dock windows on drag", "Window behavior",
            "Allows window docking at the top, left and right monitor edges when arrangement is enabled.",
            0x90, 0x91, DesktopParameterStyle.Value),
        Flag("restore-maximized-drag", "Restore maximized window on drag", "Window behavior",
            "Restores maximized windows when their caption is dragged and arrangement is enabled.",
            0x8C, 0x8D, DesktopParameterStyle.Value),
        Flag("snap-window-sizing", "Snap vertical window sizing", "Window behavior",
            "Maximizes a resized window vertically at a monitor edge when arrangement is enabled.",
            0x8E, 0x8F, DesktopParameterStyle.Value),
        new("mouse-docking-threshold", "Mouse docking threshold", "Window behavior",
            "Distance from a monitor edge where mouse window docking begins, when arrangement is enabled.",
            0x7E, 0x7F, DesktopParameterStyle.Reference, 0, 250, "px"),
        new("mouse-undocking-threshold", "Mouse undocking threshold", "Window behavior",
            "Distance from a monitor edge where a docked window is undocked by a mouse drag.",
            0x84, 0x85, DesktopParameterStyle.Reference, 0, 250, "px"),
        new("mouse-side-move-threshold", "Mouse vertical-restore threshold", "Window behavior",
            "Distance from the monitor top where a vertically maximized window restores during a mouse drag.",
            0x88, 0x89, DesktopParameterStyle.Reference, 0, 250, "px"),
        Flag("focus-follows-pointer", "Focus follows pointer", "Window behavior",
            "Activates the window beneath the mouse, which changes normal keyboard focus behavior.",
            0x1000, 0x1001, DesktopParameterStyle.Value),
        Flag("focus-follows-pointer-raise", "Raise hover-focused windows", "Window behavior",
            "Raises a window activated through focus-follows-pointer.",
            0x100C, 0x100D, DesktopParameterStyle.Value),
        new("focus-follows-pointer-delay", "Hover focus delay", "Window behavior",
            "Controls the time before active window tracking changes focus.",
            0x2002, 0x2003, DesktopParameterStyle.Value, 0, 10000, "ms"),
        new("foreground-flash-count", "Taskbar foreground-request flashes", "Window behavior",
            "Controls how many taskbar flashes signal a refused foreground request.",
            0x2004, 0x2005, DesktopParameterStyle.Value, 1, 20),
        new("mouse-wheel-routing", "Mouse wheel input routing", "Keyboard and mouse",
            "Controls whether wheel input follows keyboard focus or the pointer location in supported applications.",
            0x201C, 0x201D, DesktopParameterStyle.Reference, 0, 2,
            Options: [new(0, "Focused window"), new(1, "Hybrid"), new(2, "Window beneath pointer")]),
        new("double-click-time", "Double-click interval", "Keyboard and mouse",
            "Maximum time between clicks that form a Windows double-click.",
            0, 0x20, DesktopParameterStyle.DoubleClickUi, 100, 5000, "ms"),
        new("double-click-width", "Double-click region width", "Keyboard and mouse",
            "Horizontal tolerance in the system double-click region.",
            0, 0x1D, DesktopParameterStyle.MetricUi, 1, 100, "px", Metric: 36),
        new("double-click-height", "Double-click region height", "Keyboard and mouse",
            "Vertical tolerance in the system double-click region.",
            0, 0x1E, DesktopParameterStyle.MetricUi, 1, 100, "px", Metric: 37),
        new("drag-width", "Drag start region width", "Keyboard and mouse",
            "Horizontal tolerance before a native mouse drag is detected.",
            0, 0x4C, DesktopParameterStyle.MetricUi, 1, 100, "px", Metric: 68),
        new("drag-height", "Drag start region height", "Keyboard and mouse",
            "Vertical tolerance before a native mouse drag is detected.",
            0, 0x4D, DesktopParameterStyle.MetricUi, 1, 100, "px", Metric: 69),
        Flag("mouse-clicklock", "Mouse ClickLock", "Accessibility",
            "Temporarily holds the primary button for dragging after it has been pressed for the configured delay.",
            0x101E, 0x101F, DesktopParameterStyle.Value),
        new("mouse-clicklock-delay", "ClickLock activation delay", "Accessibility",
            "Sets how long the primary button is held before ClickLock engages.",
            0x2008, 0x2009, DesktopParameterStyle.Reference, 200, 5000, "ms"),
        new("caret-width", "Text caret width", "Accessibility",
            "Adjusts the text caret width for native text edit controls.",
            0x2006, 0x2007, DesktopParameterStyle.Value, 1, 20, "px"),
        new("caret-flash-timeout", "Text caret flashing duration", "Accessibility",
            "Controls how long a text caret flashes before stopping. Zero means it continues flashing.",
            0x2022, 0x2023, DesktopParameterStyle.Reference, 0, 120000, "ms"),
        new("notification-duration", "Notification display duration", "Accessibility",
            "Controls how long supported notifications remain visible. Longer times can aid readability.",
            0x2016, 0x2017, DesktopParameterStyle.Value, 5, 300, "seconds"),
        new("focus-border-width", "Focus rectangle edge width", "Accessibility",
            "Changes the thickness of the left/right edges drawn by native focus rectangles.",
            0x200E, 0x200F, DesktopParameterStyle.Value, 1, 20, "px"),
        new("focus-border-height", "Focus rectangle edge height", "Accessibility",
            "Changes the thickness of the top/bottom edges drawn by native focus rectangles.",
            0x2010, 0x2011, DesktopParameterStyle.Value, 1, 20, "px"),
        Flag("overlapped-content", "Reduce background effects for clarity", "Accessibility",
            "Requests reduced background images or transparency effects from applications that respect this accessibility preference.",
            0x1040, 0x1041, DesktopParameterStyle.Value),
        Flag("show-sounds", "Visual alternatives to sound", "Accessibility",
            "Requests visual alternatives from applications that support the Windows ShowSounds accessibility preference.",
            0x38, 0x39, DesktopParameterStyle.Ui)
    ];

    public DesktopParameter Parameter => parameter;
    public string Id => "desktop-native-" + parameter.Id;

    public SettingEntry Entry => new(this, parameter.Name, parameter.Category, parameter.Description,
        System.IO.Path.Combine("desktop-native", Id), Source, "Safe",
        "Controls a documented Windows user preference. Gaming performance effects are unverified.");

    public static IEnumerable<SettingEntry> Entries() => Definitions.Select(definition => new NativeDesktopSetting(definition).Entry);

    public string Describe(string value)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) return value;
        return parameter.Options?.FirstOrDefault(option => option.Value == parsed)?.Label ??
            (parameter.Unit.Length == 0 ? value : value + " " + parameter.Unit);
    }

    public int Minimum => parameter.Id switch
    {
        "horizontal-icon-spacing" => Math.Max(parameter.Minimum, GetSystemMetrics(11)),
        "vertical-icon-spacing" => Math.Max(parameter.Minimum, GetSystemMetrics(12)),
        _ => parameter.Minimum
    };

    public bool Valid(int value) => value >= Minimum && value <= parameter.Maximum &&
        (parameter.Options is null || parameter.Options.Any(option => option.Value == value));

    public string Read() => ReadValue().ToString(CultureInfo.InvariantCulture);
    private int ReadValue()
    {
        int value;
        switch (parameter.Style)
        {
            case DesktopParameterStyle.Animation:
                var animation = new AnimationInfo { Size = (uint)Marshal.SizeOf<AnimationInfo>() };
                Check(AccessAnimation(parameter.GetAction, animation.Size, ref animation, 0));
                value = animation.Minimize;
                break;
            case DesktopParameterStyle.MetricUi:
                value = GetSystemMetrics(parameter.Metric);
                break;
            case DesktopParameterStyle.DoubleClickUi:
                value = checked((int)GetDoubleClickTime());
                break;
            default:
                Check(Get(parameter.GetAction, 0, out value, 0));
                break;
        }
        return parameter.Boolean ? (value == 0 ? 0 : 1) : value;
    }

    public void WriteExpected(string expected, string value) => Update(expected, value);
    public void Write(string value) => Update(null, value);

    private void Update(string? expected, string value)
    {
        int desired = int.Parse(value, CultureInfo.InvariantCulture);
        if (!Valid(desired)) throw new ArgumentOutOfRangeException(nameof(value));
        int original = ReadValue();
        if (expected is not null && original.ToString(CultureInfo.InvariantCulture) != expected)
            throw new InvalidOperationException("The Windows preference changed outside munii.");
        if (desired == original) return;
        try
        {
            WriteNative(desired);
            if (ReadValue() != desired)
                throw new InvalidOperationException("Windows normalized or rejected this preference.");
        }
        catch
        {
            if (ReadValue() != original)
            {
                WriteNative(original);
                if (ReadValue() != original)
                    throw new InvalidOperationException("Preference restoration failed; recovery data retained.");
            }
            throw;
        }
    }

    private void WriteNative(int desired)
    {
        switch (parameter.Style)
        {
            case DesktopParameterStyle.Value:
                Check(Set(parameter.SetAction, 0, new IntPtr(desired), 3));
                break;
            case DesktopParameterStyle.Reference:
                Check(SetReference(parameter.SetAction, 0, ref desired, 3));
                break;
            case DesktopParameterStyle.Animation:
                var animation = new AnimationInfo { Size = (uint)Marshal.SizeOf<AnimationInfo>(), Minimize = desired };
                Check(AccessAnimation(parameter.SetAction, animation.Size, ref animation, 3));
                break;
            default:
                Check(Set(parameter.SetAction, checked((uint)desired), IntPtr.Zero, 3));
                break;
        }
    }

    private static void Check(bool success)
    {
        if (!success) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AnimationInfo { public uint Size; public int Minimize; }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Get(uint action, uint parameter, out int value, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Set(uint action, uint parameter, IntPtr value, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetReference(uint action, uint parameter, ref int value, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool AccessAnimation(uint action, uint parameter, ref AnimationInfo data, uint flags);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
}
