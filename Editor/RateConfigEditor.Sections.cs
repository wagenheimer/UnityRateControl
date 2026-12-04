using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wagenheimer.RateControl.Editor
{
    // Timing, dialog, More Games, saved state and automation sections.
    internal sealed partial class RateConfigEditor
    {
        // ── When It Asks ──────────────────────────────────────────────────────────

        private VisualElement TimingContent(SerializedObject so)
        {
            var c = new VisualElement();
            c.Add(new PropertyField(so.FindProperty("StartsBeforeFirstPrompt"), "Launches Before First Ask"));
            c.Add(new PropertyField(so.FindProperty("EventsPerPrompt"), "Good Moments Per Ask (LogEvent)"));
            c.Add(new PropertyField(so.FindProperty("StartsBeforeSubsequentPrompts"), "Launches Between Later Asks"));
            c.Add(new PropertyField(so.FindProperty("RemindLaterCooldownDays"), "Days After \"Later\""));
            c.Add(new PropertyField(so.FindProperty("RequireEventBeforePrompt"), "Wait For A Good Moment"));
            c.Add(new PropertyField(so.FindProperty("SkipSessionAfterCrash"), "Skip Session After Crash"));

            var story = new Label();
            story.style.whiteSpace = WhiteSpace.Normal;
            story.style.fontSize = 10;
            var box = new VisualElement();
            box.style.marginTop = 6;
            box.style.paddingLeft = 8;
            box.style.paddingRight = 6;
            box.style.paddingTop = box.style.paddingBottom = 5;
            box.style.backgroundColor = new Color(kYellow.r, kYellow.g, kYellow.b, 0.08f);
            box.style.borderLeftWidth = 3;
            box.style.borderLeftColor = kYellow;
            var heading = new Label("HOW IT PLAYS OUT");
            heading.style.fontSize = 9;
            heading.style.unityFontStyleAndWeight = FontStyle.Bold;
            heading.style.color = kYellow;
            heading.style.marginBottom = 2;
            box.Add(heading);
            box.Add(story);
            c.Add(box);

            void Render() => story.text = TimingStory(Cfg);
            Render();
            story.schedule.Execute(Render).Every(500);
            return c;
        }

        internal static string TimingStory(RateConfig c)
        {
            string first = c.RequireEventBeforePrompt
                ? $"after {c.StartsBeforeFirstPrompt} launches, at the next good moment (RateControl.LogEvent(), e.g. a completed level)"
                : $"as soon as the game has been launched {c.StartsBeforeFirstPrompt} times (even on the first screen of that session!)";
            return
                $"1. First ask: {first}, or on the {c.EventsPerPrompt}th LogEvent(), whichever comes first.\n" +
                $"2. It shows in the next allowed scene (see Where It Can Appear), {c.SceneSettleSeconds:0.#} s after the scene loads, " +
                "never on a startup screen. A RateControl.LogSetback() (a defeat) holds it until the next good moment.\n" +
                $"3. \"Later\": waits {c.RemindLaterCooldownDays} day(s), then asks again after {c.StartsBeforeSubsequentPrompts} more launches " +
                $"or {c.EventsPerPrompt} more good moments.\n" +
                "4. \"Rate\": not asked again until a new app version. \"No thanks\": never asked again." +
                (c.SkipSessionAfterCrash ? "\n5. A session that follows a crash never asks." : "");
        }

        // ── Rate Dialog ───────────────────────────────────────────────────────────

        private VisualElement DialogContent(SerializedObject so)
        {
            var c = new VisualElement();

            var using_ = new Label();
            using_.style.unityFontStyleAndWeight = FontStyle.Bold;
            using_.style.whiteSpace = WhiteSpace.Normal;
            using_.style.marginBottom = 4;
            c.Add(using_);

            c.Add(new PropertyField(so.FindProperty("DialogPrefab"), "Dialog Prefab"));
            c.Add(ShowWhen(new PropertyField(so.FindProperty("DialogResourcePath"), "Resources Path (fallback)"), () => Cfg.DialogPrefab == null));

            var row = RateHealthPanel.Row();
            row.style.marginTop = 4;
            row.Add(RateHealthPanel.ToolButton("Create Default Dialog", RateEditorMenuItems.CreateDefaultPrefab, kGreen));
            var open = RateHealthPanel.ToolButton("Open Prefab", () =>
            {
                var (prefab, _) = RateConfigHealth.ResolveDialog(Cfg);
                if (prefab != null) AssetDatabase.OpenAsset(prefab.gameObject);
            }, kSilver);
            row.Add(open);
            c.Add(row);

            void Render()
            {
                var (prefab, source) = RateConfigHealth.ResolveDialog(Cfg);
                using_.text = prefab != null ? $"Shows: {prefab.name}  (from {source})" : "Shows: nothing (no dialog found)";
                using_.style.color = prefab != null ? kGreen : kRed;
                open.style.display = prefab != null ? DisplayStyle.Flex : DisplayStyle.None;
            }
            Render();
            c.schedule.Execute(Render).Every(800);
            return c;
        }

        // ── Saved State ───────────────────────────────────────────────────────────

        private VisualElement StorageContent(SerializedObject so)
        {
            var c = new VisualElement();
            c.Add(new PropertyField(so.FindProperty("StorageKeyPrefix"), "Storage Key Prefix"));
            c.Add(RateHealthPanel.Callout(
                "Saved in PlayerPrefs as one JSON value ({prefix}.State). Do not change the prefix after release: " +
                "players who already rated would be asked again. Sync it with cloud save via RateControl.OnStateChanged / ImportState.",
                kGray));

            c.Add(new PropertyField(so.FindProperty("ImportLegacyPlayerPrefs"), "Import Legacy PlayerPrefs"));
            c.Add(ShowWhen(new PropertyField(so.FindProperty("LegacyPlayerPrefsPrefix"), "Legacy Key Prefix"), () => Cfg.ImportLegacyPlayerPrefs));

            var state = new Label();
            state.style.fontSize = 10;
            state.style.color = kDim;
            state.style.whiteSpace = WhiteSpace.Normal;
            state.style.marginTop = 4;
            c.Add(state);

            var row = RateHealthPanel.Row();
            row.style.marginTop = 4;
            row.Add(RateHealthPanel.ToolButton("Reset Saved State (Editor)", RateEditorMenuItems.ResetSavedState, kOrange));
            c.Add(row);

            void Render()
            {
                var prefix = string.IsNullOrWhiteSpace(Cfg.StorageKeyPrefix) ? "RateControl" : Cfg.StorageKeyPrefix;
                var s = RateStateStore.Load(prefix);
                state.text = s == null
                    ? "Saved in this Editor: nothing yet."
                    : $"Saved in this Editor: {s.StartCount} launches · {s.EventCount} good moments · shown {s.ShowCount}× · " +
                      (s.DontAsk ? "will not ask again" : "may still ask");
            }
            Render();
            state.schedule.Execute(Render).Every(1000);
            return c;
        }

        // ── Automation & Debug ────────────────────────────────────────────────────

        private static VisualElement AutomationContent(SerializedObject so)
        {
            var c = new VisualElement();
            c.Add(new PropertyField(so.FindProperty("AutoInitialize"), "Auto-Initialize On Startup"));
            c.Add(Note("Starts Rate Control without code. The asset must be at Resources/RateConfig."));
            c.Add(new PropertyField(so.FindProperty("AutoDiscoverServices"), "Auto-Discover Services"));
            c.Add(Note("Picks up IRateBlocker / IRateCanvasProvider / IRateVersionProvider / IRateAnalytics from the loaded scenes."));
            c.Add(new PropertyField(so.FindProperty("AutoSyncOnBuild"), "Auto-Sync Store Ids On Build"));
            c.Add(Note("Before each build, copies ids and channels from BuildPipeline's GameConfig or Player Settings."));
            c.Add(new PropertyField(so.FindProperty("EnableDebugOverlay"), "Debug Overlay (Editor & Dev Builds)"));
            c.Add(Note("F9 or the RATE DBG button in game shows the counters, why the prompt is waiting, and test buttons. Never in release builds."));

            var row = RateHealthPanel.Row();
            row.style.marginTop = 4;
            row.Add(RateHealthPanel.ToolButton("Migrate Legacy RateControl...", () => RateLegacyMigrator.Migrate(true), kSilver));
            c.Add(row);
            return c;
        }

        private static Label Note(string text)
        {
            var l = new Label(text);
            l.style.fontSize = 9;
            l.style.color = kDim;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginLeft = 3;
            l.style.marginBottom = 4;
            return l;
        }

        // ── More Games ────────────────────────────────────────────────────────────

        private VisualElement MoreGamesContent(SerializedObject so)
        {
            var c = new VisualElement();

            var activeRow = RateHealthPanel.Row();
            activeRow.style.marginBottom = 5;
            var activeLbl = new Label();
            activeLbl.style.fontSize = 10;
            activeLbl.style.whiteSpace = WhiteSpace.Normal;
            activeLbl.style.flexGrow = 1;
            activeLbl.style.flexShrink = 1;
            activeRow.Add(activeLbl);
            string activeUrl = null;
            var test = new Button(() => { if (!string.IsNullOrEmpty(activeUrl)) Application.OpenURL(activeUrl); }) { text = "Test" };
            RateHealthPanel.StyleSmall(test, kGreen, filled: false);
            activeRow.Add(test);
            c.Add(activeRow);

            void Render()
            {
                var bt = EditorUserBuildSettings.activeBuildTarget;
                activeUrl = null;
                foreach (StorePlatform p in System.Enum.GetValues(typeof(StorePlatform)))
                    if (RateConfigHealth.IsActive(p, bt)) activeUrl = RateConfigHealth.MoreGamesUrlFor(Cfg, p);
                activeLbl.text = string.IsNullOrWhiteSpace(activeUrl)
                    ? $"On {bt}, ShowMoreGames() opens nothing yet."
                    : $"On {bt}, ShowMoreGames() opens: {activeUrl}";
                activeLbl.style.color = string.IsNullOrWhiteSpace(activeUrl) ? kDim : kGreen;
                test.style.display = string.IsNullOrWhiteSpace(activeUrl) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            Render();
            c.schedule.Execute(Render).Every(600);

            c.Add(CollapsiblePlatform(
                "Google Play", kGreen,
                "Publisher name as shown on Google Play Console.",
                "play.google.com/console  →  Setup  →  App info  →  Developer name",
                "https://play.google.com/console",
                so.FindProperty("MoreGamesGoogleDeveloperName"),
                v => $"market://search?q=pub:{v}",
                v => $"https://play.google.com/store/apps/developer?id={v}"));

            c.Add(AmazonRow());

            c.Add(CollapsiblePlatform(
                "Apple App Store / Mac", kSilver,
                "Numeric Developer ID (not the bundle ID). Example: 964191738\n" +
                "Fastest: apps.apple.com → search your app → click developer name → copy number after /id in the URL.",
                "apps.apple.com  →  search your app  →  click developer name  →  copy ID from URL",
                "https://apps.apple.com",
                so.FindProperty("MoreGamesAppleDeveloperId"),
                v => $"https://apps.apple.com/developer/id{v}",
                v => $"https://apps.apple.com/developer/id{v}"));

            c.Add(CollapsiblePlatform(
                "MacGameStore", kOrange,
                "MacGameStore developer / catalog page URL.\nUsed when macOS channel is set to MacGameStore.",
                "macgamestore.com  →  publisher page URL",
                "https://www.macgamestore.com",
                so.FindProperty("MoreGamesMacGameStoreUrl"),
                v => v, v => v));

            c.Add(CollapsiblePlatform(
                "Windows Store", kBlue,
                "Publisher display name from Microsoft Partner Center.",
                "partner.microsoft.com/dashboard  →  [app]  →  Product identity  →  Publisher display name",
                "https://partner.microsoft.com/dashboard",
                so.FindProperty("MoreGamesWindowsPublisherName"),
                v => $"ms-windows-store://search/?query={v}",
                v => $"https://www.microsoft.com/store/apps/windows?search={v}"));

            c.Add(CollapsiblePlatform(
                "Steam  (Win · macOS · Linux)", kSteam,
                "Developer slug from your Steam developer page URL (the part after /developer/).\nCovers Windows, macOS (Steam channel) and Linux builds.",
                "store.steampowered.com/developer/YOUR_SLUG  →  copy the slug from the URL",
                "https://partner.steamgames.com",
                so.FindProperty("MoreGamesSteamDeveloperSlug"),
                v => $"https://store.steampowered.com/developer/{v}",
                v => $"https://store.steampowered.com/developer/{v}"));

            c.Add(CollapsiblePlatform(
                "Fallback / Website", kGray,
                "Used when no platform-specific field is set, or for Custom / sideloaded builds.",
                null, null,
                so.FindProperty("MoreGamesUrl"),
                v => v, v => v));

            return c;
        }
    }
}
