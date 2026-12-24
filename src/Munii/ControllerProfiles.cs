using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Munii;

internal sealed record CurvePoint(double X, double Y);

internal sealed class StickProfile
{
    public double Inner { get; set; } = .12;
    public double Outer { get; set; } = 1;
    public double Anti { get; set; }
    public double SensitivityX { get; set; } = 1;
    public double SensitivityY { get; set; } = 1;
    public bool Axial { get; set; }
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }
    public CurvePoint[] Points { get; set; } = Preset("Linear");

    public static readonly string[] Presets = ["Default", "Linear", "Precision", "Smooth", "Instant", "Aggressive", "Delayed", "Acceleration", "Dynamic", "Custom"];

    public static CurvePoint[] Preset(string name)
    {
        double[] y = name switch
        {
            "Precision" => [0, .09, .27, .57, 1],
            "Smooth" => [0, .15625, .5, .84375, 1],
            "Instant" => [0, .75, .96, 1, 1],
            "Aggressive" => [0, .44, .73, .90, 1],
            "Delayed" => [0, .04, .18, .42, 1],
            "Acceleration" => [0, .0625, .25, .5625, 1],
            "Dynamic" => [0, .17, .30, .84, 1],
            _ => [0, .25, .5, .75, 1]
        };
        return y.Select((v, i) => new CurvePoint(i / 4d, v)).ToArray();
    }

    private static bool Range(double v, double min, double max) =>
        double.IsFinite(v) && v >= min && v <= max;

    public void Validate()
    {
        if (!Range(Inner, 0, .95) || !Range(Outer, Inner + .01, 1) ||
            !Range(Anti, 0, .95) || !Range(SensitivityX, .1, 3) || !Range(SensitivityY, .1, 3))
            throw new InvalidDataException("Invalid stick range.");
        if (Points is null || Points.Length != 5 || Points.Any(p => p is null || !Range(p.X, 0, 1) || !Range(p.Y, 0, 1)) ||
            Points[0] != new CurvePoint(0, 0) || Points[^1] != new CurvePoint(1, 1))
            throw new InvalidDataException("Invalid curve endpoints.");
        for (int i = 1; i < Points.Length; i++)
            if (Points[i].X - Points[i - 1].X < .009999 || Points[i].Y < Points[i - 1].Y)
                throw new InvalidDataException("Curve points must increase monotonically.");
    }

    public double Evaluate(double position)
    {
        position = Math.Clamp(position, 0, 1);
        for (int i = 1; i < Points.Length; i++)
        {
            if (position > Points[i].X) continue;
            var a = Points[i - 1];
            var b = Points[i];
            return a.Y + (b.Y - a.Y) * (position - a.X) / (b.X - a.X);
        }
        return 1;
    }

    public (double X, double Y) Transform(short x, short y)
    {
        double nx = x / (x < 0 ? 32768d : 32767d);
        double ny = y / (y < 0 ? 32768d : 32767d);
        double Scale(double value)
        {
            double magnitude = Math.Abs(value);
            if (magnitude <= Inner) return 0;
            double normalized = Math.Clamp((magnitude - Inner) / (Outer - Inner), 0, 1);
            return Math.Sign(value) * (Anti + (1 - Anti) * Evaluate(normalized));
        }
        if (Axial)
        {
            nx = Scale(nx);
            ny = Scale(ny);
        }
        else
        {
            double length = Math.Sqrt(nx * nx + ny * ny);
            double magnitude = Scale(length);
            if (length > 0) { nx = nx / length * magnitude; ny = ny / length * magnitude; }
        }
        nx *= SensitivityX * (InvertX ? -1 : 1);
        ny *= SensitivityY * (InvertY ? -1 : 1);
        if (!Axial)
        {
            double length = Math.Sqrt(nx * nx + ny * ny);
            if (length > 1) { nx /= length; ny /= length; }
        }
        return (Math.Clamp(nx, -1, 1), Math.Clamp(ny, -1, 1));
    }
}

internal sealed class TriggerProfile
{
    public double Inner { get; set; } = .02;
    public double Outer { get; set; } = 1;
    public double Sensitivity { get; set; } = 1;
    public double Activation { get; set; } = .5;
    public void Validate()
    {
        if (!double.IsFinite(Inner) || !double.IsFinite(Outer) || !double.IsFinite(Sensitivity) || !double.IsFinite(Activation) ||
            Inner < 0 || Inner > .95 || Outer < Inner + .01 || Outer > 1 ||
            Sensitivity < .1 || Sensitivity > 3 || Activation < 0 || Activation > 1)
            throw new InvalidDataException("Invalid trigger range.");
    }
    public double Transform(byte value) =>
        Math.Clamp((value / 255d - Inner) / (Outer - Inner) * Sensitivity, 0, 1);
}

internal enum DesktopApp { Notepad, Paint, Calculator }
internal enum DesktopStickMode { Disabled, ArrowKeys, Wasd }
internal enum DesktopKey
{
    Disabled = 0, Backspace = 8, Tab = 9, Enter = 13, Escape = 27, Space = 32,
    PageUp = 33, PageDown = 34, End = 35, Home = 36, Left = 37, Up = 38, Right = 39, Down = 40,
    A = 65, B = 66, C = 67, D = 68, E = 69, F = 70, G = 71, H = 72, I = 73, J = 74, K = 75,
    L = 76, M = 77, N = 78, O = 79, P = 80, Q = 81, R = 82, S = 83, T = 84, U = 85, V = 86,
    W = 87, X = 88, Y = 89, Z = 90
}

internal sealed class ControllerProfile
{
    public string Name { get; set; } = "Default";
    public StickProfile Left { get; set; } = new();
    public StickProfile Right { get; set; } = new();
    public TriggerProfile LeftTrigger { get; set; } = new();
    public TriggerProfile RightTrigger { get; set; } = new();
    public double VibrationLow { get; set; } = .35;
    public double VibrationHigh { get; set; } = .35;
    public Dictionary<ControllerMonitor.Buttons, ControllerMonitor.Buttons> Mapping { get; set; } = new();

    public DesktopApp DesktopTarget { get; set; } = DesktopApp.Notepad;
    public Dictionary<ControllerMonitor.Buttons, DesktopKey> DesktopBindings { get; set; } = new();
    public DesktopStickMode DesktopLeftStick { get; set; }
    public DesktopStickMode DesktopRightStick { get; set; }
    public DesktopKey DesktopLeftTrigger { get; set; }
    public DesktopKey DesktopRightTrigger { get; set; }
    public double DesktopStickThreshold { get; set; } = .55;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 60 ||
            Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Name.EndsWith('.') ||
            Name != Name.Trim() || Name is "." or "..")
            throw new InvalidDataException("Profile name must be a valid file name, up to 60 characters.");
        if (Left is null || Right is null || LeftTrigger is null || RightTrigger is null || Mapping is null)
            throw new InvalidDataException("Missing profile controls.");
        Left.Validate();
        Right.Validate();
        LeftTrigger.Validate();
        RightTrigger.Validate();
        if (!double.IsFinite(VibrationLow) || VibrationLow < 0 || VibrationLow > 1 ||
            !double.IsFinite(VibrationHigh) || VibrationHigh < 0 || VibrationHigh > 1)
            throw new InvalidDataException("Invalid vibration intensity.");
        if (Mapping.Any(pair => !Enum.IsDefined(pair.Key) ||
            (pair.Value != 0 && !Enum.IsDefined(pair.Value))))
            throw new InvalidDataException("Invalid button mapping.");
        if (!Enum.IsDefined(DesktopTarget) || !Enum.IsDefined(DesktopLeftStick) ||
            !Enum.IsDefined(DesktopRightStick) || !Enum.IsDefined(DesktopLeftTrigger) ||
            !Enum.IsDefined(DesktopRightTrigger) || !double.IsFinite(DesktopStickThreshold) ||
            DesktopStickThreshold < .15 || DesktopStickThreshold > 1 ||
            DesktopBindings is null || DesktopBindings.Any(p => !Enum.IsDefined(p.Key) || !Enum.IsDefined(p.Value)))
            throw new InvalidDataException("Invalid desktop keyboard bindings.");
    }

    public bool HasDesktopBindings => DesktopBindings.Values.Any(k => k != DesktopKey.Disabled) ||
        DesktopLeftStick != DesktopStickMode.Disabled || DesktopRightStick != DesktopStickMode.Disabled ||
        DesktopLeftTrigger != DesktopKey.Disabled || DesktopRightTrigger != DesktopKey.Disabled;

    public ControllerMonitor.Buttons Remap(ControllerMonitor.Buttons pressed)
    {
        ControllerMonitor.Buttons output = 0;
        foreach (var button in Enum.GetValues<ControllerMonitor.Buttons>())
            if ((pressed & button) != 0)
                output |= Mapping.TryGetValue(button, out var value) ? value : button;
        return output;
    }
}

internal static class ControllerProfiles
{
    private static readonly string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "munii", "controller-profiles");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public static IReadOnlyList<string> Names() =>
        Directory.Exists(DirectoryPath)
            ? Directory.EnumerateFiles(DirectoryPath, "*.json").Select(p => Path.GetFileNameWithoutExtension(p)).Order().ToArray()
            : Array.Empty<string>();

    public static ControllerProfile Read(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length > 128 * 1024) throw new InvalidDataException("Controller profile is too large.");
        var profile = JsonSerializer.Deserialize<ControllerProfile>(input, Options)
            ?? throw new InvalidDataException("Invalid controller profile.");
        profile.Validate();
        return profile;
    }

    public static ControllerProfile Load(string name)
    {
        if (!Names().Contains(name, StringComparer.OrdinalIgnoreCase)) throw new FileNotFoundException("Unknown profile.", name);
        return Read(Path.Combine(DirectoryPath, name + ".json"));
    }

    public static void Write(ControllerProfile profile, string path)
    {
        profile.Validate();
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, profile, Options);
                output.Flush(true);
            }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static void Save(ControllerProfile profile)
    {
        Directory.CreateDirectory(DirectoryPath);
        Write(profile, Path.Combine(DirectoryPath, profile.Name + ".json"));
    }
}
