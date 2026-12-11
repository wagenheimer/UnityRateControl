using System.Collections.Generic;
using UnityEngine;

namespace Wagenheimer.RateControl
{
    public enum MacOsChannel      { None, MacAppStore, Steam, MacGameStore }
    public enum StandaloneChannel { None, Steam }

    [CreateAssetMenu(menuName = "Rate Control/Rate Config", fileName = "RateConfig", order = 0)]
    public sealed class RateConfig : ScriptableObject
    {
        // Distribution Channels

        [Tooltip(
            "Distribution channel for macOS standalone builds.\n" +
            "None = rate disabled on macOS.\n" +
            "MacAppStore = opens macappstore:// review URL (requires MacAppStoreId).\n" +
            "Steam = opens Steam review page (requires SteamAppId).\n" +
            "MacGameStore = opens direct product review page (requires MacGameStoreUrl).")]
        public MacOsChannel MacOs = MacOsChannel.None;

        [Tooltip(
            "Direct product review or store URL on MacGameStore.\n" +
            "Example: https://www.macgamestore.com/product/4567/Forgotten-Tales-Day-of-the-Dead/\n" +
            "Used when macOS channel is set to MacGameStore.")]
        public string MacGameStoreUrl = "";

        [Tooltip(
            "Distribution channel for Windows standalone builds.\n" +
            "None = rate disabled on Windows.\n" +
            "Steam = opens Steam review page (requires SteamAppId).")]
        public StandaloneChannel Windows = StandaloneChannel.None;

        [Tooltip(
            "Distribution channel for Linux standalone builds.\n" +
            "None = rate disabled on Linux.\n" +
            "Steam = opens Steam review page (requires SteamAppId).")]
        public StandaloneChannel Linux = StandaloneChannel.None;

        // Store IDs

        [Tooltip(
            "Android package name for Google Play and Amazon links.\n" +
            "Example: com.mystudio.mygame\n\n" +
            "Leave empty to use Application.identifier at runtime (recommended).")]
        public string AndroidPackageId = "";

        [Tooltip(
            "Numeric App Store ID for iOS and Mac App Store builds.\n" +
            "Found in App Store Connect > App Information > Apple ID.\n" +
            "Example: 123456789\n\n" +
            "Used as fallback itms-apps:// URL when SKStoreReviewManager is unavailable.")]
        public string iOSAppId = "";

        [Tooltip(
            "Numeric App Store ID for the Mac App Store.\n" +
            "Same as iOSAppId for universal purchases.\n" +
            "Used to build the macappstore:// review URL.")]
        public string MacAppStoreId = "";

        [Tooltip(
            "Steam App ID (numbers only). Found in the Steamworks dashboard URL.\n" +
            "Example: 123456\n\n" +
            "Opens: https://store.steampowered.com/app/{SteamAppId}/reviews/")]
        public string SteamAppId = "";

        // More Games

        [Tooltip(
            "Your publisher/developer name exactly as it appears on Google Play.\n" +
            "Auto-builds: market://search?q=pub:{name}\n" +
            "Where to find: play.google.com/console → Setup → App info → Developer name\n\n" +
            "NOTE: Amazon Appstore URL is auto-generated from Application.identifier — no field needed.")]
        public string MoreGamesGoogleDeveloperName = "";

        [Tooltip(
            "Numeric Apple Developer ID (NOT the bundle ID). Example: 964191738\n" +
            "Auto-builds iOS URL:  https://apps.apple.com/developer/id{id}\n" +
            "Auto-builds Mac URL:  https://apps.apple.com/mac/developer/id{id}\n\n" +
            "FASTEST: apps.apple.com → search your app → click developer name → copy the number after /id in the URL.\n" +
            "ALTERNATIVE: appstoreconnect.apple.com → click your name (top-right) → View My Profile → copy Developer ID.")]
        public string MoreGamesAppleDeveloperId = "";

        [Tooltip(
            "Publisher display name as registered in Microsoft Partner Center.\n" +
            "Auto-builds: ms-windows-store://search/?query={name}\n" +
            "Where to find: partner.microsoft.com/dashboard → [app] → Product management → Product identity → Publisher display name")]
        public string MoreGamesWindowsPublisherName = "";

        [Tooltip(
            "Developer slug from your Steamworks developer page URL.\n" +
            "Example: for store.steampowered.com/developer/mystudio → type mystudio\n" +
            "Auto-builds: https://store.steampowered.com/developer/{slug}\n" +
            "Where to find: open your Steamworks developer page and copy the slug from the URL.")]
        public string MoreGamesSteamDeveloperSlug = "";

        [Tooltip(
            "Developer/publisher catalog URL on MacGameStore for the 'More Games' action.\n" +
            "Example: https://www.macgamestore.com/developer/Green-Sauce-Games/")]
        public string MoreGamesMacGameStoreUrl = "";

        [Tooltip(
            "Fallback URL when no platform-specific field is configured above.\n" +
            "Also used for Custom, sideloaded, or unknown distribution channels.\n" +
            "Example: https://mystudio.com/games\n" +
            "Leave empty to disable ShowMoreGames() on unsupported platforms.")]
        public string MoreGamesUrl = "";

        // Trigger Thresholds

        [Tooltip(
            "Calls to RateControl.LogEvent() needed to queue the rate prompt.\n\n" +
            "Call LogEvent() at meaningful moments: level completions, puzzle solves, match wins.\n" +
            "Recommended: 5-15 depending on how often milestones occur.")]
        [Min(1)] public int EventsPerPrompt = 10;

        [Tooltip(
            "Minimum app launches before the very first prompt can appear.\n\n" +
            "Ensures players have had enough sessions to form an opinion before being asked.\n" +
            "Recommended: 3-5.")]
        [Min(1)] public int StartsBeforeFirstPrompt = 3;

        [Tooltip(
            "Minimum app launches between each subsequent prompt after the first\n" +
            "(e.g. after the player taps Remind Me Later).\n\n" +
            "Recommended: 7-14 to avoid feeling intrusive.")]
        [Min(1)] public int StartsBeforeSubsequentPrompts = 8;

        [Tooltip(
            "Days before re-showing the prompt after the player taps Remind Me Later.\n\n" +
            "Based on real calendar days from when the reminder was set.\n" +
            "Set to 0 for no day cooldown - re-queues on the next eligible session.")]
        [Min(0)] public int RemindLaterCooldownDays = 3;

        // Scene Filter

        [Tooltip(
            "Scene names where the prompt is always suppressed, regardless of thresholds.\n\n" +
            "Add loading screens, battle scenes, or cutscenes where an interruption breaks flow.\n" +
            "Use the exact name from Build Settings (no path, no .unity extension).")]
        public List<string> BlacklistedScenes = new();

        [Tooltip(
            "Optional whitelist. When it has at least one scene, the prompt ONLY appears in these scenes\n" +
            "(the blacklist above still applies). Leave empty to allow every scene not blacklisted.\n\n" +
            "Typical use: the hub the player returns to after finishing a level (e.g. 'school', 'map', 'lobby').\n" +
            "Matching ignores case.")]
        public List<string> AllowedScenes = new();

        [Tooltip(
            "When true (recommended), reaching the app-start thresholds does NOT pop the prompt at launch\n" +
            "(that is how it ended up on the main menu). The prompt waits for the next RateControl.LogEvent()\n" +
            "in the session, e.g. a completed level, and then shows in the next allowed scene.\n\n" +
            "When false, the start thresholds alone can show the prompt in any allowed scene.")]
        public bool RequireEventBeforePrompt = true;

        [Tooltip(
            "Never show the prompt on a startup screen, even when the lists above would allow it:\n" +
            "the first scene in Build Settings, the scene that was open when Rate Control started, and any scene\n" +
            "whose name looks like a splash / loading / main menu / title screen.\n" +
            "A scene listed explicitly in Allowed Scenes is exempt from the name check.")]
        public bool NeverPromptOnStartupScreens = true;

        [Tooltip(
            "Skip prompting for a whole session when the previous one ended unexpectedly (crash or forced kill\n" +
            "while in the foreground). A player who just crashed is the worst person to ask for a rating.")]
        public bool SkipSessionAfterCrash = true;

        [Tooltip(
            "Seconds the active scene must have been loaded before the prompt can appear.\n" +
            "Keeps it from popping in the middle of a scene transition or fade-in.")]
        [Min(0f)] public float SceneSettleSeconds = 1.5f;

        /// <summary>
        /// Single source of truth for the scene gate, used at runtime and by the editor scene checker.
        /// Returns false with a short reason when the prompt must not appear in <paramref name="sceneName"/>.
        /// </summary>
        public bool IsSceneAllowed(string sceneName, out string reason) => IsSceneAllowed(sceneName, -1, out reason);

        /// <inheritdoc cref="IsSceneAllowed(string, out string)"/>
        /// <param name="buildIndex">Build Settings index of the scene, or -1 when unknown.</param>
        public bool IsSceneAllowed(string sceneName, int buildIndex, out string reason)
        {
            if (NeverPromptOnStartupScreens && buildIndex == 0)
            {
                reason = $"'{sceneName}' is the first scene in Build Settings (startup screen)";
                return false;
            }
            // The name guess can be overridden by listing the scene in Allowed Scenes; build index 0 cannot.
            if (NeverPromptOnStartupScreens && !ContainsScene(AllowedScenes, sceneName) &&
                RateSceneNames.IsStartupScreen(sceneName))
            {
                reason = $"'{sceneName}' looks like a startup / menu screen";
                return false;
            }
            if (ContainsScene(BlacklistedScenes, sceneName))
            {
                reason = $"'{sceneName}' is in Blacklisted Scenes";
                return false;
            }
            if (AllowedScenes != null && AllowedScenes.Exists(s => !string.IsNullOrWhiteSpace(s)) &&
                !ContainsScene(AllowedScenes, sceneName))
            {
                reason = $"'{sceneName}' is not in Allowed Scenes ({string.Join(", ", AllowedScenes)})";
                return false;
            }
            reason = null;
            return true;
        }

        public bool IsSceneAllowed(string sceneName) => IsSceneAllowed(sceneName, out _);

        private static bool ContainsScene(List<string> list, string sceneName)
        {
            if (list == null || string.IsNullOrEmpty(sceneName)) return false;
            foreach (var s in list)
                if (!string.IsNullOrWhiteSpace(s) &&
                    string.Equals(s.Trim(), sceneName, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        // Storage

        [Tooltip(
            "Prefix for every PlayerPrefs key used by this package.\n\n" +
            "IMPORTANT: use a unique value per game. Two games sharing the same prefix on the\n" +
            "same device will overwrite each other state (event count, do-not-ask flag, etc.).\n\n" +
            "Recommended format: Studio.GameName.Rate\n" +
            "Example: PixelCrate.NordStorm.Rate")]
        public string StorageKeyPrefix = "RateControl";

        // UI

        [Tooltip(
            "Drag your RateDialog prefab here — no Resources/ folder needed.\n\n" +
            "The prefab must have a component that inherits from RateDialog.\n" +
            "Takes priority over Dialog Resource Path when set.\n\n" +
            "Tip: pass a scene instance to RateControl.Initialize(dialog:) to skip both fields.")]
        public RateDialog DialogPrefab;

        [Tooltip(
            "Fallback: path inside any Resources/ folder where the rate dialog prefab lives,\n" +
            "WITHOUT the .prefab extension. Only used when Dialog Prefab above is not set.\n\n" +
            "Example: prefab at Assets/UI/Resources/MyPopup.prefab -> set to MyPopup.")]
        public string DialogResourcePath = "RateDialog";

        // Debug & QA

        [Header("Bootstrap & Lifecycle")]
        [Tooltip(
            "When true, RateControl automatically initializes itself on game startup (AfterSceneLoad)\n" +
            "using this asset from Resources, requiring zero code in Main or GameManager.")]
        public bool AutoInitialize = false;

        [Tooltip(
            "When true, before every build (via BuildPipeline, CLI, or Editor Build),\n" +
            "RateControl automatically synchronizes store IDs, package names, and distribution\n" +
            "channels from GameConfig or PlayerSettings.")]
        public bool AutoSyncOnBuild = true;

        [Header("Debug & QA")]
        [Tooltip(
            "Automatically attaches the in-game RateDebugOverlay in the Unity Editor and Development Builds.\n" +
            "No scene setup or code required — disable only for production-optimized builds where you never\n" +
            "want the overlay to appear even in debug builds. Needs the com.wagenheimer.debugkit package.")]
        public bool EnableDebugOverlay = true;

        [Header("Service Discovery")]
        [Tooltip(
            "When true (default), any MonoBehaviour in the loaded scenes that implements IRateBlocker,\n" +
            "IRateCanvasProvider or IRateVersionProvider is picked up automatically when it was not passed\n" +
            "to RateControl.Initialize(). Lets AutoInitialize work with zero bootstrap code: just implement\n" +
            "the interfaces on your Main / GameManager.")]
        public bool AutoDiscoverServices = true;

        [Header("Legacy Migration")]
        [Tooltip(
            "Imports the counters saved by the legacy in-house RateControl (PlayerPrefs keys EventCount,\n" +
            "StartCount, DontAsk, ShowCount and LastVersionRated) the first time the new system runs, so\n" +
            "players who already rated or declined are not asked again. Runs once per device.")]
        public bool ImportLegacyPlayerPrefs = false;

        [Tooltip("Optional prefix the legacy keys were saved with. Empty for the classic unprefixed keys.")]
        public string LegacyPlayerPrefsPrefix = "";

        // Helpers
 
        public string ResolvedAndroidId =>
            string.IsNullOrEmpty(AndroidPackageId) ? Application.identifier : AndroidPackageId;

        public string ResolvedSteamUrl =>
            $"https://store.steampowered.com/app/{SteamAppId}/reviews/";

        public string ResolvedMacGameStoreUrl =>
            string.IsNullOrEmpty(MacGameStoreUrl) ? "https://www.macgamestore.com/" : MacGameStoreUrl;

        private static string FirstNonEmpty(string a, string b) =>
            !string.IsNullOrEmpty(a) ? a : b;
    }
}
