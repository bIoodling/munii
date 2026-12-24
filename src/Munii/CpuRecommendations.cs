using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Munii;

internal enum CpuGoal { Balanced, Responsive, Efficient, ReducePeakBoost }
internal sealed record CpuSuggestedChange(PendingChange Change, string Explanation);
internal sealed record CpuRecommendation(Guid Plan, bool Battery, CpuGoal Goal,
    IReadOnlyList<CpuSuggestedChange> Changes, IReadOnlyList<string> Notes);

internal static class CpuRecommendations
{
    public static IReadOnlyList<CpuGoal> Goals(CpuPowerSnapshot snapshot)
    {
        if (!Guid.TryParse(snapshot.ActivePlan, out _)) return Array.Empty<CpuGoal>();
        if (snapshot.Power?.AcLine == 1) return [CpuGoal.Balanced, CpuGoal.Responsive, CpuGoal.Efficient, CpuGoal.ReducePeakBoost];
        if (snapshot.Power?.AcLine == 0 && snapshot.HasBattery) return [CpuGoal.Balanced, CpuGoal.Efficient, CpuGoal.ReducePeakBoost];
        return Array.Empty<CpuGoal>();
    }

    public static string Name(CpuGoal goal) => goal switch
    {
        CpuGoal.Balanced => "Balanced CPU",
        CpuGoal.Responsive => "Responsive on AC",
        CpuGoal.Efficient => "Energy efficiency",
        CpuGoal.ReducePeakBoost => "Reduce peak boost",
        _ => goal.ToString()
    };

    public static CpuRecommendation Preview(CpuPowerSnapshot snapshot, CpuGoal goal)
    {
        if (!Goals(snapshot).Contains(goal))
            throw new InvalidOperationException("This recommendation is unavailable for the detected power source.");
        bool battery = snapshot.Power?.AcLine == 0;
        Guid plan = Guid.Parse(snapshot.ActivePlan);
        var changes = new List<CpuSuggestedChange>();
        var notes = new List<string>();
        uint responsivePreference = snapshot.X3d ? 50u : snapshot.Hybrid || snapshot.IsMobile ? 45u : 30u;

        switch (goal)
        {
            case CpuGoal.Balanced:
                Add("cpu-epp", _ => battery ? 65u : 50u, "Balances performance and energy preference using the Windows policy.");
                Add("cpu-min", current => Math.Min(current, battery ? 5u : 10u), "Allows a lower idle performance request.");
                break;
            case CpuGoal.Responsive:
                Add("cpu-epp", current => Math.Min(current, responsivePreference),
                    snapshot.X3d || snapshot.Hybrid || snapshot.IsMobile
                    ? "Uses a conservative performance bias while retaining existing scheduling and power limits."
                    : "Requests a stronger performance bias while retaining existing CPU power limits.");
                break;
            case CpuGoal.Efficient:
                Add("cpu-epp", current => Math.Max(current, battery ? 80u : 70u), "Biases compatible CPU hardware toward energy efficiency.");
                Add("cpu-min", current => Math.Min(current, 5u), "Allows lower idle processor performance requests.");
                if (battery)
                {
                    Add("display-idle", current => current == 0 ? 300u : Math.Min(current, 300u), "Turns off an idle display within five minutes.");
                    Add("sleep-idle", current => current == 0 ? 900u : Math.Min(current, 900u), "Allows automatic sleep after at most fifteen idle minutes.");
                }
                break;
            case CpuGoal.ReducePeakBoost:
                Add("cpu-epp", current => Math.Max(current, 80u), "Requests energy-efficient processor behavior.");
                Add("cpu-boost", _ => 0, "Disables processor boost in the selected power source. Supported hardware may reduce peak power and performance.");
                break;
        }
        if (snapshot.Hybrid) notes.Add("Multiple processor efficiency classes are detected. Class-specific scheduling and core parking policies remain independent.");
        if (snapshot.X3d) notes.Add("Ryzen X3D model detected. This recommendation uses ordinary Windows policies and preserves firmware and vendor scheduling behavior. No CCD cache assignment is inferred.");
        if (snapshot.IsMobile) notes.Add("Battery/mobile platform detected. AC and battery policy banks are separate; only the current source is included.");
        notes.Add("A readable Windows policy does not establish that the processor or firmware honors it. Compare power and performance under your workload.");
        return new CpuRecommendation(plan, battery, goal, changes, notes);

        void Add(string id, Func<uint, uint> transform, string why)
        {
            var definition = PowerPolicy.Definitions.FirstOrDefault(d => d.Id == id);
            if (definition is null) { notes.Add($"{id}: policy unavailable."); return; }
            var policy = new PowerPolicy(plan, definition, battery);
            try
            {
                string current = policy.Read();
                uint currentValue = uint.Parse(current, CultureInfo.InvariantCulture);
                string desired = transform(currentValue).ToString(CultureInfo.InvariantCulture);
                if (desired == current) { notes.Add(definition.Name + ": already matches."); return; }
                policy.Validate(desired);
                var entry = new SettingEntry(policy, definition.Name, definition.Category, definition.Description,
                    Path.Combine("power-policies", policy.Id), definition.Source, "Advanced", why);
                if (entry.Journal(SettingCatalog.Root).Pending is not null)
                {
                    notes.Add(definition.Name + ": saved change exists. Restore it in Recovery before applying a new recommendation.");
                    return;
                }
                changes.Add(new CpuSuggestedChange(new PendingChange(entry, current, desired), why));
            }
            catch (Exception e)
            {
                notes.Add(definition.Name + ": unavailable · " + e.Message);
            }
        }
    }

    public static BatchOutcome Apply(CpuRecommendation recommendation)
    {
        if (!string.Equals(new PowerPlan().Read(), recommendation.Plan.ToString("D"), StringComparison.OrdinalIgnoreCase))
            return new(false, 0, "Active plan changed. Refresh the recommendation.");
        var power = HardwareInventory.Power();
        if (power?.AcLine != (recommendation.Battery ? 0 : 1))
            return new(false, 0, "Power source changed. Refresh the recommendation.");
        try
        {
            foreach (var change in recommendation.Changes)
                ((PowerPolicy)change.Change.Entry.Setting).Validate(change.Change.Desired);
            return new BatchChanges(SettingCatalog.Root).Apply(recommendation.Changes.Select(c => c.Change).ToArray());
        }
        catch (Exception e) { return new(false, 0, e.Message); }
    }
}
