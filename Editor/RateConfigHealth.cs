using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;

namespace Wagenheimer.RateControl.Editor
{
    internal enum HealthSeverity { Info, Warning, Error }

    internal enum HealthArea { Stores, MoreGames, Timing, Scenes, Dialog, Storage, Automation }

    /// <summary>One problem (or tip) found in a <see cref="RateConfig"/>, with an optional one-click fix.</summary>
    internal sealed class HealthIssue
    {
        public HealthArea Area;
        public HealthSeverity Severity;
        public string Title;
        public string Detail;
        public string FixLabel;
        public Action<RateConfig> Fix;

        /// <summary>The fix only fills in or tidies a value: "Fix all" may run it without asking.</summary>
        public bool SafeFix;

        public string Key => $"{Area}|{Severity}|{Title}|{Detail}|{FixLabel}";
    }

    internal enum StorePlatform { Android, iOS, MacOS, Windows, Linux }

    /// <summary>What the rate button does on one platform with the current config.</summary>
    internal readonly struct PlatformStatus
    {
        public readonly bool Enabled;
        public readonly bool Ready;
        public readonly string Summary;
        public readonly string ReviewUrl;

        public PlatformStatus(bool enabled, bool ready, string summary, string reviewUrl)
        {
            Enabled = enabled;
            Ready = ready;
            Summary = summary;
            ReviewUrl = reviewUrl;
        }
    }

    /// <summary>
    /// Single checker for a <see cref="RateConfig"/>, shared by the inspector, the Setup &amp; Checklist window and the
    /// build validator, so every screen reports the same problems with the same fixes.
    /// </summary>
    internal static partial class RateConfigHealth
    {
        public static List<HealthIssue> Check(RateConfig cfg) => Check(cfg, EditorUserBuildSettings.activeBuildTarget);

        public static List<HealthIssue> Check(RateConfig cfg, BuildTarget target)
        {
            var list = new List<HealthIssue>();
            if (cfg == null) return list;

            CheckStores(cfg, target, list);
            CheckMoreGames(cfg, target, list);
            CheckTiming(cfg, list);
            CheckScenes(cfg, list);
            CheckDialog(cfg, list);
            CheckStorage(cfg, list);
            CheckAutomation(cfg, list);

            // OrderBy is stable: issues keep their area order inside each severity.
            return list.OrderByDescending(i => i.Severity).ToList();
        }

        public static void ApplyFix(RateConfig cfg, HealthIssue issue)
        {
            if (cfg == null || issue?.Fix == null) return;
            Undo.RecordObject(cfg, "Rate Control: " + issue.FixLabel);
            issue.Fix(cfg);
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssetIfDirty(cfg);
        }

        public static string AreaTitle(HealthArea area) => area switch
        {
            HealthArea.Stores     => "Where Players Rate",
            HealthArea.MoreGames  => "More Games",
            HealthArea.Timing     => "When It Asks",
            HealthArea.Scenes     => "Where It Can Appear",
            HealthArea.Dialog     => "Rate Dialog",
            HealthArea.Storage    => "Saved State",
            HealthArea.Automation => "Automation & Debug",
            _ => area.ToString()
        };

        // ── Platforms ─────────────────────────────────────────────────────────────

        public static bool IsActive(StorePlatform p, BuildTarget t) => p switch
        {
            StorePlatform.Android => t == BuildTarget.Android,
            StorePlatform.iOS     => t == BuildTarget.iOS,
            StorePlatform.MacOS   => t == BuildTarget.StandaloneOSX,
            StorePlatform.Windows => t == BuildTarget.StandaloneWindows || t == BuildTarget.StandaloneWindows64,
            StorePlatform.Linux   => t == BuildTarget.StandaloneLinux64,
            _ => false
        };

        /// <summary>Mirrors <c>DefaultRateStoreOpener</c>: what opens when the player taps Rate on <paramref name="p"/>.</summary>
        public static PlatformStatus Describe(RateConfig cfg, StorePlatform p)
        {
            switch (p)
            {
                case StorePlatform.Android:
                {
                    var id = cfg.ResolvedAndroidId;
                    return new PlatformStatus(true, !string.IsNullOrEmpty(id),
                        "Google Play in-app review (Amazon detected automatically)",
                        string.IsNullOrEmpty(id) ? null : $"https://play.google.com/store/apps/details?id={id}");
                }
                case StorePlatform.iOS:
                {
                    bool ok = IsNumeric(cfg.iOSAppId);
                    return new PlatformStatus(true, ok,
                        ok ? "Native review popup, App Store link as fallback" : "Native review popup only: fallback link needs the iOS App Id",
                        ok ? $"https://apps.apple.com/app/id{cfg.iOSAppId.Trim()}?action=write-review" : null);
                }
                case StorePlatform.MacOS:
                    return cfg.MacOs switch
                    {
                        MacOsChannel.MacAppStore => new PlatformStatus(true, IsNumeric(cfg.MacAppStoreId), "Mac App Store review page",
                            IsNumeric(cfg.MacAppStoreId) ? $"https://apps.apple.com/app/id{cfg.MacAppStoreId.Trim()}?action=write-review" : null),
                        MacOsChannel.Steam => SteamStatus(cfg),
                        MacOsChannel.MacGameStore => new PlatformStatus(true, IsUrl(cfg.MacGameStoreUrl), "MacGameStore product page",
                            IsUrl(cfg.MacGameStoreUrl) ? cfg.MacGameStoreUrl.Trim() : null),
                        _ => new PlatformStatus(false, false, "Off: the rate prompt never shows on macOS", null)
                    };
                case StorePlatform.Windows:
                    return cfg.Windows == StandaloneChannel.Steam ? SteamStatus(cfg)
                        : new PlatformStatus(false, false, "Off: the rate prompt never shows on Windows", null);
                case StorePlatform.Linux:
                    return cfg.Linux == StandaloneChannel.Steam ? SteamStatus(cfg)
                        : new PlatformStatus(false, false, "Off: the rate prompt never shows on Linux", null);
                default:
                    return new PlatformStatus(false, false, "", null);
            }
        }

        private static PlatformStatus SteamStatus(RateConfig cfg) =>
            new PlatformStatus(true, IsNumeric(cfg.SteamAppId), "Steam reviews page",
                IsNumeric(cfg.SteamAppId) ? cfg.ResolvedSteamUrl : null);

        private static void CheckStores(RateConfig cfg, BuildTarget target, List<HealthIssue> list)
        {
            CheckAndroid(cfg, target, list);
            CheckIos(cfg, target, list);
            CheckMac(cfg, target, list);
            CheckStandalone(cfg, target, list, StorePlatform.Windows, cfg.Windows, c => c.Windows = StandaloneChannel.Steam);
            CheckStandalone(cfg, target, list, StorePlatform.Linux, cfg.Linux, c => c.Linux = StandaloneChannel.Steam);

            if (!string.IsNullOrWhiteSpace(cfg.SteamAppId) && !IsNumeric(cfg.SteamAppId))
            {
                var digits = ExtractNumber(cfg.SteamAppId, @"/app/(\d+)");
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Stores, Severity = HealthSeverity.Error,
                    Title = "Steam App Id is not a number",
                    Detail = $"'{cfg.SteamAppId}' must be the numeric app id (e.g. 1199780 from store.steampowered.com/app/1199780).",
                    FixLabel = digits != null ? $"Use {digits}" : null,
                    Fix = digits != null ? c => c.SteamAppId = digits : null,
                    SafeFix = true
                });
            }
        }

        private static void CheckAndroid(RateConfig cfg, BuildTarget target, List<HealthIssue> list)
        {
            var player = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            var custom = cfg.AndroidPackageId?.Trim();
            if (string.IsNullOrEmpty(custom) || string.IsNullOrEmpty(player) || custom == player) return;

            list.Add(new HealthIssue
            {
                Area = HealthArea.Stores,
                Severity = IsActive(StorePlatform.Android, target) ? HealthSeverity.Warning : HealthSeverity.Info,
                Title = "Android Package Id differs from Player Settings",
                Detail = $"RateConfig opens '{custom}' but the app is built as '{player}'. Players would rate a different app.",
                FixLabel = $"Use {player}",
                Fix = c => c.AndroidPackageId = player,
                SafeFix = true
            });
        }

        private static void CheckIos(RateConfig cfg, BuildTarget target, List<HealthIssue> list)
        {
            bool active = IsActive(StorePlatform.iOS, target);
            var id = cfg.iOSAppId?.Trim();
            if (string.IsNullOrEmpty(id))
            {
                bool canCopy = IsNumeric(cfg.MacAppStoreId);
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Stores,
                    Severity = active ? HealthSeverity.Error : HealthSeverity.Info,
                    Title = active ? "iOS App Id is empty (iOS is the active target)" : "iOS App Id is empty",
                    Detail = "iOS shows the native review popup, but when Apple does not show it the fallback App Store link " +
                             "needs the numeric Apple ID (App Store Connect > App Information > Apple ID)." +
                             (active ? "" : " Needed only if you ship on iOS."),
                    FixLabel = canCopy ? "Copy Mac App Store Id" : null,
                    Fix = canCopy ? c => c.iOSAppId = c.MacAppStoreId.Trim() : null,
                    SafeFix = true
                });
            }
            else if (!IsNumeric(id))
            {
                var digits = ExtractNumber(id, @"id(\d+)");
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Stores, Severity = HealthSeverity.Error,
                    Title = "iOS App Id is not a number",
                    Detail = $"'{id}' must be the numeric Apple ID (e.g. 1519807666), not the bundle id or a URL.",
                    FixLabel = digits != null ? $"Use {digits}" : null,
                    Fix = digits != null ? c => c.iOSAppId = digits : null,
                    SafeFix = true
                });
            }
        }

        private static void CheckMac(RateConfig cfg, BuildTarget target, List<HealthIssue> list)
        {
            bool active = IsActive(StorePlatform.MacOS, target);
            var missing = active ? HealthSeverity.Error : HealthSeverity.Warning;
            switch (cfg.MacOs)
            {
                case MacOsChannel.None when active:
                    list.Add(OffOnActiveTarget(cfg, "macOS", c => c.MacOs = MacOsChannel.Steam,
                        IsNumeric(cfg.MacAppStoreId) ? (Action<RateConfig>)(c => c.MacOs = MacOsChannel.MacAppStore) : null));
                    break;
                case MacOsChannel.MacAppStore when !IsNumeric(cfg.MacAppStoreId):
                {
                    bool canCopy = IsNumeric(cfg.iOSAppId);
                    list.Add(new HealthIssue
                    {
                        Area = HealthArea.Stores, Severity = missing,
                        Title = "macOS uses the Mac App Store but Mac App Store Id is empty",
                        Detail = "The review link opens apps.apple.com/app/id{Mac App Store Id}. With a universal purchase it is the same as the iOS App Id.",
                        FixLabel = canCopy ? $"Copy iOS App Id ({cfg.iOSAppId.Trim()})" : null,
                        Fix = canCopy ? c => c.MacAppStoreId = c.iOSAppId.Trim() : null,
                        SafeFix = true
                    });
                    break;
                }
                case MacOsChannel.Steam when string.IsNullOrWhiteSpace(cfg.SteamAppId):
                    list.Add(MissingSteamId("macOS", missing));
                    break;
                case MacOsChannel.MacGameStore when !IsUrl(cfg.MacGameStoreUrl):
                    list.Add(new HealthIssue
                    {
                        Area = HealthArea.Stores, Severity = missing,
                        Title = "macOS uses MacGameStore but the product URL is missing",
                        Detail = string.IsNullOrWhiteSpace(cfg.MacGameStoreUrl)
                            ? "Without MacGameStore URL the Rate button opens the MacGameStore home page, not your game."
                            : $"'{cfg.MacGameStoreUrl}' is not a web address (https://...).",
                        FixLabel = NeedsScheme(cfg.MacGameStoreUrl) ? "Add https://" : null,
                        Fix = NeedsScheme(cfg.MacGameStoreUrl) ? c => c.MacGameStoreUrl = "https://" + c.MacGameStoreUrl.Trim() : null,
                        SafeFix = true
                    });
                    break;
            }
        }

        private static void CheckStandalone(RateConfig cfg, BuildTarget target, List<HealthIssue> list,
                                            StorePlatform p, StandaloneChannel channel, Action<RateConfig> useSteam)
        {
            bool active = IsActive(p, target);
            if (channel == StandaloneChannel.None && active)
                list.Add(OffOnActiveTarget(cfg, p.ToString(), useSteam, null));
            else if (channel == StandaloneChannel.Steam && string.IsNullOrWhiteSpace(cfg.SteamAppId))
                list.Add(MissingSteamId(p.ToString(), active ? HealthSeverity.Error : HealthSeverity.Warning));
        }

        private static HealthIssue OffOnActiveTarget(RateConfig cfg, string platform, Action<RateConfig> useSteam, Action<RateConfig> useMas)
        {
            bool hasSteam = IsNumeric(cfg.SteamAppId);
            return new HealthIssue
            {
                Area = HealthArea.Stores, Severity = HealthSeverity.Warning,
                Title = $"Rating is off on {platform}, the active build target",
                Detail = $"The {platform} channel is None, so this build never asks for a rating. Fine for itch.io or a " +
                         "direct download; pick the store you ship on otherwise.",
                FixLabel = hasSteam ? "Use Steam" : useMas != null ? "Use Mac App Store" : null,
                Fix = hasSteam ? useSteam : useMas
            };
        }

        private static HealthIssue MissingSteamId(string platform, HealthSeverity severity) => new HealthIssue
        {
            Area = HealthArea.Stores, Severity = severity,
            Title = $"{platform} uses Steam but Steam App Id is empty",
            Detail = "The Rate button would open store.steampowered.com/app//reviews. Type the numeric app id from the Steamworks dashboard, " +
                     "or use Sync from GameConfig."
        };

        // ── Small helpers ─────────────────────────────────────────────────────────

        internal static bool IsNumeric(string s) => !string.IsNullOrWhiteSpace(s) && s.Trim().All(char.IsDigit);

        internal static bool IsUrl(string s) =>
            !string.IsNullOrWhiteSpace(s) &&
            (s.Trim().StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
             s.Trim().StartsWith("http://", StringComparison.OrdinalIgnoreCase));

        private static bool NeedsScheme(string s) => !string.IsNullOrWhiteSpace(s) && !IsUrl(s) && s.Contains('.') && !s.Contains("://");

        private static string ExtractNumber(string s, string pattern)
        {
            var m = Regex.Match(s ?? "", pattern, RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
            var digits = Regex.Match(s ?? "", @"\d{5,}");
            return digits.Success ? digits.Value : null;
        }
    }
}
