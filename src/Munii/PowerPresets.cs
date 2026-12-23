using System;
using System.Collections.Generic;
using System.Linq;

namespace Munii;

internal sealed record PowerPreset(string Name, Plan Plan, string Explanation)
{
    public override string ToString() => Name;
}

internal static class PowerPresets
{
    internal const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
    internal const string Saver = "a1841308-3541-4fab-bc81-f71556f20b4a";
    internal const string Performance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    public static IReadOnlyList<PowerPreset> Build(IReadOnlyList<Plan> installed, HardwareInventory.PowerStatus? state)
    {
        var presets = new List<PowerPreset>();
        Add(Balanced, "Balanced", "Uses the installed Windows balanced plan to balance performance and energy use.");
        Add(Saver, "Battery saver plan", "Uses the installed Windows power saver plan. Performance may be reduced.");
        if (state is { AcLine: 1 })
            Add(Performance, "Performance", "Uses the installed Windows high performance plan. May increase heat and energy use.");
        return presets;

        void Add(string id, string name, string explanation)
        {
            var plan = installed.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
            if (plan is not null) presets.Add(new(name, plan, explanation));
        }
    }
}
