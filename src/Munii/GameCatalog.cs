using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Munii;

internal sealed record GameDefinition(string Id, string Name, string[] SteamIds, string[] Aliases,
    string[] Executables, string Graphics, string Input, string Source);

internal sealed record GameInstallation(GameDefinition Game, string? Exe, string? Location,
    string Launcher, bool ConfigurationFound);

internal static class GameCatalog
{
    public static IReadOnlyList<GameDefinition> Definitions { get; } =
    [
        new("fortnite", "Fortnite", [], ["Fortnite"], ["FortniteClient-Win64-Shipping.exe"],
            "Use the in-game rendering mode, native resolution or supported upscaling. Performance mode can reduce GPU load. Compare frame times with the same match conditions.",
            "Use native controller presets or custom bindings. Builder Pro is a supported controller option. Build Immediately is exposed through native controls where available. No single-press keyboard building automation.",
            "https://www.epicgames.com/help/c-32735058/a20197720"),
        new("valorant", "Valorant", [], ["VALORANT"], ["VALORANT-Win64-Shipping.exe"],
            "Use native display resolution and in-game frame-rate limits. Reduce material, detail and effects quality if GPU-limited; use the game's NVIDIA Reflex option where available.",
            "Adjust mouse sensitivity and supported input options in the game. Test latency using consistent scenarios.",
            "https://support-valorant.riotgames.com/"),
        new("roblox", "Roblox", [], ["Roblox Player", "Roblox"], ["RobloxPlayerBeta.exe"],
            "Use the native Graphics Mode and Graphics Quality controls. A lower manual quality can reduce rendering work. Use the native frame limit where available.",
            "Use the game's supported control settings. Performance differs between experiences; compare the same scene.",
            "https://en.help.roblox.com/hc/en-us/articles/203314310-Graphics-Quality"),
        new("cod", "Call of Duty", ["1938090", "2519060"], ["Call of Duty"], ["cod.exe", "ModernWarfare.exe"],
            "Use the native frame-rate caps, render resolution and supported upscaling. Allow in-game shader preparation to complete before benchmarking.",
            "Use the game's controller sensitivity and deadzone controls. Test available latency features.", "https://support.activision.com/"),
        new("warzone", "Warzone", ["1962663"], ["Warzone"], ["cod.exe", "ModernWarfare.exe"],
            "Use the native frame-rate cap, VRAM budget and resolution controls. Tune streaming and shader settings through the game.",
            "Adjust controller deadzones, sensitivity and available latency features through the game.", "https://support.activision.com/"),
        new("cs2", "Counter-Strike 2", ["730"], ["Counter-Strike 2", "Counter-Strike Global Offensive"], ["cs2.exe"],
            "Tune native video quality and frame cap. Use built-in upscaling or low latency options if available; benchmark the same map.",
            "Use in-game input and sensitivity settings. Avoid automated action sequences.", "https://help.steampowered.com/"),
        new("apex", "Apex Legends", ["1172470"], ["Apex Legends"], ["r5apex.exe", "r5apex_dx12.exe"],
            "Tune native texture budget for available VRAM, shadow quality and resolution. Use the game's adaptive-resolution controls where available.",
            "Use native sensitivity and response-curve options, and compare stable frame pacing in the practice area.", "https://help.ea.com/"),
        new("overwatch", "Overwatch", ["2357570"], ["Overwatch"], ["Overwatch.exe"],
            "Use the native render scale, shadow quality and frame cap. Test optional GPU latency controls where available.",
            "Tune native controller deadzones and aim sensitivity; use the practice range for comparison.", "https://us.battle.net/support/"),
        new("rainbow", "Rainbow Six Siege", ["359550"], ["Tom Clancy's Rainbow Six Siege", "Rainbow Six Siege"],
            ["RainbowSix.exe", "RainbowSix_DX11.exe"],
            "Adjust native render scale, texture budget, shadows and frame cap. Use the built-in benchmark if available.",
            "Tune native sensitivity and controller response. Benchmark identical presets.", "https://www.ubisoft.com/help"),
        new("minecraft", "Minecraft Java", [], ["Minecraft Launcher", "Minecraft"], ["MinecraftLauncher.exe", "Minecraft.exe"],
            "Tune render and simulation distance, frame-rate limit, VSync and other exposed video settings. Different worlds have different CPU loads.",
            "Use native sensitivity and accessibility settings. Test the same world and camera path.", "https://help.minecraft.net/"),
        new("gta", "Grand Theft Auto V", ["271590", "3240220"], ["Grand Theft Auto V", "GTA V"], ["GTA5.exe", "GTA5_Enhanced.exe"],
            "Tune native population density, grass quality, shadows, frame-rate controls and supported upscaling. Use the built-in benchmark where available.",
            "Use native controller and keyboard settings.", "https://support.rockstargames.com/"),
        new("rocket", "Rocket League", ["252950"], ["Rocket League"], ["RocketLeague.exe"],
            "Use native frame-rate caps, render quality and effects settings. Benchmark the same free-play scene.",
            "Tune native controller deadzone, dodge deadzone and sensitivity in the game.", "https://www.epicgames.com/help/"),
        new("battlefield", "Battlefield", ["1517290", "1238840", "1238810", "1238860"], ["Battlefield"],
            ["BF2042.exe", "bfv.exe", "bf1.exe", "bf4.exe"],
            "Tune native render resolution, texture budget, effects and supported upscaling. Compare the same map and player load.",
            "Use native input settings and latency options where available.", "https://help.ea.com/")
    ];

    // The launcher paths are read only. A manifest may refer to an install that
    // was removed; report it only when its registered directory is accessible.
    public static IReadOnlyList<GameInstallation> Discover()
    {
        var candidates = new List<(GameDefinition Game, string Location, string Launcher)>();
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(GameDefinition game, string? path, string launcher)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || !Directory.Exists(path)) return;
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (found.Add(game.Id + "|" + full)) candidates.Add((game, full, launcher));
        }

        void Identify(string? label, string? path, string launcher)
        {
            if (string.IsNullOrWhiteSpace(label) || label.StartsWith("Roblox Studio", StringComparison.OrdinalIgnoreCase)) return;
            // Match launcher titles exactly except for common editions or sequels.
            var game = Definitions.FirstOrDefault(g => g.Aliases.Any(alias => label.Equals(alias, StringComparison.OrdinalIgnoreCase))) ??
                Definitions.FirstOrDefault(g => g.Aliases.Any(alias => label.StartsWith(alias + " ", StringComparison.OrdinalIgnoreCase)));
            if (game is not null) Add(game, path, launcher);
        }

        foreach (var keyName in new[] { @"SOFTWARE\Valve\Steam", @"SOFTWARE\WOW6432Node\Valve\Steam" })
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            Try(() =>
            {
                using var key = hive.OpenSubKey(keyName);
                var root = key?.GetValue("SteamPath") as string ?? key?.GetValue("InstallPath") as string;
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return;
                foreach (var library in SteamLibraries(root))
                foreach (var manifest in Files(Path.Combine(library, "steamapps"), "appmanifest_*.acf"))
                {
                    Try(() =>
                    {
                        var name = Path.GetFileNameWithoutExtension(manifest);
                        var id = name["appmanifest_".Length..];
                        var game = Definitions.FirstOrDefault(g => g.SteamIds.Contains(id, StringComparer.Ordinal));
                        var text = ReadSmall(manifest);
                        var folder = VdfValue(text, "installdir");
                        if (string.IsNullOrWhiteSpace(folder) || folder != Path.GetFileName(folder) || folder is "." or "..") return;
                        var location = Path.Combine(library, "steamapps", "common", folder);
                        if (game is not null) Add(game, location, "Steam");
                        else Identify(VdfValue(text, "name"), location, "Steam");
                    });
                }
            });
        }

        var data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        foreach (var manifest in Files(Path.Combine(data, "Epic", "EpicGamesLauncher", "Data", "Manifests"), "*.item"))
        {
            Try(() =>
            {
                using var doc = JsonDocument.Parse(ReadSmall(manifest));
                var root = doc.RootElement;
                Identify(JsonString(root, "DisplayName"), JsonString(root, "InstallLocation"), "Epic Games");
            });
        }

        Try(() =>
        {
            var path = Path.Combine(data, "Riot Games", "Metadata", "valorant.live", "valorant.live.product_settings.yaml");
            if (!File.Exists(path)) return;
            var line = File.ReadLines(path).FirstOrDefault(l => l.TrimStart().StartsWith("product_install_full_path:", StringComparison.Ordinal));
            if (line is null) return;
            var location = line[(line.IndexOf(':') + 1)..].Trim().Trim('"', '\'');
            Add(Definitions.Single(g => g.Id == "valorant"), location, "Riot Client");
        });

        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        foreach (var path in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            Try(() =>
            {
                using var uninstall = hive.OpenSubKey(path);
                foreach (var name in uninstall?.GetSubKeyNames() ?? Array.Empty<string>())
                {
                    Try(() =>
                    {
                        using var key = uninstall?.OpenSubKey(name);
                        Identify(key?.GetValue("DisplayName") as string, key?.GetValue("InstallLocation") as string, "Windows");
                    });
                }
            });
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        Try(() =>
        {
            string root = Path.Combine(local, "Roblox", "Versions");
            foreach (var directory in Directories(root).OrderByDescending(Directory.GetLastWriteTimeUtc))
                if (File.Exists(Path.Combine(directory, "RobloxPlayerBeta.exe")))
                {
                    Add(Definitions.Single(g => g.Id == "roblox"), directory, "Roblox");
                    break;
                }
        });
        Try(() =>
        {
            var root = Path.Combine(roaming, ".minecraft");
            if (File.Exists(Path.Combine(root, "options.txt")) || Directory.Exists(Path.Combine(root, "versions")))
                Add(Definitions.Single(g => g.Id == "minecraft"), root, "Java launcher");
        });

        var configurations = GameConfigSetting.Available().Select(c => c.Game.Id).ToHashSet();
        var result = candidates.Select(item => new GameInstallation(item.Game,
            FindExecutable(item.Game, item.Location), item.Location, item.Launcher,
            configurations.Contains(item.Game.Id))).ToList();
        foreach (var game in Definitions.Where(g => !result.Any(i => i.Game.Id == g.Id)))
            result.Add(new(game, null, null, "Not detected", configurations.Contains(game.Id)));
        return result.OrderByDescending(g => g.Location is not null)
            .ThenBy(g => g.Game.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static IEnumerable<string> SteamLibraries(string root)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
        Try(() =>
        {
            var file = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(file)) return;
            foreach (Match match in Regex.Matches(ReadSmall(file), "\"path\"\\s+\"([^\"]+)\"",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)))
                found.Add(match.Groups[1].Value.Replace("\\\\", "\\", StringComparison.Ordinal));
        });
        return found;
    }

    private static string? FindExecutable(GameDefinition game, string root)
    {
        // Deliberately confined to known launcher layouts; no drive-wide recursion.
        string[] directories =
        [
            "", @"Binaries\Win64", @"FortniteGame\Binaries\Win64", @"ShooterGame\Binaries\Win64",
            @"game\bin\win64", @"live\ShooterGame\Binaries\Win64", @"VALORANT\live\ShooterGame\Binaries\Win64",
            @"_retail_", @"Binaries\Win32", @"x64", @"bin\x64", @"bin", @"Game", @"Contents"
        ];
        foreach (var directory in directories)
        foreach (var exe in game.Executables)
        {
            var path = Path.Combine(root, directory, exe);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    private static string? VdfValue(string text, string key)
    {
        var match = Regex.Match(text, "\"" + Regex.Escape(key) + "\"\\s+\"([^\"]*)\"",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
        return match.Success ? match.Groups[1].Value.Replace("\\\\", "\\", StringComparison.Ordinal) : null;
    }

    private static string? JsonString(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() : null;

    private static string ReadSmall(string path)
    {
        if (new FileInfo(path).Length > 4 * 1024 * 1024) throw new InvalidDataException("Launcher manifest is too large.");
        return File.ReadAllText(path);
    }
    private static string[] Files(string path, string pattern)
    {
        try { return Directory.Exists(path) ? Directory.GetFiles(path, pattern) : []; }
        catch (Exception e) when (Expected(e)) { return []; }
    }
    private static string[] Directories(string path)
    {
        try { return Directory.Exists(path) ? Directory.GetDirectories(path) : []; }
        catch (Exception e) when (Expected(e)) { return []; }
    }
    private static void Try(Action action)
    {
        try { action(); }
        catch (Exception e) when (Expected(e)) { }
    }
    private static bool Expected(Exception e) => e is IOException || e is InvalidDataException || e is UnauthorizedAccessException
        || e is System.Security.SecurityException || e is ArgumentException || e is JsonException || e is RegexMatchTimeoutException;
}
