using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Munii;

internal sealed record RecommendedIntent(string Name, string Explanation, bool PowerIntensive = false);

internal sealed record ProfileLocks(string[] Categories, string[] Settings)
{
    public bool Contains(string category, string key) => Categories.Contains(category, StringComparer.Ordinal) ||
        Settings.Contains(key, StringComparer.Ordinal);
    public static ProfileLocks Empty => new([], []);
}

internal sealed record OwnedProfileSetting(string Id, ChangeRecord Record);
internal sealed record RecommendedProfileState(string? Intent, OwnedProfileSetting[] Owned);
internal sealed record ProfileTransition(RecommendedProfileState Before, RecommendedProfileState After);
internal enum ProfileAction { Keep, Apply, Replace, Restore, Skip }
internal sealed record RecommendationRow(SettingEntry Entry, string LockKey, string Scope, string? Current,
    string? Target, ChangeRecord? Saved, bool Owned, ProfileAction Action, string Explanation)
{
    public bool Writes => Action is ProfileAction.Apply or ProfileAction.Replace or ProfileAction.Restore;
}
internal sealed record RecommendedPreview(string Intent, string Environment, string? ActiveIntent,
    IReadOnlyList<RecommendationRow> Rows, IReadOnlyList<Plan> Plans, ProfileLocks Locks);

internal static class RecommendedProfiles
{
    public static IReadOnlyList<RecommendedIntent> Intents { get; } =
    [
        new("Default Windows", "Restore the original values recorded before global presets first changed them."),
        new("Battery Saver", "Prefer a compatible energy-saving power plan and a more efficient CPU policy."),
        new("Ultra Battery Saver", "Use stronger efficiency preferences and limit peak processor demand when supported."),
        new("Balanced", "Prefer the installed Windows balanced plan and moderate processor energy preference."),
        new("Performance", "Favor responsiveness while plugged in, with fewer native desktop effects.", true),
        new("Ultra Performance", "Favor aggressive CPU performance on AC, with a higher minimum processor state on eligible desktops.", true),
        new("Competitive Gaming", "Favor responsive CPU policy on AC and reduce nonessential desktop effects.", true),
        new("Minimum Latency", "Favor faster CPU response on AC, retaining available cores on eligible homogeneous desktops.", true),
        new("Quality", "Enable selected native desktop appearance effects with a balanced CPU policy."),
        new("Ultra Quality", "Enable a broader set of native desktop appearance effects. Game and GPU rendering quality remain vendor/game controls."),
        new("Low-End PC", "Reduce desktop animation overhead and avoid an aggressive minimum CPU state."),
        new("Workstation", "Favor sustained productivity responsiveness on AC without forcing minimum CPU performance."),
        new("Streaming", "Prefer a moderately responsive CPU policy on AC without forcing minimum state or affinity.")
    ];

    private static string Root => Path.Combine(SettingCatalog.Root, "recommended-presets");
    private static string StateFile => Path.Combine(Root, "owned.json");
    private static string TransitionFile => Path.Combine(Root, "transition.json");
    private static string LocksFile => Path.Combine(Root, "locks.json");
    private static readonly string[] CpuIds = ["cpu-epp", "cpu-boost", "cpu-min", "cpu-max", "cpu-park-min"];
    private static readonly string[] DesktopEffects = ["menu-animation", "combo-animation", "list-scroll", "selection-fade",
        "tooltip-animation", "menu-fade", "tooltip-fade", "client-animation", "window-shadow", "gradient-captions", "cursor-shadow", "hot-tracking"];
    public static IReadOnlyList<string> Categories { get; } = ["Power", "CPU", "Desktop effects"];

    private static FileStream Lock()
    {
        Directory.CreateDirectory(Root);
        return new FileStream(Path.Combine(Root, "profile.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private static T Read<T>(string file) where T : class
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > 256 * 1024) throw new InvalidDataException("Profile metadata is too large.");
        return JsonSerializer.Deserialize<T>(stream) ?? throw new InvalidDataException("Invalid global profile metadata.");
    }

    private static void Write<T>(string file, T state)
    {
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, state);
                stream.Flush(true);
            }
            File.Move(temp, file, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static ProfileLocks ValidateLocks(ProfileLocks state)
    {
        if (state.Categories is null || state.Settings is null ||
            state.Categories.Any(c => !Categories.Contains(c, StringComparer.Ordinal)) ||
            state.Settings.Any(s => s != "power.active-plan" && !CpuIds.Contains(s) && !DesktopEffects.Contains(s)))
            throw new InvalidDataException("Unrecognized global preset lock.");
        return new(state.Categories.Distinct(StringComparer.Ordinal).ToArray(), state.Settings.Distinct(StringComparer.Ordinal).ToArray());
    }

    public static ProfileLocks LoadLocks()
    {
        using var guard = Lock();
        return File.Exists(LocksFile) ? ValidateLocks(Read<ProfileLocks>(LocksFile)) : ProfileLocks.Empty;
    }

    public static void SaveLocks(ProfileLocks locks)
    {
        using var guard = Lock();
        Write(LocksFile, ValidateLocks(locks));
    }

    private static SettingEntry PlanEntry() => CustomPresets.Entries.Single(e => e.Setting is PowerPlan);
    private static SettingEntry DesktopEntry(string id) => CustomPresets.Entries.Single(e => e.Id == id);

    private static SettingEntry CpuEntry(Guid plan, string id, bool battery)
    {
        var definition = PowerPolicy.Definitions.Single(d => d.Id == id);
        var policy = new PowerPolicy(plan, definition, battery);
        return new(policy, definition.Name, "CPU", definition.Description,
            Path.Combine("power-policies", policy.Id), definition.Source, "Advanced",
            "Processor power policy. Effects depend on hardware and workload.");
    }

    private static SettingEntry Resolve(string id)
    {
        if (id == "power.active-plan") return PlanEntry();
        if (DesktopEffects.Contains(id, StringComparer.Ordinal)) return DesktopEntry(id);
        foreach (var prefix in CpuIds)
        {
            if (!id.StartsWith(prefix + "-", StringComparison.Ordinal)) continue;
            var suffix = id[(prefix.Length + 1)..];
            if (suffix.Length == 39 && Guid.TryParseExact(suffix[..36], "D", out var plan) &&
                suffix[36..] is "-ac" or "-dc")
                return CpuEntry(plan, prefix, suffix.EndsWith("-dc", StringComparison.Ordinal));
        }
        throw new InvalidDataException("Unrecognized global preset setting.");
    }

    private static string LockKey(SettingEntry entry) => entry.Setting is PowerPolicy cpu ? cpu.Definition.Id : entry.Id;

    private static RecommendedProfileState ValidateState(RecommendedProfileState state)
    {
        if (state.Owned is null || state.Owned.Length > 128 ||
            state.Owned.Any(o => o is null || o.Record is null || o.Id != o.Record.Id) ||
            state.Owned.Select(o => o.Id).Distinct(StringComparer.Ordinal).Count() != state.Owned.Length)
            throw new InvalidDataException("Invalid global preset ownership metadata.");
        foreach (var item in state.Owned) _ = Resolve(item.Id);
        return state;
    }

    // If an interrupted transition reached some settings but not others, reconstruct
    // ownership only when the actual durable recovery journal matches a recorded
    // before/after state. Unknown/manual journals are never adopted.
    private static RecommendedProfileState Reconcile()
    {
        var state = File.Exists(StateFile)
            ? ValidateState(Read<RecommendedProfileState>(StateFile)) : new RecommendedProfileState(null, []);
        if (!File.Exists(TransitionFile))
        {
            // An original may have been restored from another panel. Do not keep
            // claiming ownership of a journal that no longer exists or was replaced.
            var retained = new List<OwnedProfileSetting>();
            foreach (var item in state.Owned)
            {
                try
                {
                    if (Resolve(item.Id).Journal(SettingCatalog.Root).Pending == item.Record)
                        retained.Add(item);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    // Preserve uncertainty until this journal can be read.
                    retained.Add(item);
                }
            }
            if (retained.Count == state.Owned.Length) return state;
            var pruned = new RecommendedProfileState(state.Intent, retained.ToArray());
            Write(StateFile, pruned);
            return pruned;
        }
        var transition = Read<ProfileTransition>(TransitionFile);
        var before = ValidateState(transition.Before).Owned.ToDictionary(o => o.Id, StringComparer.Ordinal);
        var after = ValidateState(transition.After).Owned.ToDictionary(o => o.Id, StringComparer.Ordinal);
        var result = new List<OwnedProfileSetting>();
        foreach (var id in before.Keys.Concat(after.Keys).Distinct(StringComparer.Ordinal))
        {
            var entry = Resolve(id);
            var previous = before.GetValueOrDefault(id)?.Record;
            var desired = after.GetValueOrDefault(id)?.Record;
            var current = entry.Journal(SettingCatalog.Root).Pending;
            if (current is null) continue;
            bool matchesInterruptedReplacement = current.Previous is not null && previous is not null &&
                current.Id == id && current.Original == previous.Original &&
                current.Previous == previous.Desired &&
                (desired is null ? current.Desired == previous.Original :
                    current.Original == desired.Original && current.Desired == desired.Desired);
            if (current == previous || current == desired || matchesInterruptedReplacement)
                result.Add(new(id, current));
        }
        var reconciled = new RecommendedProfileState("Recovered checkpoint", result.ToArray());
        Write(StateFile, reconciled);
        File.Delete(TransitionFile);
        return reconciled;
    }

    public static RecommendedPreview Preview(string intent, ProfileLocks locks)
    {
        using var guard = Lock();
        return Build(intent, ValidateLocks(locks), Reconcile());
    }

    private sealed record Target(SettingEntry Entry, string? Value, string Scope, string Explanation);

    private static RecommendedPreview Build(string intent, ProfileLocks locks, RecommendedProfileState state)
    {
        var selected = Intents.Single(i => i.Name == intent);
        var plans = PowerPlan.Available();
        var planEntry = PlanEntry();
        string currentPlan = planEntry.Setting.Read();
        var power = HardwareInventory.Power();
        bool ac = power is { AcLine: 1 };
        bool battery = power is { AcLine: 0 };
        bool desktop = ac && power is { BatteryFlag: 128 };
        CpuTopology? topology = null;
        try { topology = ProcessorTopology.Read(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or FormatException) { }
        string environment = ac ? "Connected to AC power" : battery ? "Running on battery" : "Power source unavailable";
        if (topology is not null)
            environment += $" · {topology.Cores.Count} cores / {topology.LogicalProcessors} logical processors" +
                (topology.Heterogeneous ? " · heterogeneous topology" : " · homogeneous topology");
        if (selected.PowerIntensive && !ac)
            environment += " · high-power recommendations are constrained to a balanced policy";
        var owned = state.Owned.ToDictionary(o => o.Id, StringComparer.Ordinal);
        var targets = new Dictionary<string, Target>(StringComparer.Ordinal);

        if (intent != "Default Windows")
        {
            string preferred = intent switch
            {
                "Battery Saver" or "Ultra Battery Saver" => PowerPresets.Saver,
                "Performance" or "Ultra Performance" or "Competitive Gaming" or "Minimum Latency" when ac => PowerPresets.Performance,
                _ => PowerPresets.Balanced
            };
            string chosen = plans.FirstOrDefault(p => p.Id == preferred)?.Id ??
                plans.FirstOrDefault(p => p.Id == PowerPresets.Balanced)?.Id ?? currentPlan;
            var planRecord = planEntry.Journal(SettingCatalog.Root).Pending;
            var ownedPlan = owned.GetValueOrDefault(planEntry.Id)?.Record;
            bool planCanChange = !locks.Contains("Power", planEntry.Id) &&
                (planRecord is null || planRecord == ownedPlan && planRecord.Previous is null && currentPlan == planRecord.Desired);
            if (!planCanChange && chosen != currentPlan)
            {
                targets[planEntry.Id] = new(planEntry, chosen, "Power", "The active plan is locked, externally changed, or manually managed.");
                chosen = currentPlan;
            }
            else targets[planEntry.Id] = new(planEntry, chosen, "Power",
                chosen == preferred ? "Installed plan matching this intent." :
                "Preferred standard plan is absent; use an available balanced or active plan.");

            // Do not alter battery or AC policies when the current supply cannot be identified.
            // The Windows provider must expose and validate every requested value.
            if ((ac || battery) && Guid.TryParseExact(chosen, "D", out var scheme))
            {
                string scope = "CPU · " + (plans.FirstOrDefault(p => p.Id == chosen)?.Name ?? "Active plan") +
                    (battery ? " · battery" : " · AC");
                void AddCpu(string id, uint value, string explanation)
                {
                    var entry = CpuEntry(scheme, id, battery);
                    targets[entry.Id] = new(entry, value.ToString(CultureInfo.InvariantCulture), scope, explanation);
                }

                bool constrained = selected.PowerIntensive && !ac;
                uint epp = constrained ? 65u : intent switch
                {
                    "Battery Saver" => 85,
                    "Ultra Battery Saver" => 100,
                    "Performance" => 20,
                    "Ultra Performance" => 0,
                    "Competitive Gaming" => 15,
                    "Minimum Latency" => 0,
                    "Low-End PC" => ac ? 35u : 70u,
                    "Workstation" => ac ? 25u : 60u,
                    "Streaming" => ac ? 35u : 65u,
                    _ => ac ? 50u : 65u
                };
                AddCpu("cpu-epp", epp, "Energy preference request. Actual response depends on autonomous CPU and firmware support.");
                uint boost = constrained ? 1u : intent switch
                {
                    "Battery Saver" or "Ultra Battery Saver" => 0,
                    "Ultra Performance" or "Minimum Latency" => 2,
                    _ => 1
                };
                AddCpu("cpu-boost", boost, "Windows processor boost policy. Heat, power and responsiveness may change.");
                if (intent == "Ultra Battery Saver")
                    AddCpu("cpu-max", 70, "Limit the maximum CPU performance request to reduce peak demand.");
                if (intent == "Ultra Performance" && desktop)
                    AddCpu("cpu-min", 50, "Raise minimum processor performance on an AC desktop. May increase idle heat and consumption.");
                if (intent == "Minimum Latency" && desktop && topology is { Heterogeneous: false, LogicalProcessors: <= 16 })
                    AddCpu("cpu-park-min", 100, "Request all logical processors remain unparked on an eligible homogeneous desktop.");
            }

            string[] animations = ["menu-animation", "combo-animation", "list-scroll", "selection-fade",
                "tooltip-animation", "menu-fade", "tooltip-fade", "client-animation"];
            string[] effects = intent switch
            {
                "Performance" or "Competitive Gaming" => ["menu-animation", "combo-animation", "client-animation"],
                "Ultra Performance" or "Minimum Latency" or "Low-End PC" => animations,
                "Quality" => animations,
                "Ultra Quality" => DesktopEffects,
                _ => []
            };
            bool enable = intent is "Quality" or "Ultra Quality";
            foreach (var id in effects)
            {
                var entry = DesktopEntry(id);
                targets[id] = new(entry, enable ? "1" : "0", "Desktop effects",
                    enable ? "Enable native interface appearance." : "Reduce native desktop animation. Game rendering is independent.");
            }
        }

        // Previously owned settings outside the new intent are explicit restoration
        // candidates. Preserve any category or individual setting that is locked.
        foreach (var old in owned.Values)
        {
            if (targets.ContainsKey(old.Id)) continue;
            var entry = Resolve(old.Id);
            targets.Add(old.Id, new(entry, null, entry.Category, "Restore the value retained before global presets changed it."));
        }

        var rows = new List<RecommendationRow>();
        foreach (var target in targets.Values)
        {
            var entry = target.Entry;
            string key = LockKey(entry);
            string? current = null;
            ChangeRecord? saved = null;
            var prior = owned.GetValueOrDefault(entry.Id)?.Record;
            string? desired = target.Value;
            bool owns = false;
            ProfileAction action;
            string explanation = target.Explanation;
            try
            {
                current = entry.Setting.Read();
                if (entry.Setting is InputSetting input &&
                    (!int.TryParse(current, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int nativeValue) ||
                     nativeValue < input.Minimum || nativeValue > input.Maximum))
                    throw new InvalidOperationException("The existing desktop value cannot be safely restored.");
                saved = entry.Journal(SettingCatalog.Root).Pending;
                owns = saved is not null && saved == prior;
                if (desired is null) desired = owns ? saved!.Original : current;
                if (locks.Contains(entry.Category, key))
                {
                    action = ProfileAction.Skip;
                    explanation = "Locked. Current value is preserved.";
                }
                else if (saved is not null && saved != prior)
                {
                    action = ProfileAction.Skip;
                    explanation = "A manually managed or externally changed recovery record is present.";
                }
                else if (owns && (saved!.Previous is not null || current != saved.Desired))
                {
                    action = ProfileAction.Skip;
                    explanation = "An interrupted or externally altered setting requires the Recovery panel.";
                }
                else if (current == desired)
                    action = ProfileAction.Keep;
                else
                {
                    if (entry.Setting is PowerPolicy policy && target.Value is not null) policy.Validate(desired!);
                    if (target.Value is null)
                        action = owns ? ProfileAction.Restore : ProfileAction.Keep;
                    else
                        action = owns ? ProfileAction.Replace : ProfileAction.Apply;
                }
            }
            catch (Exception e)
            {
                action = ProfileAction.Skip;
                explanation = "Unavailable or incompatible: " + e.Message;
            }
            rows.Add(new(entry, key, target.Scope, current, desired, saved, owns, action, explanation));
        }
        return new(intent, environment, state.Intent, rows, plans, locks);
    }

    public static BatchOutcome Apply(RecommendedPreview reviewed)
    {
        using var guard = Lock();
        var state = Reconcile();
        var fresh = Build(reviewed.Intent, ValidateLocks(reviewed.Locks), state);
        if (fresh.Environment != reviewed.Environment || fresh.ActiveIntent != reviewed.ActiveIntent ||
            fresh.Rows.Count != reviewed.Rows.Count || !fresh.Rows.Zip(reviewed.Rows).All(pair =>
                pair.First.Entry.Id == pair.Second.Entry.Id && pair.First.Current == pair.Second.Current &&
                pair.First.Target == pair.Second.Target && pair.First.Saved == pair.Second.Saved &&
                pair.First.Owned == pair.Second.Owned && pair.First.Action == pair.Second.Action))
            return new(false, 0, "Power source, compatibility, or current settings changed. Preview again.");

        // Restore old settings first, update selected-plan policies, then activate
        // the desired plan after its individual policies are configured.
        var changes = fresh.Rows.Where(r => r.Writes)
            .OrderBy(r => r.Entry.Setting is PowerPlan ? 2 : r.Action == ProfileAction.Restore ? 0 : 1).ToArray();
        if (changes.Length == 0) return new(false, 0, "No compatible changes are pending.");

        var projected = new Dictionary<string, OwnedProfileSetting>(StringComparer.Ordinal);
        foreach (var item in state.Owned) projected[item.Id] = item;
        foreach (var change in changes)
        {
            var record = After(change);
            if (record is null) projected.Remove(change.Entry.Id);
            else projected[change.Entry.Id] = new(change.Entry.Id, record);
        }
        var after = new RecommendedProfileState(fresh.Intent, projected.Values.ToArray());
        Write(LocksFile, fresh.Locks);
        Write(TransitionFile, new ProfileTransition(state, after));
        var applied = new List<RecommendationRow>();
        try
        {
            foreach (var row in changes)
            {
                if (row.Entry.Setting is PowerPolicy policy && row.Action != ProfileAction.Restore)
                    policy.Validate(row.Target!);
                var journal = row.Entry.Journal(SettingCatalog.Root);
                if (row.Action == ProfileAction.Apply) journal.Apply(row.Entry.Setting, row.Current!, row.Target!);
                else if (row.Action == ProfileAction.Restore) journal.Restore(row.Entry.Setting, row.Saved);
                else journal.Replace(row.Entry.Setting, row.Current!, row.Target!, row.Saved!);
                applied.Add(row);
            }
            Write(StateFile, after);
            File.Delete(TransitionFile);
            return new(true, applied.Count, $"{applied.Count} compatible profile changes verified.");
        }
        catch (Exception error)
        {
            var failures = new List<string>();
            foreach (var row in applied.AsEnumerable().Reverse())
            {
                try { Rollback(row); }
                catch (Exception e) { failures.Add(row.Entry.Name + ": " + e.Message); }
            }
            try { _ = Reconcile(); }
            catch (Exception e) { failures.Add("Ownership reconciliation: " + e.Message); }
            return new(false, failures.Count, error.Message + (failures.Count == 0
                ? " Previously completed writes were rolled back."
                : " Recovery data retained: " + string.Join("; ", failures)));
        }
    }

    private static ChangeRecord? After(RecommendationRow row)
    {
        if (row.Action == ProfileAction.Restore) return null;
        string original = row.Saved?.Original ?? row.Current!;
        return original == row.Target ? null : new ChangeRecord(row.Entry.Id, original, row.Target!);
    }

    private static void Rollback(RecommendationRow row)
    {
        var journal = row.Entry.Journal(SettingCatalog.Root);
        var after = After(row);
        if (row.Saved is null)
        {
            if (after is not null) journal.Restore(row.Entry.Setting, after);
        }
        else if (after is null)
            journal.Apply(row.Entry.Setting, row.Target!, row.Current!);
        else
            journal.Replace(row.Entry.Setting, row.Target!, row.Current!, after);
    }
}
