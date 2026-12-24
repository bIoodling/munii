using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace Munii;

internal sealed record PowerPolicyDefinition(string Id, string Name, string Category, string Description,
    Guid Subgroup, Guid Setting, uint Min, uint Max, string Unit, string Source, string? Paired = null, bool IsMinimum = false);

internal sealed class PowerPolicy(Guid plan, PowerPolicyDefinition definition, bool battery) : ISetting
{
    private static readonly Guid Processor = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid Video = new("7516b95f-f776-4464-8c53-06167f40cc99");
    private static readonly Guid Sleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    private static readonly Guid Disk = new("0012ee47-9041-4b5d-9b77-535fba8b1442");
    private static readonly Guid Pcie = new("501a4d13-42af-4429-9fd1-a8218c268e20");

    private static readonly IReadOnlyList<PowerPolicyDefinition> BuiltIn =
    [
        new("cpu-min", "Minimum processor state", "CPU", "Minimum processor performance request. Higher values may increase idle power and heat.", Processor, new("893dee8e-2bef-41e0-89c6-b55d0929964c"), 0, 100, "%", "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-minperformance", "cpu-max", true),
        new("cpu-max", "Maximum processor state", "CPU", "Maximum processor performance request. Lower values may reduce available performance.", Processor, new("bc5038f7-23e0-4960-96da-33abaf5935ec"), 0, 100, "%", "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-maxperformance", "cpu-min"),
        new("cpu-epp", "Processor energy preference", "CPU", "Biases compatible autonomous performance controls toward performance at zero and efficiency at 100.", Processor, new("36687f9e-e3a5-4dbf-b1dc-15eb381c6863"), 0, 100, "%", "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfenergypreference"),
        new("cpu-park-min", "Minimum unparked processors", "CPU", "Lower bound on the percentage of logical processors available to run work.", Processor, new("0cc5b647-c1df-4637-891a-dec35c318583"), 0, 100, "%", "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-core-parking-cpmincores", "cpu-park-max", true),
        new("cpu-park-max", "Maximum unparked processors", "CPU", "Upper bound on the percentage of logical processors available to run work.", Processor, new("ea062031-0e34-4ff1-9b6d-eb1059334028"), 1, 100, "%", "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-core-parking-cpmaxcores", "cpu-park-min"),
        new("cpu-boost", "Processor boost policy", "CPU", "0 disables boost, 1 enables boost and 2 requests aggressive boost on compatible hardware.", Processor, new("be337238-0d82-4146-a960-4f3749d470c7"), 0, 2, "index", "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfboostmode"),
        new("display-idle", "Display idle timeout", "Power", "Time until Windows powers off an idle display. Zero disables the timeout.", Video, new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e"), 0, 86400, "seconds", "https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/display--sleep--and-hibernate-idle-timers"),
        new("sleep-idle", "Sleep idle timeout", "Power", "Time until automatic sleep. Zero disables the idle timeout.", Sleep, new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da"), 0, 86400, "seconds", "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/sleep-settings-sleep-idle-timeout"),
        new("disk-idle", "Disk idle timeout", "Storage", "Time until supported idle disks power down. Zero disables the timeout.", Disk, new("6738e2c4-e8a5-4a42-b16a-e040e769756e"), 0, 86400, "seconds", "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/disk-settings-disk-idle-timeout"),
        new("pcie-aspm", "PCI Express link power saving", "Power", "0 disables link power saving, 1 requests moderate savings, 2 requests maximum savings if supported.", Pcie, new("ee12f906-d277-404b-b6da-e5fa1a576df5"), 0, 2, "index", "https://learn.microsoft.com/en-us/windows-hardware/design/component-guidelines/power-management-for-storage-hardware-devices-nvme")
    ];

    private static readonly Lazy<IReadOnlyList<PowerPolicyDefinition>> Catalog = new(() =>
        BuiltIn.Concat(ExtendedPowerPolicies.Discover()).DistinctBy(item => item.Setting).ToArray());

    public static IReadOnlyList<PowerPolicyDefinition> Definitions => Catalog.Value;

    public PowerPolicyDefinition Definition => definition;
    public string Id => $"{definition.Id}-{plan:D}-{(battery ? "dc" : "ac")}";
    public string Read() => ReadValue(definition).ToString(CultureInfo.InvariantCulture);

    private uint ReadValue(PowerPolicyDefinition item)
    {
        var subgroup = item.Subgroup;
        var setting = item.Setting;
        var scheme = plan;
        uint value;
        Check(battery ? PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out value)
            : PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out value));
        return value;
    }

    public void Validate(string value)
    {
        uint requested = uint.Parse(value, CultureInfo.InvariantCulture);
        if (requested < definition.Min || requested > definition.Max)
            throw new ArgumentOutOfRangeException(nameof(value), $"Enter {definition.Min}–{definition.Max} {definition.Unit}");
        if (definition.Id.StartsWith("power-", StringComparison.Ordinal))
            ValidateInstalledRange(requested);
        ValidatePair(requested);
    }

    private void ValidateInstalledRange(uint requested)
    {
        var group = definition.Subgroup;
        var key = definition.Setting;
        var supported = new HashSet<uint>();
        for (uint index = 0; index < 256; index++)
        {
            var bytes = new byte[sizeof(uint)];
            uint size = (uint)bytes.Length;
            if (PowerReadPossibleValue(IntPtr.Zero, ref group, ref key, out uint kind, index, bytes, ref size) != 0) break;
            if (kind != 4 || size != sizeof(uint)) break;
            supported.Add(BitConverter.ToUInt32(bytes));
        }
        if (supported.Count > 0)
        {
            if (!supported.Contains(requested)) throw new InvalidOperationException("Value is not present in the installed policy's supported choices.");
            return;
        }
        if (PowerReadValueMin(IntPtr.Zero, ref group, ref key, out uint min) != 0 ||
            PowerReadValueMax(IntPtr.Zero, ref group, ref key, out uint max) != 0)
            throw new InvalidOperationException("Windows did not report a supported range for this policy.");
        if (requested < min || requested > max)
            throw new InvalidOperationException($"Installed policy range is {min}–{max}.");
        if (PowerReadValueIncrement(IntPtr.Zero, ref group, ref key, out uint increment) == 0 &&
            increment != 0 && (requested - min) % increment != 0)
            throw new InvalidOperationException($"Value must use increments of {increment} from {min}.");
    }

    private void ValidatePair(uint value)
    {
        if (definition.Paired is null) return;
        var partner = Definitions.Single(d => d.Id == definition.Paired);
        uint other = ReadValue(partner);
        if (definition.IsMinimum ? value > other : value < other)
            throw new InvalidOperationException("Minimum must not exceed the corresponding maximum.");
    }

    public void Write(string value)
    {
        uint requested = uint.Parse(value, CultureInfo.InvariantCulture);
        // Restoration can require a preexisting driver-defined value outside the UI range.
        ValidatePair(requested);
        var subgroup = definition.Subgroup;
        var setting = definition.Setting;
        var scheme = plan;
        Check(battery ? PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, requested)
            : PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, requested));
        if (new PowerPlan().Read() == plan.ToString("D"))
            Check(PowerSetActiveScheme(IntPtr.Zero, ref scheme));
    }

    private static void Check(uint result)
    {
        if (result != 0) throw new Win32Exception((int)result);
    }

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadPossibleValue(IntPtr root, ref Guid group, ref Guid setting, out uint kind, uint index, [Out] byte[] buffer, ref uint size);
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadValueMin(IntPtr root, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadValueMax(IntPtr root, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadValueIncrement(IntPtr root, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadACValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid plan);
}
