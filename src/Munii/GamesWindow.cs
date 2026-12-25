using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal sealed record GameProfile(string? PowerPlanId, string? PreferredPreset, string? Notes)
{
    private static string Filename(string game) => Path.Combine(SettingCatalog.Root, "game-profiles", game + ".json");

    public static GameProfile Load(GameDefinition game)
    {
        string path = Filename(game.Id);
        if (!File.Exists(path)) return new(null, null, null);
        var info = new FileInfo(path);
        if (info.Length > 64 * 1024) throw new InvalidDataException("Game profile is too large.");
        return JsonSerializer.Deserialize<GameProfile>(File.ReadAllText(path)) ??
            throw new InvalidDataException("Invalid saved game profile.");
    }

    public void Save(GameDefinition game)
    {
        string path = Filename(game.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, this);
                output.Flush(true);
            }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal sealed class GamesWindow : ModuleWindow
{
    private readonly ComboBox games = new() { Margin = new Thickness(0, 5, 0, 8), MinWidth = 280,
        DisplayMemberPath = nameof(InstallChoice.Label) };
    private readonly GameOption[] priorities = [new("Below normal", "16384"), new("Normal", "32"), new("Above normal", "32768")];
    private sealed record InstallChoice(string Label, GameInstallation Installation);
    private sealed record ProcessChoice(string Label, ProcessIdentity Identity);
    private bool loading;

    public GamesWindow(Window owner) : base(owner, "Games", "Discover installed titles and manage supported game settings, profiles and benchmarking.")
    {
        // Child benchmark windows use this shared palette.
        foreach (string key in new[] { "Surface", "Panel", "Line", "Ink", "Muted", "Hover" })
            Resources[key] = owner.Resources[key];

        var selection = Card("Game library");
        selection.Children.Add(games);
        Action(selection, "Scan installed games", Refresh);
        Loaded += async (_, _) => await Run(Refresh);
        games.SelectionChanged += async (_, _) => { if (!loading) await Run(Render); };
    }

    private async Task Refresh()
    {
        loading = true;
        try
        {
            var old = games.SelectedItem as InstallChoice;
            var found = await Task.Run(GameCatalog.Discover);
            var list = found.Select(g => new InstallChoice(g.Game.Name +
                (g.Location is not null ? " · " + g.Launcher : g.ConfigurationFound ? " · Configuration found" : " · Not detected"), g)).ToArray();
            games.ItemsSource = list;
            games.SelectedItem = list.FirstOrDefault(c => old is not null && c.Installation.Game.Id == old.Installation.Game.Id &&
                c.Installation.Location == old.Installation.Location) ?? list.FirstOrDefault();
        }
        finally { loading = false; }
        await Render();
    }

    private async Task Render()
    {
        while (Cards.Children.Count > 1) Cards.Children.RemoveAt(Cards.Children.Count - 1);
        if (games.SelectedItem is not InstallChoice selection) return;
        var item = selection.Installation;
        var game = item.Game;

        var identity = Card(game.Name);
        Detail(identity, item.Location is null ?
            item.ConfigurationFound ? "User configuration detected, installation location unknown." : "Installation not detected." :
            $"Detected via {item.Launcher}. " + (item.Exe is null ? "Executable path unavailable." : "Game executable located."));
        // Full launcher paths can include build identifiers; keep location details
        // available through Explorer rather than placing them in the application UI.
        if (item.Location is not null)
        {
            Action(identity, "Open installation folder", () =>
            {
                Process.Start(new ProcessStartInfo(item.Location!) { UseShellExecute = true })?.Dispose();
                return Task.CompletedTask;
            });
        }
        var guidance = Card("Native game controls");
        Detail(guidance, game.Graphics);
        Detail(guidance, game.Input);
        Action(guidance, "Game support", () =>
        {
            Process.Start(new ProcessStartInfo(game.Source) { UseShellExecute = true })?.Dispose();
            return Task.CompletedTask;
        });

        var profile = await Task.Run(() => GameProfile.Load(game));
        await RenderProfile(item, profile);

        var config = GameConfigSetting.Available().FirstOrDefault(c => c.Game.Id == game.Id);
        if (config is not null)
        {
            var graphics = Card("Game graphics configuration");
            try { await RenderConfig(graphics, config, profile.PreferredPreset); }
            catch (Exception e) { Detail(graphics, e.Message); }
        }
        else
        {
            var graphics = Card("Game graphics configuration");
            Detail(graphics, "Configuration editing is unavailable for this installation. Use the game's native settings and recommendations above.");
        }

        var graphicsDriver = Card("Windows graphics and GPU profile");
        Detail(graphicsDriver, "Set the game executable's GPU preference in Windows Graphics settings. Vendor-specific profiles depend on the installed driver and may require the manufacturer's control panel.");
        if (item.Exe is not null)
        {
            Action(graphicsDriver, "Copy detected executable path", () =>
            {
                Clipboard.SetText(item.Exe!);
                return Task.CompletedTask;
            });
        }
        Action(graphicsDriver, "Open Windows graphics settings", () =>
        {
            OpenSettings("ms-settings:display-advancedgraphics");
            return Task.CompletedTask;
        });

        var scheduler = Card("Running game processor settings");
        if (item.Exe is null)
            Detail(scheduler, "A verified executable path is needed to identify the running game safely.");
        else
            await RenderProcess(scheduler, item.Exe);

        var benchmarks = Card("Before-and-after benchmark");
        Detail(benchmarks, "Capture the same game and scene before and after adjusting settings. Compare average FPS, low-percentile FPS and frame-time variability by importing matched PresentMon captures.");
        Action(benchmarks, "Open benchmark studio", () =>
        {
            new BenchmarkWindow(this).ShowDialog();
            return Task.CompletedTask;
        });

        var background = Card("Background load");
        Detail(background, "Use process sampling to see CPU and memory load before the game starts. Close unnecessary applications through their own interfaces. Avoid altering system and security processes.");
        Action(background, "Open process studio", () =>
        {
            new ProcessWindow(this).ShowDialog();
            return Task.CompletedTask;
        });
    }

    private async Task RenderProfile(GameInstallation item, GameProfile profile)
    {
        var card = Card("Per-game profile");
        Detail(card, "Save a preferred graphics preset, power plan and benchmark notes for this title. Apply system power changes explicitly before playing.");
        var preset = new ComboBox { ItemsSource = new[] { "Performance", "Balanced", "Quality", "Custom" },
            SelectedItem = profile.PreferredPreset ?? "Balanced", Margin = new Thickness(0, 5, 0, 8) };
        Detail(card, "Preferred configuration preset");
        card.Children.Add(preset);
        var plans = await Task.Run(() =>
        {
            try { return PowerPlan.Available(); }
            catch (Exception) { return Array.Empty<Plan>(); }
        });
        var plan = new ComboBox { ItemsSource = plans, Margin = new Thickness(0, 5, 0, 8),
            SelectedItem = plans.FirstOrDefault(p => p.Id == profile.PowerPlanId) };
        Detail(card, "Preferred Windows power plan");
        card.Children.Add(plan);
        var notes = new TextBox { Text = profile.Notes ?? "", AcceptsReturn = true, MaxLength = 4096,
            MinHeight = 60, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 8) };
        Detail(card, "Benchmark and in-game settings notes");
        card.Children.Add(notes);
        Action(card, "Save game profile", async () =>
        {
            var updated = new GameProfile((plan.SelectedItem as Plan)?.Id, preset.SelectedItem as string, notes.Text);
            await Task.Run(() => updated.Save(item.Game));
            await Render();
        });

        var setting = new PowerPlan();
        var journal = new ChangeJournal(Path.Combine(SettingCatalog.Root, "power-recovery"));
        if (plans.Count == 0) return;
        var power = await Task.Run(() =>
        {
            try { return (Current: setting.Read(), Saved: journal.Pending, Error: (string?)null); }
            catch (Exception e) { return (Current: "", Saved: (ChangeRecord?)null, Error: (string?)e.Message); }
        });
        if (power.Error is not null)
        {
            Detail(card, power.Error);
            return;
        }
        Detail(card, "Active global plan: " + (plans.FirstOrDefault(p => p.Id == power.Current)?.Name ?? "Unknown"));
        Action(card, "Apply selected power plan", async () =>
        {
            if (plan.SelectedItem is not Plan target) throw new InvalidOperationException("Select a power plan.");
            if (target.Id == power.Current) return;
            if (MessageBox.Show(this, $"Activate {target.Name} globally before playing? The original Windows plan will be retained.",
                "Apply game power preference", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            await Task.Run(() =>
            {
                if (!PowerPlan.Available().Any(p => p.Id == target.Id)) throw new InvalidOperationException("This plan is no longer installed.");
                if (power.Saved is null) journal.Apply(setting, power.Current, target.Id);
                else journal.Replace(setting, power.Current, target.Id, power.Saved);
            });
            await Render();
        });
        if (power.Saved is not null)
            Action(card, "Restore original power plan", async () =>
            {
                if (MessageBox.Show(this, "Restore the original global Windows power plan?", "Restore power plan",
                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                await Task.Run(() => journal.Restore(setting, power.Saved));
                await Render();
            });
    }

    private async Task RenderConfig(StackPanel card, GameConfigSetting config, string? preferred)
    {
        var journal = config.Entry().Journal(SettingCatalog.Root);
        var state = await Task.Run(() =>
        {
            string current = config.Read();
            return (Current: current, Fields: config.Inspect(current), Saved: journal.Pending);
        });
        Detail(card, "Close the game before applying. Existing recognized fields are edited while the exact original file is retained. External edits are detected and recovery remains available.");
        if (state.Fields.Count == 0)
        {
            Detail(card, "No uniquely recognized settings in this file. Reconfigure through the game.");
            return;
        }
        var editors = new List<(GameFieldState Field, ComboBox Editor)>();
        foreach (var field in state.Fields)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3), LastChildFill = true };
            var combo = new ComboBox { Width = 175, DisplayMemberPath = nameof(GameOption.Label) };
            var keep = new GameOption("Current (" + field.Current + ")", "");
            combo.ItemsSource = new[] { keep }.Concat(field.Field.Options).ToArray();
            combo.SelectedItem = keep;
            DockPanel.SetDock(combo, Dock.Right);
            row.Children.Add(combo);
            row.Children.Add(new TextBlock { Text = field.Field.Label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            card.Children.Add(row);
            editors.Add((field, combo));
        }

        void Preview(string preset)
        {
            foreach (var pair in editors)
            {
                var field = pair.Field.Field;
                string? value = preset switch
                {
                    "Performance" => field.PerformanceValue,
                    "Balanced" => field.BalancedValue,
                    "Quality" => field.QualityValue,
                    _ => null
                };
                var options = ((IEnumerable<GameOption>)pair.Editor.ItemsSource);
                pair.Editor.SelectedItem = options.FirstOrDefault(o => o.Value == value) ?? options.First();
            }
        }

        var presets = new WrapPanel();
        foreach (var preset in new[] { "Performance", "Balanced", "Quality", "Custom" })
        {
            var button = new Button { Content = preset, Margin = new Thickness(0, 6, 6, 6), Padding = new Thickness(10, 6, 10, 6) };
            button.Click += (_, _) => Preview(preset);
            presets.Children.Add(button);
        }
        card.Children.Add(presets);
        if (config.Game.Id == "fortnite")
        {
            var cap = editors.FirstOrDefault(e => e.Field.Field.Id == "fps");
            if (cap.Editor is not null)
            {
                Detail(card, "Frame pacing · Compare a sustainable cap with a higher target in the same scene. A cap limits output and cannot guarantee a frame rate.");
                foreach (int target in new[] { 60, 120, 165 })
                {
                    var button = new Button { Content = $"Preview {target} FPS", Padding = new Thickness(10, 6, 10, 6),
                        Margin = new Thickness(0, 6, 6, 6) };
                    button.Click += (_, _) =>
                    {
                        Preview("Performance");
                        cap.Editor.SelectedItem = cap.Field.Field.Options.Single(o =>
                            o.Value == target.ToString("F6", CultureInfo.InvariantCulture));
                    };
                    presets.Children.Add(button);
                }
            }
        }
        if (preferred is "Performance" or "Balanced" or "Quality")
            Detail(card, "Saved preference: " + preferred + ". Preview a preset or select individual options.");

        Action(card, "Apply selected game configuration", async () =>
        {
            var changes = editors.Where(e => e.Editor.SelectedItem is GameOption option && option.Value.Length != 0)
                .ToDictionary(e => e.Field.Field.Id, e => ((GameOption)e.Editor.SelectedItem).Value);
            if (changes.Count == 0) return;
            var desired = await Task.Run(() => config.Prepare(state.Current, changes));
            if (desired == state.Current) { Detail(card, "The selected values are already active in the file."); return; }
            var differences = state.Fields.Where(f => changes.TryGetValue(f.Field.Id, out var value) &&
                !string.Equals(value, f.Current, StringComparison.OrdinalIgnoreCase))
                .Select(f => $"{f.Field.Label}   {f.Current} → {changes[f.Field.Id]}");
            if (MessageBox.Show(this, "Apply these settings? The original file is saved for restoration.\n\n" + string.Join("\n", differences),
                "Apply game configuration", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            await Task.Run(() =>
            {
                if (state.Saved is null) journal.Apply(config, state.Current, desired);
                else journal.Replace(config, state.Current, desired, state.Saved);
            });
            await Render();
        });
        if (state.Saved is not null)
            Action(card, "Restore original configuration", async () =>
            {
                if (MessageBox.Show(this, "Restore the original configuration bytes? If the game has modified the file, the change will be blocked.",
                    "Restore game configuration", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
                await Task.Run(() => journal.Restore(config, state.Saved));
                await Render();
            });
    }

    private static IReadOnlyList<ProcessChoice> Running(string exe)
    {
        var candidates = new List<ProcessChoice>();
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
        using (process)
        {
            try
            {
                var path = process.MainModule?.FileName;
                if (path is null || !Path.GetFullPath(path).Equals(Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase)) continue;
                var identity = new ProcessIdentity(process.Id, process.StartTime.ToFileTimeUtc(), process.ProcessName);
                candidates.Add(new("Process " + identity.Pid, identity));
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException or IOException or UnauthorizedAccessException) { }
        }
        return candidates;
    }

    private async Task RenderProcess(StackPanel card, string exe)
    {
        Detail(card, "Processor settings apply only to a selected running process. Protected games may reject access; no bypass is attempted.");
        var processes = await Task.Run(() => Running(exe));
        if (processes.Count == 0)
        {
            Detail(card, "No accessible running process for this installation.");
            Action(card, "Refresh running game", Render);
            return;
        }
        var selector = new ComboBox { ItemsSource = processes, DisplayMemberPath = nameof(ProcessChoice.Label),
            SelectedIndex = 0, Margin = new Thickness(0, 6, 0, 8) };
        card.Children.Add(selector);
        var controls = new StackPanel();
        card.Children.Add(controls);
        selector.SelectionChanged += async (_, _) =>
        {
            await Run(async () =>
            {
                controls.Children.Clear();
                if (selector.SelectedItem is ProcessChoice choice)
                    await ShowProcessControls(controls, choice.Identity);
            });
        };
        await ShowProcessControls(controls, processes[0].Identity);
    }

    private async Task ShowProcessControls(StackPanel panel, ProcessIdentity identity)
    {
        foreach (var kind in new[] { ProcessControl.Priority, ProcessControl.Affinity })
        {
            var setting = new ProcessSetting(identity, kind);
            var journal = new ChangeJournal(Path.Combine(SettingCatalog.Root, "process-recovery", setting.Id));
            string current;
            ulong systemMask;
            ChangeRecord? saved;
            try
            {
                var state = await Task.Run(() => (Current: setting.Read(),
                    Mask: kind == ProcessControl.Affinity ? setting.SystemMask() : 0, Saved: journal.Pending));
                (current, systemMask, saved) = state;
            }
            catch (Exception e) { Detail(panel, $"{kind}: {e.Message}"); continue; }

            Func<string> desired;
            Detail(panel, kind == ProcessControl.Priority ? "Process scheduling priority" : "Logical processor affinity");
            if (kind == ProcessControl.Priority)
            {
                var combo = new ComboBox { ItemsSource = priorities, DisplayMemberPath = nameof(GameOption.Label),
                    SelectedItem = priorities.FirstOrDefault(p => p.Value == current), Margin = new Thickness(0, 3, 0, 6) };
                panel.Children.Add(combo);
                desired = () => (combo.SelectedItem as GameOption)?.Value ?? current;
            }
            else
            {
                var cpu = new WrapPanel();
                var boxes = new List<(CheckBox Box, ulong Bit)>();
                ulong mask = ulong.Parse(current, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                for (int i = 0; i < 64; i++)
                {
                    ulong bit = 1ul << i;
                    if ((systemMask & bit) == 0) continue;
                    var box = new CheckBox { Content = i.ToString(CultureInfo.InvariantCulture), Foreground = Foreground,
                        Margin = new Thickness(0, 3, 9, 3), IsChecked = (mask & bit) != 0 };
                    boxes.Add((box, bit));
                    cpu.Children.Add(box);
                }
                panel.Children.Add(cpu);
                desired = () => boxes.Aggregate(0ul, (bits, box) => box.Box.IsChecked == true ? bits | box.Bit : bits)
                    .ToString("X", CultureInfo.InvariantCulture);
            }
            Action(panel, "Apply " + kind.ToString().ToLowerInvariant(), async () =>
            {
                string value = desired();
                if (current == value) return;
                if (value == "0") throw new InvalidOperationException("Select at least one logical processor.");
                if (MessageBox.Show(this, "Apply to the selected game process? Changing scheduling can reduce performance on some systems.",
                    "Confirm game process change", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
                await Task.Run(() =>
                {
                    if (saved is null) journal.Apply(setting, current, value);
                    else journal.Replace(setting, current, value, saved);
                });
                await Render();
            });
            if (saved is not null)
                Action(panel, "Restore original " + kind.ToString().ToLowerInvariant(), async () =>
                {
                    await Task.Run(() => journal.Restore(setting, saved));
                    await Render();
                });
        }
    }
}
