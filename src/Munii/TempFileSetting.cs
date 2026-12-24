using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Munii;

internal sealed class TempFileSetting : ICompareSetting
{
    private readonly string name;
    private readonly string root;
    private readonly string directory;
    private string Source => Path.Combine(root, name);
    private string Backup => Path.Combine(directory, "file.bin");

    private TempFileSetting(string name)
    {
        if (name.Length == 0 || Path.GetFileName(name) != name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name is "." or "..") throw new ArgumentException("Invalid temporary file name.");
        this.name = name;
        root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        Id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name.ToUpperInvariant())));
        directory = Path.Combine(SettingCatalog.Root, "temp-quarantine", Id);
    }

    public string Id { get; }
    public string Name => name;
    public long Size => new FileInfo(Source).Length;

    private static void CheckDirectory(string path)
    {
        for (DirectoryInfo? info = new DirectoryInfo(path); info is not null; info = info.Parent)
        {
            if (info.Exists && (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse-point directories are not supported for quarantine.");
        }
    }

    private static void CheckFile(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Reparse-point files are not supported for quarantine.");
    }

    private static string Hash(string path)
    {
        CheckFile(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > 128L * 1024 * 1024) throw new IOException("File exceeds the quarantine size limit.");
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public string Read()
    {
        CheckDirectory(root);
        CheckDirectory(directory);
        bool source = File.Exists(Source);
        bool backup = File.Exists(Backup);
        if (source == backup) throw new IOException("Temporary file identity is ambiguous or unavailable.");
        return source ? "present:" + Hash(Source) : "quarantined:" + Hash(Backup);
    }

    public void Prepare()
    {
        CheckDirectory(root);
        CheckDirectory(directory);
        Directory.CreateDirectory(directory);
        CheckDirectory(directory);
        if (!string.Equals(Path.GetPathRoot(Source), Path.GetPathRoot(Backup), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Quarantine requires the same local volume.");
        string manifest = Path.Combine(directory, "name.txt");
        if (File.Exists(manifest))
        {
            if (File.ReadAllText(manifest) != name) throw new IOException("Quarantine identity conflict.");
            return;
        }
        using var file = new FileStream(manifest, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        file.Write(Encoding.UTF8.GetBytes(name));
        file.Flush(true);
    }

    public void Write(string value) => WriteExpected(Read(), value);
    public void WriteExpected(string expected, string value)
    {
        if (Read() != expected) throw new IOException("Temporary file changed since preview.");
        if (expected == value) return;
        string hash = expected[(expected.IndexOf(':') + 1)..];
        if (expected == "present:" + hash && value == "quarantined:" + hash)
        {
            if (File.GetLastWriteTimeUtc(Source) > DateTime.UtcNow.AddDays(-7))
                throw new IOException("Only files unchanged for at least seven days can be quarantined.");
            Prepare();
            File.Move(Source, Backup, false);
        }
        else if (expected == "quarantined:" + hash && value == "present:" + hash)
            File.Move(Backup, Source, false);
        else throw new ArgumentException("Invalid quarantine operation.");
    }

    public SettingEntry Entry() => new(this, Name, "Storage",
        "Moves an old temporary file to reversible local quarantine.", Path.Combine("temp-quarantine", Id),
        "https://learn.microsoft.com/en-us/dotnet/api/system.io.file.move",
        "Advanced", "Removes an old file from the temporary folder while retaining its contents in quarantine.");

    public static IReadOnlyList<TempFileSetting> Discover()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        CheckDirectory(root);
        if (!Directory.Exists(root)) return [];
        return Directory.EnumerateFiles(root).Select(path => new FileInfo(path))
            .Where(file => (file.Attributes & FileAttributes.ReparsePoint) == 0 && file.Length <= 128L * 1024 * 1024 &&
                file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-7))
            .Take(2000).OrderByDescending(file => file.Length)
            .Select(file => new TempFileSetting(file.Name)).ToArray();
    }

    public static IEnumerable<SettingEntry> Saved()
    {
        var root = Path.Combine(SettingCatalog.Root, "temp-quarantine");
        if (!Directory.Exists(root)) yield break;
        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            TempFileSetting? setting = null;
            try
            {
                CheckDirectory(directory);
                var manifest = Path.Combine(directory, "name.txt");
                if (!File.Exists(Path.Combine(directory, "pending.json")) || !File.Exists(manifest)) continue;
                setting = new TempFileSetting(File.ReadAllText(manifest));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            if (setting is not null && setting.Id == Path.GetFileName(directory)) yield return setting.Entry();
        }
    }
}
