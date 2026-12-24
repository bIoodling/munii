using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Munii;

internal sealed record PageFileInfo(string Name, uint InitialSize, uint MaximumSize);
internal static class PageFileConfig
{
    private const string Query = "$ErrorActionPreference = 'Stop'; " +
        "$automatic = (Get-CimInstance Win32_ComputerSystem).AutomaticManagedPagefile; " +
        "if ($automatic -ne $false) { throw 'Automatic page file management is enabled or unknown' }; " +
        "$items = @(Get-CimInstance Win32_PageFileSetting); ";
    public static bool ValidPath(string name)
    {
        if (name.Length != 15 || !char.IsAsciiLetter(name[0]) || name[1] != ':' || name[2] != '\\')
            return false;
        return name[3..].Equals("pagefile.sys", StringComparison.OrdinalIgnoreCase);
    }
    private static string EncodePath(string path) => "[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" +
        Convert.ToBase64String(Encoding.UTF8.GetBytes(path)) + "'))";

    public static IReadOnlyList<PageFileInfo> Read()
    {
        var script = Query + "$out = @($items | ForEach-Object { [pscustomobject]@{ Name = [string]$_.Name; " +
            "InitialSize = [uint32]$_.InitialSize; MaximumSize = [uint32]$_.MaximumSize } }); ConvertTo-Json -InputObject $out -Compress";
        var values = JsonSerializer.Deserialize<PageFileInfo[]>(WindowsPowerShell.Run(script)) ?? [];
        return values.Where(item => ValidPath(item.Name) && item.InitialSize >= 16 && item.MaximumSize >= item.InitialSize).ToArray();
    }

    public static (uint Initial, uint Maximum) Parse(string value)
    {
        var parts = value.Split(':');
        if (parts.Length != 2 || !uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint initial) ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint maximum) ||
            initial < 16 || maximum < initial)
            throw new ArgumentException("Enter a valid nonzero page file size (initial at least 16 MiB and maximum at least initial).");
        return (initial, maximum);
    }
    public static void Change(string path, string expected, string desired)
    {
        if (!ValidPath(path)) throw new ArgumentException("Invalid existing page file path.");
        var old = Parse(expected);
        var target = Parse(desired);
        var drive = new DriveInfo(path[..3]);
        if (drive.DriveType != DriveType.Fixed || !drive.IsReady ||
            (target.Maximum > old.Maximum && (ulong)(target.Maximum - old.Maximum) * 1048576UL > (ulong)drive.AvailableFreeSpace))
            throw new IOException("Insufficient local disk capacity to grow this page file.");
        var script = Query + "$name = " + EncodePath(path) +
            "; $p = @($items | Where-Object { $_.Name -eq $name }); " +
            "if ($p.Count -ne 1 -or [uint32]$p[0].InitialSize -ne " + old.Initial.ToString(CultureInfo.InvariantCulture) +
            " -or [uint32]$p[0].MaximumSize -ne " + old.Maximum.ToString(CultureInfo.InvariantCulture) + ") { throw 'Page file changed' }; " +
            "Set-CimInstance -InputObject $p[0] -Property @{InitialSize=[uint32]" + target.Initial.ToString(CultureInfo.InvariantCulture) +
            "; MaximumSize=[uint32]" + target.Maximum.ToString(CultureInfo.InvariantCulture) + "} | Out-Null; " +
            "$new = @(Get-CimInstance Win32_PageFileSetting | Where-Object { $_.Name -eq $name }); " +
            "if ($new.Count -ne 1 -or [uint32]$new[0].InitialSize -ne " + target.Initial.ToString(CultureInfo.InvariantCulture) +
            " -or [uint32]$new[0].MaximumSize -ne " + target.Maximum.ToString(CultureInfo.InvariantCulture) + ") { throw 'Page file verification failed' };";
        _ = WindowsPowerShell.Run(script);
    }
}
