using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Wagenheimer.RateControl.Editor
{
    // More Games, prompt timing, scenes, dialog, saved state and automation checks.
    internal static partial class RateConfigHealth
    {
        private const string DefaultConfigPath = "Assets/Resources/RateConfig.asset";
        private const string DefaultDialogPath = "Assets/Resources/RateDialog.prefab";

        // ── More Games ────────────────────────────────────────────────────────────

        /// <summary>Mirrors <c>DefaultRateStoreOpener.BuildMoreGamesUrl</c> for <paramref name="p"/> (Google Play install).</summary>
        public static string MoreGamesUrlFor(RateConfig cfg, StorePlatform p)
        {
            string Or(string value, string url) => string.IsNullOrWhiteSpace(value) ? cfg.MoreGamesUrl : url;
            switch (p)
            {
                case StorePlatform.Android:
                    return Or(cfg.MoreGamesGoogleDeveloperName, $"https://play.google.com/store/apps/developer?id={cfg.MoreGamesGoogleDeveloperName}");
                case StorePlatform.iOS:
                    return Or(cfg.MoreGamesAppleDeveloperId, $"https://apps.apple.com/developer/id{cfg.MoreGamesAppleDeveloperId}");
                case StorePlatform.MacOS:
                    return cfg.MacOs switch
                    {
                        MacOsChannel.MacAppStore => Or(cfg.MoreGamesAppleDeveloperId, $"https://apps.apple.com/mac/developer/id{cfg.MoreGamesAppleDeveloperId}"),
                        MacOsChannel.Steam => Or(cfg.MoreGamesSteamDeveloperSlug, $"https://store.steampowered.com/developer/{cfg.MoreGamesSteamDeveloperSlug}"),
                        MacOsChannel.MacGameStore => Or(cfg.MoreGamesMacGameStoreUrl, cfg.MoreGamesMacGameStoreUrl),
                        _ => cfg.MoreGamesUrl
                    };
                case StorePlatform.Windows:
                    return cfg.Windows == StandaloneChannel.Steam
                        ? Or(cfg.MoreGamesSteamDeveloperSlug, $"https://store.steampowered.com/developer/{cfg.MoreGamesSteamDeveloperSlug}")
                        : cfg.MoreGamesUrl;
                case StorePlatform.Linux:
                    return cfg.Linux == StandaloneChannel.Steam
                        ? Or(cfg.MoreGamesSteamDeveloperSlug, $"https://store.steampowered.com/developer/{cfg.MoreGamesSteamDeveloperSlug}")
                        : cfg.MoreGamesUrl;
                default:
                    return cfg.MoreGamesUrl;
            }
        }

        private static void CheckMoreGames(RateConfig cfg, BuildTarget target, List<HealthIssue> list)
        {
            var apple = cfg.MoreGamesAppleDeveloperId?.Trim();
            if (!string.IsNullOrEmpty(apple) && !IsNumeric(apple))
            {
                var digits = ExtractNumber(apple, @"id(\d+)");
                list.Add(new HealthIssue
                {
                    Area = HealthArea.MoreGames, Severity = HealthSeverity.Error,
                    Title = "Apple Developer Id is not a number",
                    Detail = $"'{apple}' must be the number after /developer/.../id in your App Store developer page URL, not a name or bundle id.",
                    FixLabel = digits != null ? $"Use {digits}" : null,
                    Fix = digits != null ? c => c.MoreGamesAppleDeveloperId = digits : null,
                    SafeFix = true
                });
            }

            var slug = cfg.MoreGamesSteamDeveloperSlug?.Trim();
            if (!string.IsNullOrEmpty(slug) && (slug.Contains("/") || slug.Contains(".")))
            {
                var m = Regex.Match(slug, @"/(?:developer|publisher|curator)/([^/?#]+)", RegexOptions.IgnoreCase);
                list.Add(new HealthIssue
                {
                    Area = HealthArea.MoreGames, Severity = HealthSeverity.Warning,
                    Title = "Steam developer slug looks like a URL",
                    Detail = $"Type only the part after /developer/, e.g. 'greensaucegames', not '{slug}'.",
                    FixLabel = m.Success ? $"Use {m.Groups[1].Value}" : null,
                    Fix = m.Success ? c => c.MoreGamesSteamDeveloperSlug = m.Groups[1].Value : null,
                    SafeFix = true
                });
            }

            var google = cfg.MoreGamesGoogleDeveloperName?.Trim();
            if (!string.IsNullOrEmpty(google) && google.Contains("://"))
            {
                var m = Regex.Match(google, @"[?&]id=([^&#]+)");
                var name = m.Success ? Uri.UnescapeDataString(m.Groups[1].Value.Replace('+', ' ')) : null;
                list.Add(new HealthIssue
                {
                    Area = HealthArea.MoreGames, Severity = HealthSeverity.Warning,
                    Title = "Google Play developer name looks like a URL",
                    Detail = "Type the developer name exactly as Google Play shows it, not the page address.",
                    FixLabel = name != null ? $"Use \"{name}\"" : null,
                    Fix = name != null ? c => c.MoreGamesGoogleDeveloperName = name : null,
                    SafeFix = true
                });
            }

            AddUrlCheck(list, "More Games fallback URL", cfg.MoreGamesUrl, c => c.MoreGamesUrl = "https://" + c.MoreGamesUrl.Trim());
            AddUrlCheck(list, "MacGameStore catalog URL", cfg.MoreGamesMacGameStoreUrl,
                c => c.MoreGamesMacGameStoreUrl = "https://" + c.MoreGamesMacGameStoreUrl.Trim());

            bool usesButton = UsesShowMoreGames();
            foreach (MoreGamesStore store in Enum.GetValues(typeof(MoreGamesStore)))
            {
                var usedOn = MoreGamesUsedOn(cfg, store, target);
                if (usedOn == null || !string.IsNullOrWhiteSpace(MoreGamesValue(cfg, store)) || IsUrl(cfg.MoreGamesUrl)) continue;
                bool findable = store != MoreGamesStore.MacGameStore && store != MoreGamesStore.WindowsStore;
                list.Add(new HealthIssue
                {
                    Area = HealthArea.MoreGames,
                    Severity = usesButton ? HealthSeverity.Warning : HealthSeverity.Info,
                    Title = $"More Games has no {MoreGamesStoreName(store)} page ({usedOn})",
                    Detail = (usesButton ? "Your code calls ShowMoreGames(), but on " : "If the game gets a More Games button, on ") +
                             $"{usedOn} it would open nothing: no {MoreGamesStoreName(store)} developer page and no fallback URL." +
                             (findable ? " Find Online looks it up from your published game." : ""),
                    FixLabel = findable ? "Find Online" : null,
                    Fix = findable ? RateStoreLookup.FillEmpty : null
                });
            }
        }

        internal enum MoreGamesStore { GooglePlay, AppStore, MacGameStore, WindowsStore, Steam }

        internal static string MoreGamesStoreName(MoreGamesStore s) => s switch
        {
            MoreGamesStore.GooglePlay => "Google Play",
            MoreGamesStore.AppStore => "App Store",
            MoreGamesStore.MacGameStore => "MacGameStore",
            MoreGamesStore.WindowsStore => "Windows Store",
            _ => "Steam"
        };

        internal static string MoreGamesValue(RateConfig c, MoreGamesStore s) => s switch
        {
            MoreGamesStore.GooglePlay => c.MoreGamesGoogleDeveloperName,
            MoreGamesStore.AppStore => c.MoreGamesAppleDeveloperId,
            MoreGamesStore.MacGameStore => c.MoreGamesMacGameStoreUrl,
            MoreGamesStore.WindowsStore => c.MoreGamesWindowsPublisherName,
            _ => c.MoreGamesSteamDeveloperSlug
        };

        /// <summary>Where the game ships through this store (e.g. "iOS, Mac App Store"), or null when it does not use it.</summary>
        internal static string MoreGamesUsedOn(RateConfig c, MoreGamesStore s, BuildTarget target)
        {
            var on = new List<string>();
            switch (s)
            {
                case MoreGamesStore.GooglePlay:
                    if (target == BuildTarget.Android || !string.IsNullOrWhiteSpace(c.AndroidPackageId)) on.Add("Android");
                    break;
                case MoreGamesStore.AppStore:
                    if (target == BuildTarget.iOS || !string.IsNullOrWhiteSpace(c.iOSAppId)) on.Add("iOS");
                    if (c.MacOs == MacOsChannel.MacAppStore) on.Add("Mac App Store");
                    break;
                case MoreGamesStore.MacGameStore:
                    if (c.MacOs == MacOsChannel.MacGameStore) on.Add("macOS");
                    break;
                case MoreGamesStore.WindowsStore:
                    if (target == BuildTarget.WSAPlayer) on.Add("Windows Store");
                    break;
                case MoreGamesStore.Steam:
                    if (c.Windows == StandaloneChannel.Steam) on.Add("Windows");
                    if (c.MacOs == MacOsChannel.Steam) on.Add("macOS");
                    if (c.Linux == StandaloneChannel.Steam) on.Add("Linux");
                    break;
            }
            return on.Count > 0 ? string.Join(", ", on) : null;
        }

        // Script scan cached for a minute: does the game call RateControl.ShowMoreGames() at all?
        private static double _scanTime = -1000;
        private static bool _usesMoreGames;

        internal static bool UsesShowMoreGames()
        {
            if (EditorApplication.timeSinceStartup - _scanTime < 60) return _usesMoreGames;
            _scanTime = EditorApplication.timeSinceStartup;
            _usesMoreGames = false;
            foreach (var guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    if (!File.ReadAllText(path).Contains("ShowMoreGames")) continue;
                    _usesMoreGames = true;
                    break;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return _usesMoreGames;
        }

        private static void AddUrlCheck(List<HealthIssue> list, string label, string value, Action<RateConfig> addScheme)
        {
            if (string.IsNullOrWhiteSpace(value) || IsUrl(value)) return;
            bool fixable = NeedsScheme(value);
            list.Add(new HealthIssue
            {
                Area = HealthArea.MoreGames, Severity = HealthSeverity.Warning,
                Title = $"{label} is not a web address",
                Detail = $"'{value}' should start with https://.",
                FixLabel = fixable ? "Add https://" : null,
                Fix = fixable ? addScheme : null,
                SafeFix = true
            });
        }

        // ── Timing ────────────────────────────────────────────────────────────────

        private static void CheckTiming(RateConfig cfg, List<HealthIssue> list)
        {
            if (!cfg.RequireEventBeforePrompt)
                list.Add(Toggle(HealthArea.Timing, HealthSeverity.Warning, "The prompt can show right after launch",
                    "Require Event Before Prompt is off: reaching the start count alone shows the prompt, often on the first screen. " +
                    "Turn it on so it waits for a completed level (RateControl.LogEvent()).",
                    c => c.RequireEventBeforePrompt = true));

            if (!cfg.SkipSessionAfterCrash)
                list.Add(Toggle(HealthArea.Timing, HealthSeverity.Info, "Players may be asked right after a crash",
                    "Skip Session After Crash is off. A player whose last session crashed is the least likely to leave a good rating.",
                    c => c.SkipSessionAfterCrash = true));

            if (cfg.EventsPerPrompt < 3)
                list.Add(Toggle(HealthArea.Timing, HealthSeverity.Warning, $"Asks after only {cfg.EventsPerPrompt} good moment(s)",
                    "Events Per Prompt below 3 asks before the player has formed an opinion. 5 to 15 is typical.",
                    c => c.EventsPerPrompt = 5, "Set to 5"));

            if (cfg.StartsBeforeFirstPrompt < 2)
                list.Add(Toggle(HealthArea.Timing, HealthSeverity.Warning, "Can ask in the very first session",
                    "Starts Before First Prompt is 1: a brand-new player can be asked. 3 launches is typical.",
                    c => c.StartsBeforeFirstPrompt = 3, "Set to 3"));

            if (cfg.StartsBeforeSubsequentPrompts < cfg.StartsBeforeFirstPrompt)
                list.Add(Toggle(HealthArea.Timing, HealthSeverity.Info, "Later prompts come sooner than the first one",
                    $"Starts Before Subsequent Prompts ({cfg.StartsBeforeSubsequentPrompts}) is lower than Starts Before First Prompt " +
                    $"({cfg.StartsBeforeFirstPrompt}). Players who chose Later are usually given more time, not less.",
                    c => c.StartsBeforeSubsequentPrompts = Math.Max(8, c.StartsBeforeFirstPrompt), $"Set to {Math.Max(8, cfg.StartsBeforeFirstPrompt)}"));

            if (cfg.RemindLaterCooldownDays == 0)
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Timing, Severity = HealthSeverity.Info,
                    Title = "Remind Me Later has no day cooldown",
                    Detail = "After Later, the prompt can come back in the next eligible session. 3 days is typical.",
                    FixLabel = "Set to 3 days", Fix = c => c.RemindLaterCooldownDays = 3
                });
        }

        private static HealthIssue Toggle(HealthArea area, HealthSeverity sev, string title, string detail,
                                          Action<RateConfig> fix, string label = "Turn On") => new HealthIssue
        {
            Area = area, Severity = sev, Title = title, Detail = detail, FixLabel = label, Fix = fix, SafeFix = true
        };

        // ── Scenes ────────────────────────────────────────────────────────────────

        private static void CheckScenes(RateConfig cfg, List<HealthIssue> list)
        {
            if (!cfg.NeverPromptOnStartupScreens)
                list.Add(Toggle(HealthArea.Scenes, HealthSeverity.Warning, "The prompt can appear on the first screen",
                    "Never Prompt On Startup Screens is off: the first scene, the boot scene and splash / loading / main menu scenes are not blocked.",
                    c => c.NeverPromptOnStartupScreens = true));

            if (cfg.SceneSettleSeconds < 0.5f)
                list.Add(Toggle(HealthArea.Scenes, HealthSeverity.Info, "The prompt can pop during a scene transition",
                    $"Scene Settle Seconds is {cfg.SceneSettleSeconds:0.##}. 1.5 s lets fades and loading finish first.",
                    c => c.SceneSettleSeconds = 1.5f, "Set to 1.5 s"));

            var scenes = RateSceneAdvisor.Analyze(cfg).Where(s => s.EnabledInBuild).ToList();
            if (scenes.Count == 0)
            {
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Scenes, Severity = HealthSeverity.Info,
                    Title = "No scenes in Build Settings",
                    Detail = "Add your scenes to File > Build Profiles to check where the prompt can appear."
                });
                return;
            }

            var menus = scenes.Where(s => s.Allowed && s.Role == RateSceneAdvisor.SceneRole.NeverPrompt).Select(s => s.Name).ToList();
            if (menus.Count > 0)
                list.Add(AddToList(HealthSeverity.Error, $"The prompt can appear on {Join(menus)}",
                    "These look like menu / loading / non-game scenes. Ignore them so the prompt only shows inside the game.",
                    menus, ignored: true));

            var gameplay = scenes.Where(s => s.Allowed && s.Role == RateSceneAdvisor.SceneRole.Gameplay).Select(s => s.Name).ToList();
            if (gameplay.Count > 0)
                list.Add(AddToList(HealthSeverity.Warning, $"The prompt can interrupt gameplay in {Join(gameplay)}",
                    "Ignore gameplay scenes: LogEvent() there queues the prompt, and it shows when the player is back in the hub.",
                    gameplay, ignored: true));

            var hubs = scenes.Where(s => s.Role == RateSceneAdvisor.SceneRole.Hub).Select(s => s.Name).ToList();
            bool hasAllowList = cfg.AllowedScenes != null && cfg.AllowedScenes.Any(s => !string.IsNullOrWhiteSpace(s));

            if (scenes.All(s => !s.Allowed))
            {
                var fixHubs = hubs.Where(h => !ContainsName(cfg.AllowedScenes, h)).ToList();
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Scenes, Severity = HealthSeverity.Error,
                    Title = "No scene can show the prompt",
                    Detail = "Every scene in Build Settings is blocked, so players are never asked. Allow the hub the player returns to after a level.",
                    FixLabel = fixHubs.Count > 0 ? $"Allow {Join(fixHubs)}" : null,
                    Fix = fixHubs.Count > 0 ? c => AllowScenes(c, fixHubs) : null
                });
            }
            else if (!hasAllowList)
            {
                var allowedHubs = hubs.Where(h => scenes.First(s => s.Name == h).Allowed).ToList();
                if (allowedHubs.Count > 0)
                    list.Add(AddToList(HealthSeverity.Info, $"Limit the prompt to {Join(allowedHubs)}",
                        "These look like the hub the player returns to after a level: the best place to ask. " +
                        "Listing them in Allowed Scenes blocks every other scene, including new ones added later.",
                        allowedHubs, ignored: false));
            }

            var known = new HashSet<string>(scenes.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
            var unknown = (cfg.AllowedScenes ?? new List<string>()).Concat(cfg.BlacklistedScenes ?? new List<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s) && !known.Contains(s.Trim()))
                .Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (unknown.Count > 0)
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Scenes, Severity = HealthSeverity.Warning,
                    Title = $"Not in Build Settings: {Join(unknown)}",
                    Detail = "A typo, or a scene that was renamed or removed. A misspelled Allowed Scene blocks the prompt where you expect it.",
                    FixLabel = "Remove from lists",
                    Fix = c => RemoveScenes(c, unknown)
                });

            var both = (cfg.AllowedScenes ?? new List<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s) && ContainsName(cfg.BlacklistedScenes, s.Trim()))
                .Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (both.Count > 0)
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Scenes, Severity = HealthSeverity.Warning,
                    Title = $"Both allowed and ignored: {Join(both)}",
                    Detail = "Ignored wins, so the prompt never shows there. Keep each scene in one list.",
                    FixLabel = "Keep only in Allowed",
                    Fix = c => c.BlacklistedScenes.RemoveAll(s => both.Contains(s?.Trim(), StringComparer.OrdinalIgnoreCase))
                });
        }

        private static HealthIssue AddToList(HealthSeverity sev, string title, string detail, List<string> names, bool ignored) => new HealthIssue
        {
            Area = HealthArea.Scenes, Severity = sev, Title = title, Detail = detail,
            FixLabel = ignored ? $"Ignore {Join(names)}" : $"Allow only {Join(names)}",
            Fix = ignored ? c => IgnoreScenes(c, names) : c => AllowScenes(c, names),
            SafeFix = ignored
        };

        internal static void IgnoreScenes(RateConfig c, IEnumerable<string> names)
        {
            c.BlacklistedScenes ??= new List<string>();
            foreach (var n in names)
            {
                c.AllowedScenes?.RemoveAll(s => string.Equals(s?.Trim(), n, StringComparison.OrdinalIgnoreCase));
                if (!ContainsName(c.BlacklistedScenes, n)) c.BlacklistedScenes.Add(n);
            }
        }

        internal static void AllowScenes(RateConfig c, IEnumerable<string> names)
        {
            c.AllowedScenes ??= new List<string>();
            foreach (var n in names)
            {
                c.BlacklistedScenes?.RemoveAll(s => string.Equals(s?.Trim(), n, StringComparison.OrdinalIgnoreCase));
                if (!ContainsName(c.AllowedScenes, n)) c.AllowedScenes.Add(n);
            }
        }

        private static void RemoveScenes(RateConfig c, List<string> names)
        {
            bool Match(string s) => names.Contains(s?.Trim(), StringComparer.OrdinalIgnoreCase);
            c.AllowedScenes?.RemoveAll(Match);
            c.BlacklistedScenes?.RemoveAll(Match);
        }

        private static bool ContainsName(List<string> list, string name) =>
            list != null && list.Any(s => string.Equals(s?.Trim(), name, StringComparison.OrdinalIgnoreCase));

        private static string Join(IReadOnlyCollection<string> names) =>
            names.Count <= 3 ? string.Join(", ", names) : string.Join(", ", names.Take(3)) + $" +{names.Count - 3}";

        // ── Dialog ────────────────────────────────────────────────────────────────

        /// <summary>The dialog prefab the runtime will use, and where it comes from.</summary>
        public static (RateDialog prefab, string source) ResolveDialog(RateConfig cfg)
        {
            if (cfg.DialogPrefab != null) return (cfg.DialogPrefab, "Dialog Prefab");
            var path = cfg.DialogResourcePath;
            var res = string.IsNullOrEmpty(path) ? null : Resources.Load<RateDialog>(path);
            return res != null ? (res, $"Resources/{path}") : (null, null);
        }

        private static void CheckDialog(RateConfig cfg, List<HealthIssue> list)
        {
            var (prefab, source) = ResolveDialog(cfg);
            if (prefab == null)
            {
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Dialog, Severity = HealthSeverity.Error,
                    Title = "No rate dialog: the prompt fires but nothing appears",
                    Detail = $"Dialog Prefab is empty and Resources/{cfg.DialogResourcePath} does not exist. " +
                             "Assign your dialog prefab, or create the default one (ignore this only if your code shows its own UI from OnPromptRequested).",
                    FixLabel = "Find or create dialog",
                    Fix = FindOrCreateDialog
                });
            }
            else if (cfg.DialogPrefab == null)
            {
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Dialog, Severity = HealthSeverity.Info,
                    Title = $"Dialog loaded by name from {source}",
                    Detail = "Works, but renaming or moving the prefab breaks it silently. Assigning Dialog Prefab is safer.",
                    FixLabel = $"Assign {prefab.name}",
                    Fix = c => c.DialogPrefab = prefab,
                    SafeFix = true
                });
            }
        }

        private static void FindOrCreateDialog(RateConfig c)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                var dialog = go != null ? go.GetComponent<RateDialog>() : null;
                if (dialog == null) continue;
                c.DialogPrefab = dialog;
                Debug.Log($"[RateControl] Dialog Prefab set to {AssetDatabase.GetAssetPath(go)}.");
                return;
            }

            if (!EditorUtility.DisplayDialog("Rate Control",
                    $"No prefab with a RateDialog component was found in Assets.\n\nCreate the default dialog at {DefaultDialogPath}?",
                    "Create", "Cancel"))
                return;

            EnsureFolder("Assets/Resources");
            var path = AssetDatabase.GenerateUniqueAssetPath(DefaultDialogPath);
            var created = RateEditorMenuItems.CreateDefaultPrefabAt(path);
            if (created != null) c.DialogPrefab = created;
        }

        // ── Saved state ───────────────────────────────────────────────────────────

        private static void CheckStorage(RateConfig cfg, List<HealthIssue> list)
        {
            if (string.IsNullOrWhiteSpace(cfg.StorageKeyPrefix))
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Storage, Severity = HealthSeverity.Error,
                    Title = "Storage Key Prefix is empty",
                    Detail = "The saved state key would be '.State'. Use 'RateControl' unless an older build used another prefix.",
                    FixLabel = "Use RateControl",
                    Fix = c => c.StorageKeyPrefix = "RateControl",
                    SafeFix = true
                });
            else if (cfg.StorageKeyPrefix != cfg.StorageKeyPrefix.Trim())
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Storage, Severity = HealthSeverity.Warning,
                    Title = "Storage Key Prefix has spaces around it",
                    Detail = $"'{cfg.StorageKeyPrefix}' is easy to mistype elsewhere. Remove the spaces before the first release.",
                    FixLabel = "Trim", Fix = c => c.StorageKeyPrefix = c.StorageKeyPrefix.Trim()
                });
        }

        // ── Automation ────────────────────────────────────────────────────────────

        private static void CheckAutomation(RateConfig cfg, List<HealthIssue> list)
        {
            var path = AssetDatabase.GetAssetPath(cfg);
            bool loadable = IsResourcesRateConfig(path);

            if (cfg.AutoInitialize && !loadable)
            {
                bool canMove = !string.IsNullOrEmpty(path) && AssetDatabase.LoadAssetAtPath<RateConfig>(DefaultConfigPath) == null;
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Automation, Severity = HealthSeverity.Error,
                    Title = "Auto-Initialize cannot find this asset",
                    Detail = $"Auto-Initialize loads Resources/RateConfig, but this asset is at {path}. Rate Control would never start.",
                    FixLabel = canMove ? "Move to Resources/RateConfig" : null,
                    Fix = canMove ? c => MoveToResources(c) : null
                });
            }
            else if (!cfg.AutoInitialize)
            {
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Automation, Severity = HealthSeverity.Info,
                    Title = "Auto-Initialize is off",
                    Detail = "Your code must call RateControl.Initialize(config) at startup (Setup & Checklist shows whether it does). " +
                             "Turning it on needs no code." + (loadable ? "" : " The asset must be at Resources/RateConfig."),
                    FixLabel = loadable ? "Turn On" : null,
                    Fix = loadable ? c => c.AutoInitialize = true : null
                });
            }

            var (count, hasGameConfig) = ProjectLookups();
            if (count > 1)
                list.Add(new HealthIssue
                {
                    Area = HealthArea.Automation, Severity = HealthSeverity.Warning,
                    Title = $"{count} RateConfig assets in the project",
                    Detail = "The game uses Resources/RateConfig (or the one passed to Initialize). Edits to the others have no effect: delete the extras."
                });

            if (!cfg.AutoSyncOnBuild && hasGameConfig)
                list.Add(Toggle(HealthArea.Automation, HealthSeverity.Info, "Store ids are not synced from GameConfig on build",
                    "Auto-Sync On Build is off while a BuildPipeline GameConfig exists: ids typed here can drift from the ones you ship.",
                    c => c.AutoSyncOnBuild = true));
        }

        // Asset searches are cached briefly: the inspector re-checks several times a second.
        private static double _lookupTime = -100;
        private static (int configs, bool gameConfig) _lookup;

        private static (int configs, bool gameConfig) ProjectLookups()
        {
            if (EditorApplication.timeSinceStartup - _lookupTime < 5) return _lookup;
            _lookupTime = EditorApplication.timeSinceStartup;
            _lookup = (AssetDatabase.FindAssets("t:RateConfig").Length, RateBuildPreprocessor.FindGameConfig() != null);
            return _lookup;
        }

        private static bool IsResourcesRateConfig(string path) =>
            !string.IsNullOrEmpty(path) &&
            Path.GetFileNameWithoutExtension(path) == "RateConfig" &&
            path.Replace('\\', '/').Contains("/Resources/");

        private static void MoveToResources(RateConfig c)
        {
            EnsureFolder("Assets/Resources");
            var error = AssetDatabase.MoveAsset(AssetDatabase.GetAssetPath(c), DefaultConfigPath);
            if (!string.IsNullOrEmpty(error)) Debug.LogWarning($"[RateControl] Could not move RateConfig: {error}");
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
