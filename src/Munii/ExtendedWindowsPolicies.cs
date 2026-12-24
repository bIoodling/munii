using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Munii;

internal static class ExtendedWindowsPolicies
{
    private sealed record Candidate(string File, string Name, string Label, string Category, string Description, bool EnterpriseOnly = false);
    private static readonly Candidate[] Candidates =
    [
        new("WindowsExplorer.admx", "DisableThumbnails", "File thumbnail generation", "Explorer", "Suppresses thumbnail generation in File Explorer."),
        new("WindowsExplorer.admx", "DisableThumbnailsOnNetworkFolders", "Network folder thumbnails", "Explorer", "Suppresses thumbnail generation on network folders."),
        new("WindowsExplorer.admx", "DisableThumbsDBOnNetworkFolders", "Network thumbnail cache", "Explorer", "Disables thumbnail database caching on shared folders."),
        new("WindowsExplorer.admx", "NoThumbnailCache", "File thumbnail cache", "Explorer", "Controls whether Explorer caches thumbnail images."),
        new("WindowsExplorer.admx", "NoRecentDocsHistory", "Recent document history", "Privacy", "Prevents tracking recently opened documents."),
        new("WindowsExplorer.admx", "ClearRecentDocsOnExit", "Clear document history at sign-out", "Privacy", "Clears recent document history when the user signs out."),
        new("WindowsExplorer.admx", "NoRecentDocsNetHood", "Recent network locations", "Privacy", "Prevents adding recently used network folders to the Network Locations list."),
        new("WindowsExplorer.admx", "NoInternetOpenWith", "Internet Open With search", "Privacy", "Controls whether Explorer offers to search the internet for compatible applications."),
        new("WindowsExplorer.admx", "NoFolderOptions", "Folder Options visibility", "Explorer", "Controls access to Explorer Folder Options."),
        new("WindowsExplorer.admx", "NoNewAppAlert", "New application association notifications", "Notifications", "Controls notifications when new file handlers are installed."),
        new("StartMenu.admx", "NoRecentDocsHistory", "Recent file tracking", "Privacy", "Controls collection of recently accessed files."),
        new("StartMenu.admx", "ClearRecentDocsOnExit", "Clear recent files on exit", "Privacy", "Clears recent documents when the user signs out."),
        new("StartMenu.admx", "NoRecentDocsMenu", "Recent documents menu", "Start", "Controls whether recent documents appear in the Start menu."),
        new("StartMenu.admx", "NoStartMenuMFUprogramsList", "Frequently used programs", "Start", "Controls the frequently used applications list."),
        new("StartMenu.admx", "NoStartMenuPinnedList", "Pinned Start applications", "Start", "Controls Start pinned application visibility."),
        new("StartMenu.admx", "NoPinningToDestinations", "Jump List pinning", "Taskbar", "Controls whether destinations can be pinned to Jump Lists."),
        new("StartMenu.admx", "NoRecentDocsMenu", "Recent document menu", "Start", "Controls recent document menu visibility."),
        new("Taskbar.admx", "TaskbarNoNotification", "Notification area visibility", "Taskbar", "Controls notification area visibility; important tray indicators may be hidden."),
        new("Taskbar.admx", "NoAutoTrayNotify", "Notification icon auto-hide", "Taskbar", "Controls automatic hiding of notification icons."),
        new("Taskbar.admx", "NoTrayContextMenu", "Taskbar context menus", "Taskbar", "Controls whether taskbar context menus are accessible."),
        new("Taskbar.admx", "NoPinningToTaskbar", "Taskbar application pinning", "Taskbar", "Controls the ability to pin programs to the taskbar."),
        new("Taskbar.admx", "NoPinningStoreToTaskbar", "Store taskbar pinning", "Taskbar", "Controls default Microsoft Store taskbar pinning."),
        new("Taskbar.admx", "TaskbarNoPinnedList", "Pinned taskbar programs", "Taskbar", "Controls taskbar pinned program visibility."),
        new("Taskbar.admx", "NoToolbarsOnTaskbar", "Taskbar toolbars", "Taskbar", "Controls whether taskbar toolbars are displayed."),
        new("Taskbar.admx", "NoTaskGrouping", "Taskbar grouping", "Taskbar", "Controls grouping of supported classic taskbar buttons."),
        new("CloudContent.admx", "DisableWindowsSpotlightFeatures", "Windows Spotlight features", "Privacy", "Disables supported Windows Spotlight experience features.", true),
        new("CloudContent.admx", "DisableWindowsSpotlightOnLockScreen", "Lock-screen Spotlight content", "Privacy", "Prevents automatic Spotlight content on the lock screen.", true),
        new("CloudContent.admx", "DisableWindowsConsumerFeatures", "Consumer experience suggestions", "Privacy", "Controls provision of supported consumer experiences.", true),
        new("CloudContent.admx", "DisableSoftLanding", "Windows tips", "Privacy", "Controls supported Windows tips and suggestions.", true),
        new("Search.admx", "DisableSearchBoxSuggestions", "Search suggestions", "Privacy", "Prevents supported Explorer search suggestions and history."),
        new("WPN.admx", "NoTileNotification", "Tile updates", "Notifications", "Controls live tile notifications where the experience exists."),
        new("WPN.admx", "NoBadgeNotification", "Notification badges", "Notifications", "Controls application notification badge updates.")
    ];

    public static IEnumerable<PolicyDefinition> Discover()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "PolicyDefinitions");
        var result = new List<PolicyDefinition>();
        foreach (var group in Candidates.GroupBy(c => c.File))
        {
            try
            {
                using var reader = XmlReader.Create(Path.Combine(directory, group.Key),
                    new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                var doc = XDocument.Load(reader);
                var ns = doc.Root?.Name.Namespace ?? XNamespace.None;
                var policies = doc.Descendants(ns + "policy").ToLookup(p => (string?)p.Attribute("name"), StringComparer.OrdinalIgnoreCase);
                foreach (var candidate in group)
                {
                    var policy = policies[candidate.Name].FirstOrDefault();
                    if (policy is null || (string?)policy.Attribute("class") is not ("User" or "Both")) continue;
                    string? key = (string?)policy.Attribute("key");
                    string? value = (string?)policy.Attribute("valueName");
                    if (string.IsNullOrEmpty(value) || string.IsNullOrEmpty(key)) continue;
                    if (!key.StartsWith(@"Software\Policies\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase) &&
                        !key.StartsWith(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", StringComparison.OrdinalIgnoreCase)) continue;
                    var definition = new PolicyDefinition("admx-" + Path.GetFileNameWithoutExtension(candidate.File).ToLowerInvariant() +
                        "-" + candidate.Name.ToLowerInvariant(), candidate.Label, candidate.Category, candidate.Description,
                        candidate.File, (string)policy.Attribute("name")!, key, value,
                        "https://learn.microsoft.com/en-us/windows/client-management/mdm/", candidate.EnterpriseOnly);
                    if (WindowsPolicyCatalog.Resolve(definition, doc).Unavailable is null)
                        result.Add(definition);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException) { }
        }
        return result;
    }
}
