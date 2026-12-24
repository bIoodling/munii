using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace Munii;

internal sealed class MouseAccelerationSetting : ICompareSetting
{
    public string Id => "mouse-native-acceleration";
    public SettingEntry Entry => new(this, "Desktop mouse acceleration", "Keyboard and mouse",
        "Changes the Windows pointer acceleration preference while preserving both existing mouse thresholds. Raw-input applications can ignore it.",
        System.IO.Path.Combine("desktop-native", Id), "https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow",
        "Safe", "Adjusts the documented native mouse acceleration parameter.");

    private static int[] Decode(string value)
    {
        var parts = value.Split(',');
        if (parts.Length != 3) throw new ArgumentException("Invalid mouse acceleration state.");
        var values = parts.Select(part => int.Parse(part, CultureInfo.InvariantCulture)).ToArray();
        if (values[0] < 0 || values[1] < 0 || values[2] is < 0 or > 2)
            throw new ArgumentException("The mouse acceleration state is outside the supported range.");
        return values;
    }

    public static int Acceleration(string value) => Decode(value)[2];

    public static string WithAcceleration(string value, int acceleration)
    {
        if (acceleration is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(acceleration));
        var data = Decode(value);
        data[2] = acceleration;
        return Encode(data);
    }

    public static string Describe(string value)
    {
        var state = Decode(value);
        return (state[2] == 0 ? "Off" : $"Acceleration level {state[2]}") +
            $" · existing thresholds {state[0]} and {state[1]}";
    }

    private static string Encode(int[] values) => string.Join(",", values.Select(v => v.ToString(CultureInfo.InvariantCulture)));

    public string Read()
    {
        var values = new int[3];
        Check(Parameters(3, 0, values, 0));
        return Encode(values);
    }

    public void WriteExpected(string expected, string value) => Update(expected, value);
    public void Write(string value) => Update(null, value);

    private void Update(string? expected, string value)
    {
        int[] desired = Decode(value);
        string original = Read();
        if (expected is not null && original != expected)
            throw new InvalidOperationException("The mouse acceleration preference changed outside munii.");
        if (original == value) return;
        try
        {
            Check(Parameters(4, 0, desired, 3));
            if (Read() != value)
                throw new InvalidOperationException("The pointer settings were normalized by Windows.");
        }
        catch
        {
            if (Read() != original)
            {
                Check(Parameters(4, 0, Decode(original), 3));
                if (Read() != original) throw new InvalidOperationException("Original mouse settings could not be restored.");
            }
            throw;
        }
    }

    private static void Check(bool success)
    {
        if (!success) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Parameters(uint action, uint parameter, [In, Out] int[] values, uint flags);
}
