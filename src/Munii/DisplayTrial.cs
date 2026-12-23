using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Munii;

internal sealed record DisplayTrialRequest(string Id, string Original, string Desired, DateTime CreatedUtc);
internal sealed record DisplayTrialStatus(string Phase, string Message, DateTime DeadlineUtc);

internal static class DisplayTrial
{
    public static string DirectoryFor(Guid token) => Path.Combine(SettingCatalog.Root, "display-trials", token.ToString("N"));
    public static ChangeJournal Journal(string id) => new(Path.Combine(SettingCatalog.Root, "display-recovery", id));
    private static string StateFile(string path) => Path.Combine(path, "status.json");

    public static Guid Start(DisplayMonitor monitor, DisplayMode desired, string? applicationPath = null)
    {
        var id = DisplaySetting.Identifier(monitor);
        var token = Guid.NewGuid();
        var path = DirectoryFor(token);
        Directory.CreateDirectory(path);
        var request = new DisplayTrialRequest(id, DisplaySetting.Encode(monitor.Current), DisplaySetting.Encode(desired), DateTime.UtcNow);
        File.WriteAllText(Path.Combine(path, "request.json"), JsonSerializer.Serialize(request));
        var executable = applicationPath ?? Environment.ProcessPath ?? throw new InvalidOperationException("Application path unavailable");
        using var process = Process.Start(new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            ArgumentList = { "--display-trial", token.ToString("N") }
        }) ?? throw new InvalidOperationException("Could not start display recovery process");
        return token;
    }

    public static void Confirm(Guid token) => File.WriteAllText(Path.Combine(DirectoryFor(token), "confirm"), "keep");
    public static void Cancel(Guid token) => File.WriteAllText(Path.Combine(DirectoryFor(token), "cancel"), "restore");

    public static async Task<DisplayTrialStatus> Wait(Guid token, Func<DisplayTrialStatus, bool> predicate, TimeSpan limit)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < limit)
        {
            try
            {
                string file = StateFile(DirectoryFor(token));
                if (File.Exists(file))
                {
                    var status = JsonSerializer.Deserialize<DisplayTrialStatus>(File.ReadAllText(file));
                    if (status is not null && predicate(status)) return status;
                }
            }
            catch (IOException) { }
            await Task.Delay(100);
        }
        throw new TimeoutException("Display recovery process did not respond in time. It will restore an unconfirmed change.");
    }

    private static void Publish(string path, string phase, string message, DateTime deadline = default)
    {
        var destination = StateFile(path);
        var temporary = destination + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new DisplayTrialStatus(phase, message, deadline)));
        File.Move(temporary, destination, true);
    }

    public static int Run(Guid token)
    {
        var path = DirectoryFor(token);
        if (!Directory.Exists(path)) return 1;
        try
        {
            var request = JsonSerializer.Deserialize<DisplayTrialRequest>(File.ReadAllText(Path.Combine(path, "request.json")))
                ?? throw new InvalidOperationException("Invalid display trial");
            if (!DisplaySetting.IsIdentifier(request.Id) || request.CreatedUtc > DateTime.UtcNow ||
                DateTime.UtcNow - request.CreatedUtc > TimeSpan.FromMinutes(2))
                throw new InvalidOperationException("Display trial request expired or invalid");
            File.Delete(Path.Combine(path, "request.json"));
            var temporary = new DisplaySetting(request.Id, false);
            var permanent = new DisplaySetting(request.Id);
            if (permanent.Registered() != request.Original)
                throw new InvalidOperationException("Current mode differs from the saved Windows mode; resolve it in Windows Settings first.");
            var display = temporary.Resolve();
            DisplayEngine.Test(display.Device, DisplaySetting.Decode(request.Desired));
            bool kept = Journal(request.Id).Trial(temporary, permanent, request.Original, request.Desired, () =>
            {
                var timer = Stopwatch.StartNew();
                var span = TimeSpan.FromSeconds(20);
                Publish(path, "ready", "Confirm to keep the display mode.", DateTime.UtcNow + span);
                while (timer.Elapsed < span)
                {
                    if (File.Exists(Path.Combine(path, "cancel"))) return false;
                    if (File.Exists(Path.Combine(path, "confirm"))) return true;
                    Thread.Sleep(100);
                }
                return false;
            });
            Publish(path, "finished", kept ? "Display mode saved and verified." : "Original display mode restored.");
            return 0;
        }
        catch (Exception e)
        {
            Publish(path, "failed", e.Message);
            return 1;
        }
    }
}
