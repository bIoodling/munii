using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Munii;

internal sealed record GameOption(string Label, string Value);
internal sealed record GameField(string Id, string Label, string? Section, string Key,
    IReadOnlyList<GameOption> Options, string? PerformanceValue, string? BalancedValue, string? QualityValue);

internal sealed record GameFieldState(GameField Field, string Current);

internal sealed class GameConfigSetting : ICompareSetting
{
    private const int MaxBytes = 1024 * 1024;
    private static readonly GameOption[] Booleans = [new("Off", "False"), new("On", "True")];
    private static readonly GameOption[] JavaBooleans = [new("Off", "false"), new("On", "true")];
    private static readonly GameOption[] Quality = [new("Low", "0"), new("Medium", "1"), new("High", "2"), new("Epic", "3")];
    private const string FortniteSection = "/Script/FortniteGame.FortGameUserSettings";
    private const string Scalability = "ScalabilityGroups";

    private static readonly GameField[] FortniteFields =
    [
        new("fps", "Frame-rate cap", FortniteSection, "FrameRateLimit",
            [new("30 FPS", "30.000000"), new("60 FPS", "60.000000"),
             new("120 FPS", "120.000000"), new("144 FPS", "144.000000"), new("165 FPS", "165.000000"),
             new("240 FPS", "240.000000"), new("360 FPS", "360.000000"), new("Unlimited", "0.000000")],
            null, null, null),
        new("vsync", "Vertical sync", FortniteSection, "bUseVSync", Booleans, "False", null, null),
        new("motionblur", "Motion blur", FortniteSection, "bMotionBlur", Booleans, "False", "False", null),
        new("view", "View distance", Scalability, "sg.ViewDistanceQuality", Quality, null, "2", "3"),
        new("shadows", "Shadows", Scalability, "sg.ShadowQuality", Quality, "0", "1", "3"),
        new("aa", "Anti-aliasing quality", Scalability, "sg.AntiAliasingQuality", Quality, "0", "2", "3"),
        new("textures", "Textures", Scalability, "sg.TextureQuality", Quality, "0", "2", "3"),
        new("effects", "Effects", Scalability, "sg.EffectsQuality", Quality, "0", "1", "3"),
        new("post", "Post processing", Scalability, "sg.PostProcessQuality", Quality, "0", "1", "3"),
        new("foliage", "Foliage quality", Scalability, "sg.FoliageQuality", Quality, null, "2", "3"),
        new("shading", "Shading quality", Scalability, "sg.ShadingQuality", Quality, "0", "2", "3")
    ];

    private static readonly GameField[] MinecraftFields =
    [
        new("render", "Render distance (chunks)", null, "renderDistance", Range(2, 32), "8", "12", "20"),
        new("simulation", "Simulation distance (chunks)", null, "simulationDistance", Range(5, 32), "5", "8", "12"),
        new("fps", "Frame-rate cap", null, "maxFps", Range(10, 260, 10, " FPS", "Unlimited"), null, null, null),
        new("vsync", "Vertical sync", null, "enableVsync", JavaBooleans, "false", null, null),
        new("graphics", "Graphics", null, "graphicsMode", [new("Fast", "0"), new("Fancy", "1"), new("Fabulous", "2")], "0", "1", "2"),
        new("particles", "Particles", null, "particles", [new("All", "0"), new("Decreased", "1"), new("Minimal", "2")], "2", "1", "0"),
        new("mipmap", "Mipmap levels", null, "mipmapLevels", Range(0, 4), "0", "2", "4"),
        new("shadows", "Entity shadows", null, "entityShadows", JavaBooleans, "false", "true", "true"),
        new("blend", "Biome blend radius", null, "biomeBlendRadius", Range(0, 7), "0", "2", "5")
    ];

    public GameDefinition Game { get; }
    public string Pathname { get; }
    private IReadOnlyList<GameField> Fields => Game.Id == "fortnite" ? FortniteFields : MinecraftFields;
    public string Id => "game-config-" + Game.Id;

    private GameConfigSetting(string game, string path)
    {
        Game = GameCatalog.Definitions.Single(d => d.Id == game);
        Pathname = path;
    }

    private static GameOption[] Range(int min, int max, int step = 1, string suffix = "", string? last = null) =>
        Enumerable.Range(0, (max - min) / step + 1).Select(i => min + i * step)
            .Select(value => new GameOption(value == max && last is not null ? last : value.ToString(CultureInfo.InvariantCulture) + suffix,
                value.ToString(CultureInfo.InvariantCulture))).ToArray();

    private static IReadOnlyList<GameConfigSetting> Known()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return
        [
            new("fortnite", Path.Combine(local, "FortniteGame", "Saved", "Config", "WindowsClient", "GameUserSettings.ini")),
            new("minecraft", Path.Combine(roaming, ".minecraft", "options.txt"))
        ];
    }

    public static IReadOnlyList<GameConfigSetting> Available() => Known().Where(c => File.Exists(c.Pathname)).ToArray();

    public static IEnumerable<SettingEntry> RecoveryEntries() => Known()
        .Where(c => File.Exists(Path.Combine(SettingCatalog.Root, c.Folder, "pending.json")))
        .Select(c => c.Entry());

    public string Folder => Path.Combine("game-recovery", Game.Id);

    public SettingEntry Entry() => new(this, Game.Name + " graphics configuration", "Games",
        "Restore the original user configuration bytes retained before applying changes.", Folder,
        Game.Source, "Advanced", "Changes existing native graphics options. The game must be closed.");

    public string Display(string value)
    {
        try
        {
            var bytes = Convert.FromBase64String(value);
            return $"{Game.Name} configuration ({bytes.Length:N0} bytes)";
        }
        catch (FormatException) { return "Invalid saved configuration"; }
    }

    private void EnsureWritablePath()
    {
        var file = new FileInfo(Pathname);
        if (!file.Exists) throw new FileNotFoundException("The game configuration is no longer available.");
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Configuration is a symbolic link or reparse point.");
        // Do not follow redirected folders during file replacement.
        for (var parent = file.Directory; parent is not null; parent = parent.Parent)
            if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Configuration directory is a symbolic link or reparse point.");
        if ((file.Attributes & FileAttributes.ReadOnly) != 0)
            throw new UnauthorizedAccessException("The game configuration is read-only. Use the in-game settings instead.");
        var processNames = Game.Id == "fortnite"
            ? new[] { "FortniteClient-Win64-Shipping", "FortniteClient-Win64-Shipping_EAC",
                "FortniteClient-Win64-Shipping_BE" }
            : new[] { "java", "javaw", "Minecraft", "MinecraftLauncher" };
        foreach (var name in processNames)
        {
            var processes = Process.GetProcessesByName(name);
            bool running = processes.Length > 0;
            foreach (var process in processes) process.Dispose();
            if (running) throw new InvalidOperationException("Close the game and launcher before changing or restoring its configuration.");
        }
    }

    public string Read()
    {
        using var stream = new FileStream(Pathname, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxBytes) throw new IOException("The game configuration is too large.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        if (buffer.Length > MaxBytes) throw new IOException("The game configuration is too large.");
        return Convert.ToBase64String(buffer.ToArray());
    }

    public void Write(string value) => WriteExpected(Read(), value);

    public void WriteExpected(string expected, string value)
    {
        EnsureWritablePath();
        byte[] bytes = Convert.FromBase64String(value);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Invalid saved game configuration size.");
        if (Read() != expected) throw new InvalidOperationException("Game configuration changed. Refresh before applying.");
        // Prevent accidental arbitrary payloads and invalid encoding from being committed.
        _ = Decode(bytes);
        var temp = Path.Combine(Path.GetDirectoryName(Pathname)!, ".munii-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            EnsureWritablePath();
            if (Read() != expected) throw new InvalidOperationException("Game configuration changed during preparation.");
            File.Replace(temp, Pathname, null);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    // Decodes supported configurations without altering their BOM or byte order.
    private static (string Text, Encoding Encoding, int BomBytes) Decode(byte[] bytes)
    {
        Encoding encoding;
        int bom;
        if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }))
            (encoding, bom) = (new UnicodeEncoding(false, false, true), 2);
        else if (bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF }))
            (encoding, bom) = (new UnicodeEncoding(true, false, true), 2);
        else
            (encoding, bom) = (new UTF8Encoding(false, true),
                bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? 3 : 0);
        var text = encoding.GetString(bytes, bom, bytes.Length - bom);
        if (text.Contains('\0')) throw new InvalidDataException("Unsupported game configuration encoding.");
        return (text, encoding, bom);
    }

    private static Match? Locate(string text, GameField field)
    {
        // Require an existing, unique, ordinary setting line within its known section.
        // Values outside the supported list are displayed but left unchanged by default.
        var valuePattern = @"(?m)^[ \t]*" + Regex.Escape(field.Key)
            + (field.Section is null ? ":" : "=") + @"(?<value>[^\r\n]*)";
        int start = 0, length = text.Length;
        if (field.Section is not null)
        {
            var headers = Regex.Matches(text, @"(?m)^[ \t]*\[(?<name>[^\]\r\n]+)\][ \t]*\r?$")
                .Cast<Match>().ToArray();
            var indexes = headers.Select((header, index) => (header, index))
                .Where(p => p.header.Groups["name"].Value.Equals(field.Section, StringComparison.OrdinalIgnoreCase))
                .Select(p => p.index).ToArray();
            if (indexes.Length != 1) return null;
            int selected = indexes[0];
            start = headers[selected].Index + headers[selected].Length;
            length = (selected + 1 < headers.Length ? headers[selected + 1].Index : text.Length) - start;
        }
        var regex = new Regex(valuePattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));
        var candidate = regex.Match(text, start, length);
        if (!candidate.Success || candidate.NextMatch().Success && candidate.NextMatch().Index < start + length)
            return null;
        return candidate;
    }

    public IReadOnlyList<GameFieldState> Inspect(string encoded)
    {
        var text = Decode(Convert.FromBase64String(encoded)).Text;
        return Fields.Select(field => (field, match: Locate(text, field)))
            .Where(pair => pair.match is not null).Select(pair => new GameFieldState(pair.field,
                pair.match!.Groups["value"].Value.Trim())).ToArray();
    }

    public string Prepare(string original, IReadOnlyDictionary<string, string> desired)
    {
        var bytes = Convert.FromBase64String(original);
        var decoded = Decode(bytes);
        var text = decoded.Text;
        foreach (var (key, value) in desired)
        {
            var field = Fields.Single(f => f.Id == key);
            if (!field.Options.Any(o => o.Value == value))
                throw new ArgumentException("Unsupported game setting value.");
            var match = Locate(text, field) ??
                throw new InvalidOperationException("The setting no longer exists uniquely in the game file.");
            var group = match.Groups["value"];
            if (group.Value.Trim().Equals(value, StringComparison.OrdinalIgnoreCase)) continue;
            var leading = group.Value.Length - group.Value.TrimStart().Length;
            var trailing = group.Value.Length - group.Value.TrimEnd().Length;
            if (leading + trailing > group.Length) trailing = 0;
            var targetIndex = group.Index + leading;
            text = text.Remove(targetIndex, group.Length - leading - trailing).Insert(targetIndex, value);
        }
        if (text == decoded.Text) return original;
        var updated = decoded.Encoding.GetBytes(text);
        byte[] result = new byte[decoded.BomBytes + updated.Length];
        Array.Copy(bytes, 0, result, 0, decoded.BomBytes);
        Array.Copy(updated, 0, result, decoded.BomBytes, updated.Length);
        if (result.Length > MaxBytes) throw new InvalidDataException("Game configuration size limit exceeded.");
        return Convert.ToBase64String(result);
    }
}
