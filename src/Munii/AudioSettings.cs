using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NAudio.CoreAudioApi;

namespace Munii;

internal sealed record AudioTarget(string Endpoint, string? Session, string Name, string Kind)
{
    public string Key => "audio-" + Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new[] { Endpoint, Session, Kind })))).ToLowerInvariant();
}

internal sealed record AudioControl(AudioTarget Target, string Current, double Minimum, double Maximum, double Increment);
internal sealed record AudioEndpoint(string Name, string Description, IReadOnlyList<AudioControl> Controls,
    IReadOnlyList<AudioControl> Sessions);

internal sealed class AudioSetting(AudioTarget target) : ICompareSetting
{
    private const string Folder = "audio-recovery";
    public string Id => target.Key;
    private static string Format(float value) => Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);
    private static string Format(bool value) => value ? "Muted" : "Unmuted";
    private static bool ParseMute(string value) => value switch
    {
        "Muted" => true,
        "Unmuted" => false,
        _ => throw new ArgumentException("Invalid mute state.")
    };

    private T Access<T>(Func<AudioEndpointVolume, T> endpoint, Func<SimpleAudioVolume, T> session)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDevice(target.Endpoint);
        if (device.State != DeviceState.Active)
            throw new InvalidOperationException("The original audio endpoint is unavailable.");
        if (target.Session is null) return endpoint(device.AudioEndpointVolume);
        var sessions = device.AudioSessionManager.Sessions
            ?? throw new InvalidOperationException("Application audio sessions are unavailable.");
        var matches = new List<AudioSessionControl>();
        try
        {
            for (int index = 0; index < sessions.Count; index++)
            {
                var current = sessions[index];
                if (current.GetSessionIdentifier == target.Session &&
                    (int)current.State != 2) matches.Add(current);
                else current.Dispose();
            }
            if (matches.Count != 1)
                throw new InvalidOperationException("The original application audio session is unavailable or ambiguous. Start the app and play audio, then refresh.");
            var control = matches[0].SimpleAudioVolume
                ?? throw new InvalidOperationException("The audio session does not expose volume control.");
            return session(control);
        }
        finally { foreach (var match in matches) match.Dispose(); }
    }

    public string Read() => Access(
        endpoint => target.Kind switch
        {
            "level" => Format(endpoint.MasterVolumeLevel),
            "mute" => Format(endpoint.Mute),
            _ => throw new InvalidOperationException("Unknown endpoint control.")
        },
        session => target.Kind switch
        {
            "level" => Format(session.Volume * 100),
            "mute" => Format(session.Mute),
            _ => throw new InvalidOperationException("Unknown session control.")
        });

    public void WriteExpected(string expected, string value) => Update(expected, value);
    public void Write(string value) => Update(null, value);

    private void Update(string? expected, string value)
    {
        Access(
            endpoint => target.Kind switch
            {
                "mute" => UpdateValue(() => Format(endpoint.Mute), v => endpoint.Mute = ParseMute(v), expected, value),
                "level" => UpdateValue(() => Format(endpoint.MasterVolumeLevel), v =>
                {
                    float level = float.Parse(v, CultureInfo.InvariantCulture);
                    var range = endpoint.VolumeRange;
                    if (!float.IsFinite(level) || level < range.MinDecibels - 0.001f || level > range.MaxDecibels + 0.001f)
                        throw new ArgumentOutOfRangeException(nameof(value));
                    endpoint.MasterVolumeLevel = Math.Clamp(level, range.MinDecibels, range.MaxDecibels);
                }, expected, value),
                _ => throw new InvalidOperationException("Unknown endpoint control.")
            },
            session => target.Kind switch
            {
                "mute" => UpdateValue(() => Format(session.Mute), v => session.Mute = ParseMute(v), expected, value),
                "level" => UpdateValue(() => Format(session.Volume * 100), v =>
                {
                    float level = float.Parse(v, CultureInfo.InvariantCulture);
                    if (!float.IsFinite(level) || level < 0 || level > 100)
                        throw new ArgumentOutOfRangeException(nameof(value));
                    session.Volume = level / 100;
                }, expected, value),
                _ => throw new InvalidOperationException("Unknown session control.")
            });
    }

    private static int UpdateValue(Func<string> read, Action<string> write, string? expected, string desired)
    {
        string original = read();
        if (expected is not null && original != expected)
            throw new InvalidOperationException("The audio setting changed externally. Refresh before applying.");
        if (original == desired) return 0;
        try
        {
            write(desired);
            if (read() != desired)
                throw new InvalidOperationException("The audio driver did not accept the selected level.");
        }
        catch
        {
            // A driver can quantize an otherwise valid level. Revert immediately
            // while the same endpoint/session is open, instead of leaving an
            // unrecognised intermediate value in the durable recovery journal.
            if (read() != original)
            {
                write(original);
                if (read() != original)
                    throw new InvalidOperationException("Audio restoration failed; recovery data retained.");
            }
            throw;
        }
        return 0;
    }

    public SettingEntry Entry => new(this, target.Name + (target.Kind == "mute" ? " mute" :
        target.Session is null ? " level (dB)" : " volume (%)"), "Audio",
        target.Session is null ? "Controls the identified Windows audio endpoint." :
            "Controls one unambiguous application audio session. Restore when its session is available.",
        Path.Combine(Folder, Id), "https://learn.microsoft.com/en-us/windows/win32/coreaudio/core-audio-apis-in-windows-vista",
        "Safe", "Adjusts sound level or mute using Core Audio.");

    public void Remember()
    {
        string directory = Path.Combine(SettingCatalog.Root, Folder, Id);
        Directory.CreateDirectory(directory);
        string filename = Path.Combine(directory, "target.json");
        if (File.Exists(filename)) return;
        string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(target));
            try { File.Move(temporary, filename); }
            catch (IOException) when (File.Exists(filename)) { }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static IReadOnlyList<SettingEntry> Saved()
    {
        var entries = new List<SettingEntry>();
        string directory = Path.Combine(SettingCatalog.Root, Folder);
        if (!Directory.Exists(directory)) return entries;
        foreach (string path in Directory.EnumerateDirectories(directory))
        {
            if (!File.Exists(Path.Combine(path, "pending.json"))) continue;
            try
            {
                var saved = JsonSerializer.Deserialize<AudioTarget>(File.ReadAllText(Path.Combine(path, "target.json")));
                if (saved is not null && !string.IsNullOrWhiteSpace(saved.Endpoint) && (saved.Kind is "level" or "mute") &&
                    Path.GetFileName(path) == saved.Key)
                    entries.Add(new AudioSetting(saved).Entry);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return entries;
    }

    public static IReadOnlyList<AudioEndpoint> Capture()
    {
        using var enumerator = new MMDeviceEnumerator();
        var defaults = new List<string>();
        foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
        {
            try
            {
                if (enumerator.HasDefaultAudioEndpoint(flow, Role.Multimedia))
                {
                    using var item = enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
                    defaults.Add(item.ID);
                }
            }
            catch (COMException) { }
        }
        var devices = new List<AudioEndpoint>();
        foreach (var item in enumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active))
        {
            using var device = item;
            string endpoint = device.ID;
            string name = device.FriendlyName;
            var details = new List<string> { device.DataFlow == DataFlow.Render ? "Playback" : "Recording" };
            if (defaults.Contains(endpoint)) details.Add("Default multimedia endpoint");
            try
            {
                using var client = device.AudioClient;
                var mix = client.MixFormat;
                details.Add($"{mix.SampleRate:N0} Hz · {mix.BitsPerSample} bit · {mix.Channels} channels");
                details.Add($"Audio engine period: {client.DefaultDevicePeriod / 10000d:0.###} ms default · {client.MinimumDevicePeriod / 10000d:0.###} ms minimum");
            }
            catch (Exception e) when (e is COMException or InvalidOperationException) { details.Add("Audio engine format unavailable"); }
            var controls = new List<AudioControl>();
            try
            {
                var volume = device.AudioEndpointVolume;
                details.Add($"Master level: {volume.MasterVolumeLevelScalar:P0}");
                var range = volume.VolumeRange;
                if (range.IncrementDecibels > 0 && float.IsFinite(range.IncrementDecibels))
                    controls.Add(new(new(endpoint, null, name, "level"), Format(volume.MasterVolumeLevel),
                        range.MinDecibels, range.MaxDecibels, range.IncrementDecibels));
                controls.Add(new(new(endpoint, null, name, "mute"), Format(volume.Mute), 0, 1, 1));
            }
            catch (Exception e) when (e is COMException or InvalidOperationException) { details.Add("Endpoint volume unavailable"); }
            try { details.Add($"Instantaneous peak: {device.AudioMeterInformation.MasterPeakValue:P0}"); }
            catch (Exception e) when (e is COMException or InvalidOperationException) { }
            var sessionControls = new List<AudioControl>();
            if (device.DataFlow == DataFlow.Render)
            {
                try
                {
                    var sessions = device.AudioSessionManager.Sessions
                        ?? throw new InvalidOperationException("Application audio sessions are unavailable.");
                    for (int index = 0; index < sessions.Count; index++)
                    {
                        using var session = sessions[index];
                        try
                        {
                            if ((int)session.State == 2 || session.GetProcessID == 0 && !session.IsSystemSoundsSession)
                                continue;
                            string label = session.IsSystemSoundsSession ? "System sounds" : ProcessName(session.GetProcessID);
                            string id = session.GetSessionIdentifier;
                            if (string.IsNullOrWhiteSpace(id) || session.SimpleAudioVolume is null) continue;
                            sessionControls.Add(new(new(endpoint, id, label, "level"), Format(session.SimpleAudioVolume.Volume * 100), 0, 100, 1));
                            sessionControls.Add(new(new(endpoint, id, label, "mute"), Format(session.SimpleAudioVolume.Mute), 0, 1, 1));
                        }
                        catch (Exception e) when (e is COMException or InvalidOperationException) { }
                    }
                }
                catch (Exception e) when (e is COMException or InvalidOperationException) { details.Add("Application sessions unavailable"); }
            }
            devices.Add(new(name, string.Join("\n", details), controls,
                sessionControls.GroupBy(control => control.Target.Key).Where(group => group.Count() == 1).Select(group => group.Single()).ToArray()));
        }
        return devices;
    }

    private static string ProcessName(uint id)
    {
        try { using var process = Process.GetProcessById(checked((int)id)); return process.ProcessName; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException)
        { return $"Process {id}"; }
    }
}
