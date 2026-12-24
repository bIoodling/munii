using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Munii;

internal sealed record NvidiaOption(string Value, string Label)
{
    public override string ToString() => Label;
}

internal sealed record NvidiaDefinition(string Id, uint NativeId, string Name, string Description, NvidiaOption[] Options);

internal sealed class NvidiaSetting(NvidiaDefinition definition) : ICompareSetting
{
    public const string Default = "Driver default";
    private static NvidiaOption Option(uint value, string label) => new(value.ToString(CultureInfo.InvariantCulture), label);
    private static NvidiaOption[] Toggle() => [Option(0, "Off"), Option(1, "On")];

    // IDs and DWORD values are from the public NVIDIA NVAPI Driver Settings SDK.
    public static IReadOnlyList<NvidiaDefinition> Definitions { get; } =
    [
        new("power", 0x1057EB71, "Power management preference", "Selects a supported driver power-state policy. Maximum performance can increase consumption and heat.",
            [Option(0, "Adaptive"), Option(1, "Prefer maximum performance"), Option(2, "Driver controlled"), Option(5, "Optimal power")]),
        new("vsync", 0x00A879CF, "Vertical synchronization", "Controls driver VSync behavior where supported by the graphics API.",
            [Option(0x60925292, "Application controlled"), Option(0x08416747, "Force off"), Option(0x47814940, "Force on")]),
        new("fps", 0x10835002, "Maximum frame rate", "Requests a maximum frame rate from the driver in supported applications.",
            [Option(0, "Off"), Option(30, "30 FPS"), Option(60, "60 FPS"), Option(90, "90 FPS"), Option(120, "120 FPS"),
             Option(144, "144 FPS"), Option(165, "165 FPS"), Option(240, "240 FPS"), Option(360, "360 FPS")]),
        new("texture-quality", 0x00CE2691, "Texture filtering quality", "Changes driver texture filtering quality and performance policy.",
            [Option(0xfffffff6, "High quality"), Option(0, "Quality"), Option(10, "Performance"), Option(20, "High performance")]),
        new("fxaa", 0x1074C972, "Fast approximate anti-aliasing", "Enables driver FXAA in compatible applications.", Toggle()),
        new("shader-cache", 0x00198FFF, "Shader disk cache", "Allows the driver to store compiled shaders for later use.", Toggle()),
        new("threading", 0x20C1221E, "OpenGL threaded optimization", "Controls threading in the OpenGL driver.",
            [Option(0, "Auto"), Option(1, "On"), Option(2, "Off")]),
        new("triple-buffer", 0x20FDD1F9, "OpenGL triple buffering", "Changes OpenGL buffering where supported, potentially affecting memory and latency.", Toggle()),
        new("anisotropic-mode", 0x10D2BB16, "Anisotropic filtering mode", "Chooses application control or a driver-specified anisotropic filtering level.",
            [Option(0, "Application controlled"), Option(1, "Driver specified")]),
        new("anisotropic-level", 0x101E61A9, "Anisotropic filtering level", "Specifies a filter level for compatible API and driver-controlled filtering.",
            [Option(1, "1×"), Option(2, "2×"), Option(4, "4×"), Option(8, "8×"), Option(16, "16×")]),
        new("anisotropic-optimization", 0x00E73211, "Anisotropic sample optimization", "Allows filtering sample optimization, with a potential image-quality tradeoff.", Toggle()),
        new("trilinear-optimization", 0x002ECAF2, "Trilinear optimization", "Allows driver trilinear filtering optimization where supported.", Toggle()),
        new("negative-lod", 0x0019BB68, "Negative texture LOD bias policy", "Controls whether negative texture level-of-detail bias is disallowed.",
            [Option(0, "Allow"), Option(1, "Clamp")]),
        new("aa-gamma", 0x107D639D, "Anti-aliasing gamma correction", "Applies gamma-aware anti-aliasing processing on supported rendering paths.",
            [Option(0, "Off"), Option(2, "On")]),
        new("antialiasing-mode", 0x107EFC5B, "Anti-aliasing control", "Changes whether compatible driver AA is application controlled, enhanced or overridden.",
            [Option(0, "Application controlled"), Option(1, "Override"), Option(2, "Enhance")]),
        new("refresh", 0x0064B541, "Preferred refresh rate", "Controls the driver's refresh-rate preference for compatible games; desktop modes are unchanged.",
            [Option(0, "Application controlled"), Option(1, "Highest available")]),
        new("render-queue", 0x007BA09E, "Legacy pre-rendered frame limit", "Changes the render queue limit on rendering APIs that respect this legacy driver setting.",
            [Option(0, "Application controlled"), Option(1, "1 frame"), Option(2, "2 frames"), Option(3, "3 frames")])
    ];

    public NvidiaDefinition Definition => definition;
    public string Id => "nvidia-drs-" + definition.Id;
    public SettingEntry Entry => new(this, definition.Name, "NVIDIA GPU", definition.Description,
        Path.Combine("gpu-recovery", Id), "https://docs.nvidia.com/nvapi/group__drsapi.html",
        "Advanced", "Controls the installed NVIDIA driver profile. Application overrides may take priority.");

    public string Read()
    {
        using var session = new NvidiaDrs();
        return session.Read(definition.NativeId, out _);
    }

    public void Write(string value)
    {
        using var session = new NvidiaDrs();
        Write(session, value);
    }

    public void WriteExpected(string expected, string value)
    {
        using var session = new NvidiaDrs();
        if (session.Read(definition.NativeId, out _) != expected)
            throw new InvalidOperationException("The driver setting changed externally. Refresh first.");
        Write(session, value);
    }

    private void Write(NvidiaDrs session, string value)
    {
        if (value == Default) session.Restore(definition.NativeId);
        else
        {
            if (!definition.Options.Any(option => option.Value == value))
                throw new InvalidOperationException("Unrecognised driver setting value.");
            session.Write(definition.NativeId, uint.Parse(value, CultureInfo.InvariantCulture));
        }
        if (session.Read(definition.NativeId, out _) != value)
            throw new InvalidOperationException("The driver did not accept the requested profile value. No settings were saved.");
        session.Save();
    }

    public static IReadOnlyList<(NvidiaSetting Setting, string Value)> Available()
    {
        var result = new List<(NvidiaSetting, string)>();
        using var session = new NvidiaDrs();
        foreach (var item in Definitions)
        {
            try
            {
                string value = session.Read(item.NativeId, out bool present);
                if (present && (value == Default || item.Options.Any(option => option.Value == value)))
                    result.Add((new NvidiaSetting(item), value));
            }
            catch (InvalidOperationException) { }
        }
        return result;
    }

    public static IEnumerable<SettingEntry> Saved() => Definitions.Select(item => new NvidiaSetting(item).Entry)
        .Where(entry => File.Exists(Path.Combine(SettingCatalog.Root, entry.JournalFolder, "pending.json")));
}

// The fixed-layout DWORD subset of NVDRS_SETTING_V1. The omitted Unicode and
// binary union fields reserve their native offsets; callers never access them.
internal sealed class NvidiaDrs : IDisposable
{
    private const int SettingSize = 12320;
    [StructLayout(LayoutKind.Explicit, Size = SettingSize, Pack = 4)]
    private struct DriverSetting
    {
        [FieldOffset(0)] public uint Version;
        [FieldOffset(4100)] public uint Id;
        [FieldOffset(4104)] public uint Type;
        [FieldOffset(4108)] public uint Location;
        [FieldOffset(4112)] public uint CurrentPredefined;
        [FieldOffset(8220)] public uint CurrentValue;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Query(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NoArgs();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Create(out IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SessionCall(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ProfileCall(IntPtr session, out IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ReadCall(IntPtr session, IntPtr profile, uint id, ref DriverSetting setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int WriteCall(IntPtr session, IntPtr profile, ref DriverSetting setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int RestoreCall(IntPtr session, IntPtr profile, uint id);

    private IntPtr library, session, profile;
    private Query? query;
    private bool initialized;

    public NvidiaDrs()
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new NotSupportedException("NVIDIA profile controls require a supported x64 driver.");
        try
        {
            string path = Path.Combine(Environment.SystemDirectory, "nvapi64.dll");
            if (!File.Exists(path)) throw new NotSupportedException("NVIDIA profile API is unavailable.");
            library = NativeLibrary.Load(path);
            query = Marshal.GetDelegateForFunctionPointer<Query>(NativeLibrary.GetExport(library, "nvapi_QueryInterface"));
            Check(Function<NoArgs>(0x0150e828)());
            initialized = true;
            Check(Function<Create>(0x0694d52e)(out session));
            Check(Function<SessionCall>(0x375dbd6b)(session));
            // Base profile has a stable identity across driver sessions. The
            // currently selected named profile can change outside munii.
            Check(Function<ProfileCall>(0xda8466a0)(session, out profile));
        }
        catch { Dispose(); throw; }
    }

    private T Function<T>(uint id) where T : Delegate
    {
        IntPtr pointer = query?.Invoke(id) ?? IntPtr.Zero;
        if (pointer == IntPtr.Zero) throw new NotSupportedException("The NVIDIA driver does not expose this function.");
        return Marshal.GetDelegateForFunctionPointer<T>(pointer);
    }

    private static void Check(int status)
    {
        if (status != 0)
            throw new InvalidOperationException(status == -175 ? "NVIDIA denied profile access." : $"NVIDIA profile API returned status {status}.");
    }

    private static DriverSetting NewSetting(uint id) => new() { Version = SettingSize | (1u << 16), Id = id };

    public string Read(uint id, out bool present)
    {
        var setting = NewSetting(id);
        int status = Function<ReadCall>(0x73bf8338)(session, profile, id, ref setting);
        if (status == -160) { present = false; return NvidiaSetting.Default; }
        Check(status);
        if (setting.Type != 0) throw new InvalidOperationException("The driver does not expose this setting as a DWORD.");
        present = true;
        return setting.Location != 0 || setting.CurrentPredefined != 0 ?
            NvidiaSetting.Default : setting.CurrentValue.ToString(CultureInfo.InvariantCulture);
    }

    public void Write(uint id, uint value)
    {
        _ = Read(id, out bool present);
        if (!present) throw new InvalidOperationException("The target is unavailable in the installed NVIDIA driver.");
        var setting = NewSetting(id);
        setting.CurrentValue = value;
        Check(Function<WriteCall>(0x577dd202)(session, profile, ref setting));
    }

    public void Restore(uint id) => Check(Function<RestoreCall>(0x53f0381e)(session, profile, id));
    public void Save() => Check(Function<SessionCall>(0xfcbc7e14)(session));

    public void Dispose()
    {
        if (library == IntPtr.Zero) return;
        try
        {
            if (session != IntPtr.Zero) _ = Function<SessionCall>(0xdad9cff8)(session);
        }
        catch (NotSupportedException) { }
        finally
        {
            if (initialized)
            {
                try { _ = Function<NoArgs>(0xd22bdd7e)(); }
                catch (NotSupportedException) { }
            }
            NativeLibrary.Free(library);
            library = session = profile = IntPtr.Zero;
            initialized = false;
            query = null;
        }
    }
}
