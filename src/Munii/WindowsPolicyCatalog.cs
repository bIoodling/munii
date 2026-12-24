using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Munii;

internal sealed record PolicyDefinition(string Id, string Name, string Category, string Description,
    string File, string Policy, string Key, string Value, string Source,
    bool EnterpriseOnly = false, int MinimumBuild = 19045, bool SpotlightDependent = false)
{
    public RegistryDwordSetting Setting => new(Id, Key, Value);
}

internal sealed record PolicyState(PolicyDefinition Definition, string? Enabled, string? Disabled, string? Unavailable)
{
    public string Describe(string value) => value == RegistryDwordSetting.Missing ? "Not configured" :
        value == Enabled ? "Policy enabled" : value == Disabled ? "Policy disabled" : RegistryDwordSetting.Display(value);
}

internal static class WindowsPolicyCatalog
{
    private const string Explorer = @"Software\Policies\Microsoft\Windows\Explorer";
    private const string LegacyExplorer = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    private const string Content = @"Software\Policies\Microsoft\Windows\CloudContent";
    private const string Notifications = @"Software\Policies\Microsoft\Windows\CurrentVersion\PushNotifications";
    private const string ExperienceUrl = "https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-experience";
    private const string ExplorerUrl = "https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-windowsexplorer";
    private const string TaskbarUrl = "https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-taskbar";
    private const string StartUrl = "https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-startmenu";
    private const string WpnUrl = "https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-wpn";

    private static readonly IReadOnlyList<PolicyDefinition> Curated =
    [
        new("policy-search-history", "Explorer search suggestions", "Privacy", "Stops File Explorer suggesting and storing past search text. Search remains available.", "WindowsExplorer.admx", "DisableSearchBoxSuggestions", Explorer, "DisableSearchBoxSuggestions", ExplorerUrl),
        new("policy-literal-sort", "Literal filename sorting", "Explorer", "Uses digit-by-digit sorting instead of numeric filename sorting.", "WindowsExplorer.admx", "NoStrCmpLogical", LegacyExplorer, "NoStrCmpLogical", ExplorerUrl),
        new("policy-recent-programs", "Start program tracking", "Privacy", "Disables usage tracking for personalized Start menus and frequent program suggestions.", "StartMenu.admx", "NoInstrumentation", LegacyExplorer, "NoInstrumentation", StartUrl),
        new("policy-remote-jumps", "Remote Jump List history", "Privacy", "Stops tracking remotely opened files in Jump Lists. Pinned remote items remain.", "Taskbar.admx", "NoRemoteDestinations", Explorer, "NoRemoteDestinations", TaskbarUrl),
        new("policy-feature-ads", "Feature advertisement balloons", "Notifications", "Suppresses supported notification balloons tagged as feature advertisements.", "Taskbar.admx", "NoBalloonFeatureAdvertisements", Explorer, "NoBalloonFeatureAdvertisements", TaskbarUrl),
        new("policy-single-taskbar", "Single-display taskbar", "Taskbar", "Prevents taskbars from appearing on more than one monitor.", "Taskbar.admx", "TaskbarNoMultimon", Explorer, "TaskbarNoMultimon", TaskbarUrl),
        new("policy-taskbar-thumbnails", "Taskbar thumbnail previews", "Taskbar", "Uses standard text tooltips in place of supported taskbar thumbnails.", "Taskbar.admx", "TaskbarNoThumbnail", Explorer, "TaskbarNoThumbnail", TaskbarUrl),
        new("policy-lock-toast", "Lock-screen app notifications", "Notifications", "Suppresses application toast messages on the lock screen; normal app notifications remain available.", "WPN.admx", "NoLockScreenToastNotification", Notifications, "NoToastApplicationNotificationOnLockScreen", WpnUrl),
        new("policy-app-toast", "Application toast notifications", "Notifications", "Suppresses app toast messages. Important app alerts could be missed.", "WPN.admx", "NoToastNotification", Notifications, "NoToastApplicationNotification", WpnUrl),
        new("policy-tailored", "Tailored recommendations", "Privacy", "Prevents use of diagnostic data to personalize Windows recommendations.", "CloudContent.admx", "DisableTailoredExperiencesWithDiagnosticData", Content, "DisableTailoredExperiencesWithDiagnosticData", ExperienceUrl, SpotlightDependent: true),
        new("policy-third-party", "Third-party Spotlight suggestions", "Privacy", "Stops third-party app and content suggestions within Windows Spotlight.", "CloudContent.admx", "DisableThirdPartySuggestions", Content, "DisableThirdPartySuggestions", ExperienceUrl, SpotlightDependent: true),
        new("policy-spotlight-settings", "Settings suggestions", "Privacy", "Blocks Spotlight recommendations inside Windows Settings.", "CloudContent.admx", "DisableWindowsSpotlightOnSettings", Content, "DisableWindowsSpotlightOnSettings", ExperienceUrl, EnterpriseOnly: true),
        new("policy-spotlight-welcome", "Windows welcome experience", "Privacy", "Stops supported post-update Spotlight welcome screens.", "CloudContent.admx", "DisableWindowsSpotlightWindowsWelcomeExperience", Content, "DisableWindowsSpotlightWindowsWelcomeExperience", ExperienceUrl, EnterpriseOnly: true, SpotlightDependent: true),
        new("policy-spotlight-desktop", "Spotlight desktop collection", "Privacy", "Removes the Spotlight collection background choice in Personalization.", "CloudContent.admx", "DisableSpotlightCollectionOnDesktop", Content, "DisableSpotlightCollectionOnDesktop", ExperienceUrl, EnterpriseOnly: true, MinimumBuild: 22000),
        new("policy-spotlight-notifications", "Spotlight notification suggestions", "Privacy", "Stops Spotlight app and feature suggestions in Action Center.", "CloudContent.admx", "DisableWindowsSpotlightOnActionCenter", Content, "DisableWindowsSpotlightOnActionCenter", ExperienceUrl, EnterpriseOnly: true, SpotlightDependent: true)
    ];

    private static readonly Lazy<IReadOnlyList<PolicyDefinition>> Catalog = new(() =>
        Curated.Concat(ExtendedWindowsPolicies.Discover()).DistinctBy(item => (item.Key.ToUpperInvariant(), item.Value.ToUpperInvariant())).ToArray());
    public static IReadOnlyList<PolicyDefinition> Definitions => Catalog.Value;

    public static bool SupportedEdition(string? edition, bool enterpriseOnly)
    {
        if (edition is null) return false;
        bool enterprise = edition.StartsWith("Enterprise", StringComparison.OrdinalIgnoreCase) ||
            edition.StartsWith("Education", StringComparison.OrdinalIgnoreCase) ||
            edition.StartsWith("IoTEnterprise", StringComparison.OrdinalIgnoreCase);
        return enterprise || (!enterpriseOnly && edition.StartsWith("Professional", StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<PolicyState> Discover()
    {
        string? edition = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionID", null) as string;
        var result = new List<PolicyState>();
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "PolicyDefinitions");
        foreach (var definition in Definitions)
        {
            if (!SupportedEdition(edition, definition.EnterpriseOnly) || Environment.OSVersion.Version.Build < definition.MinimumBuild)
            {
                result.Add(new(definition, null, null, "This Windows edition or build is outside the documented client support scope."));
                continue;
            }
            if (definition.SpotlightDependent)
            {
                var overarching = Registry.GetValue(@"HKEY_CURRENT_USER\" + Content, "DisableWindowsSpotlightFeatures", null);
                if (overarching is int value && value == 1)
                {
                    result.Add(new(definition, null, null, "The overarching Windows Spotlight policy already disables this feature."));
                    continue;
                }
            }
            try
            {
                var file = Path.Combine(directory, definition.File);
                using var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                result.Add(Resolve(definition, XDocument.Load(reader)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException)
            {
                result.Add(new(definition, null, null, "Installed administrative template unavailable."));
            }
        }
        return result;
    }

    internal static PolicyState Resolve(PolicyDefinition definition, XDocument doc)
    {
        XNamespace ns = doc.Root?.Name.Namespace ?? XNamespace.None;
        var policy = doc.Descendants(ns + "policy").SingleOrDefault(p => (string?)p.Attribute("name") == definition.Policy);
        if (policy is null || (string?)policy.Attribute("class") is not ("User" or "Both") ||
            !string.Equals((string?)policy.Attribute("key"), definition.Key, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals((string?)policy.Attribute("valueName"), definition.Value, StringComparison.OrdinalIgnoreCase) ||
            policy.Element(ns + "elements") is not null)
            return new(definition, null, null, "Installed template mapping differs or requires additional parameters.");
        string? enabled = ParseValue(policy.Element(ns + "enabledValue"), ns);
        string? disabled = ParseValue(policy.Element(ns + "disabledValue"), ns);
        if (enabled is null || enabled == disabled || (policy.Element(ns + "disabledValue") is not null && disabled is null))
            return new(definition, null, null, "Installed template does not define a supported simple DWORD policy.");
        return new(definition, enabled, disabled ?? RegistryDwordSetting.Missing, null);
    }

    private static string? ParseValue(XElement? node, XNamespace ns)
    {
        if (node?.Element(ns + "delete") is not null) return RegistryDwordSetting.Missing;
        return uint.TryParse((string?)node?.Element(ns + "decimal")?.Attribute("value"),
            NumberStyles.None, CultureInfo.InvariantCulture, out uint value)
            ? RegistryDwordSetting.Encode(value) : null;
    }
}
