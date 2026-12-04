using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wagenheimer.RateControl.Editor
{
    internal sealed class RateControlDocWindow : EditorWindow
    {
        private const string kUxml =
            "Packages/com.wagenheimer.ratecontrol/Editor/RateControlDocWindow.uxml";

        [MenuItem("Tools/Wagenheimer/Rate Control/Documentation & Guide", priority = 49)]
        public static void Open()
        {
            RateControlHubWindow.Open(RateControlHubWindow.Tab.Guide);
        }

        private static readonly (string label, System.Func<VisualElement> build)[] Pages =
        {
            ("Quick Start",           BuildQuickStart),
            ("Distribution Channels", BuildDistribution),
            ("Store IDs",             BuildStoreIds),
            ("More Games",            BuildMoreGames),
            ("Trigger Thresholds",    BuildThresholds),
            ("When & Where It Shows", BuildWhenWhere),
            ("Runtime API",           BuildApi),
            ("Analytics & Cloud Save",BuildAnalyticsCloud),
            ("Custom Dialog",         BuildCustomDialog),
            ("Advanced / Extending",  BuildAdvanced),
        };

        private int _selectedPage;
        private VisualElement _content;
        private readonly List<Button> _tocBtns = new();

        private void OnEnable() => EditorApplication.delayCall += TryRebuildGUI;

        private void TryRebuildGUI()
        {
            if (this == null) return;
            if (_content != null) return;
            CreateGUI();
        }

        private void CreateGUI()
        {
            rootVisualElement.Clear();
            _tocBtns.Clear();
            _content = null;

            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(kUxml);
            if (uxml == null)
            {
                rootVisualElement.Add(new Label($"[RateControl] Could not load {kUxml}"));
                return;
            }

            uxml.CloneTree(rootVisualElement);

            // Version subtitle
            var pkg = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(RateControlDocWindow).Assembly);
            var sub = rootVisualElement.Q<Label>("subtitle-label");
            if (sub != null) sub.text = pkg != null ? $"v{pkg.version}  ·  Setup Guide" : "Setup Guide";

            // TOC buttons
            var toc = rootVisualElement.Q("toc");
            _tocBtns.Clear();
            for (int i = 0; i < Pages.Length; i++)
            {
                var idx = i;
                var btn = new Button(() => SelectPage(idx)) { text = Pages[i].label };
                btn.AddToClassList("rc-toc-btn");
                toc.Add(btn);
                _tocBtns.Add(btn);
            }

            rootVisualElement.Q<Button>("github-btn").clicked +=
                () => Application.OpenURL("https://github.com/wagenheimer/UnityRateControl");

            _content = rootVisualElement.Q("content");
            SelectPage(0);
        }

        private void SelectPage(int idx)
        {
            if (idx < 0 || idx >= Pages.Length) return;
            _selectedPage = idx;
            for (int i = 0; i < _tocBtns.Count; i++)
            {
                if (i == idx) _tocBtns[i].AddToClassList("rc-toc-btn--active");
                else          _tocBtns[i].RemoveFromClassList("rc-toc-btn--active");
            }
            _content.Clear();
            _content.Add(Pages[idx].build());
        }

        // ── Page builders ─────────────────────────────────────────────────────────

        private static VisualElement BuildQuickStart()
        {
            var p = Page();
            p.Add(H1("Quick Start", "rc-h1--accent"));
            p.Add(Body("Get Rate Control running in your project in under 5 minutes."));
            p.Add(Gap());
            p.Add(H2("1 · Create a RateConfig asset"));
            p.Add(Body("Go to " + B("Tools → Wagenheimer → Rate Control → Create Config") + " — this creates a " +
                       B("RateConfig.asset") + " in your project."));
            p.Add(H2("2 · Create the Rate Dialog prefab"));
            p.Add(Body("Go to " + B("Tools → Wagenheimer → Rate Control → Create Default Dialog") + " — generates the prefab. " +
                       "Then drag it into the " + B("Dialog Prefab") + " field of your " +
                       C("RateConfig") + " asset in the Inspector. No " + C("Resources/") + " folder needed."));
            p.Add(Body("Edit the " + C("TextMeshProUGUI") + " labels directly in the prefab, or attach a localization " +
                       "component (e.g. I2 Localization's " + C("Localize") + "). " +
                       "The dialog script never overwrites label text at runtime."));
            p.Add(H2("3 · Set Distribution Channels"));
            p.Add(Body("Open RateConfig → " + B("Distribution Channels") + ". Choose the store for each desktop platform:"));
            p.Add(Bullets(
                "macOS → MacAppStore  or  Steam",
                "Windows → Steam  (or None for itch.io / direct download)",
                "Linux → Steam  (or None)",
                "Android and iOS are always active — no selection needed"));
            p.Add(H2("4 · Fill in Store IDs"));
            p.Add(Body("Fill in IDs for the platforms you publish to. See the " + B("Store IDs") + " page for where to find each one."));
            p.Add(H2("5 · Initialize in your bootstrap"));
            p.Add(Code(
                "using Wagenheimer.RateControl;\n\n" +
                "public class Bootstrap : MonoBehaviour\n{\n" +
                "    [SerializeField] RateConfig _config;\n\n" +
                "    void Awake() => RateControl.Initialize(_config);\n}"));
            p.Add(H2("6 · Log events at meaningful moments"));
            p.Add(Body("Call " + C("RateControl.LogEvent()") + " when the player does something positive — " +
                       "completing a level, winning a match, finishing a puzzle."));
            p.Add(Code("// e.g. in your LevelComplete handler:\nRateControl.LogEvent();"));
            p.Add(Gap(12));
            p.Add(Info("That's it. Rate Control handles platform detection, cooldowns, " +
                       "\"remind me later\" state, and opening the correct store automatically."));
            return p;
        }

        private static VisualElement BuildDistribution()
        {
            var p = Page();
            p.Add(H1("Distribution Channels", "rc-h1--orange"));
            p.Add(Body("The " + B("Distribution Channels") + " section in RateConfig selects which store " +
                       "mechanism is used per desktop platform."));
            p.Add(Gap());
            p.Add(H2("Mobile — always active"));
            p.Add(TableEl(new[,] {
                { "Platform",              "Mechanism",                    "Config needed" },
                { "Android (Google Play)", "Google Play In-App Review",    "AndroidPackageId (optional)" },
                { "Android (Amazon)",      "Auto-detected at runtime",     "none — uses Application.identifier" },
                { "iOS",                   "SKStoreReviewManager",         "iOSAppId (for fallback URL)" },
                { "WSA (Windows Store)",   "ms-windows-store:// URI",      "none" },
            }));
            p.Add(H2("Desktop — choose a channel"));
            p.Add(TableEl(new[,] {
                { "Platform", "Channel",     "What it opens" },
                { "macOS",   "MacAppStore",  "macappstore:// review URL  (needs MacAppStoreId)" },
                { "macOS",   "Steam",        "Steam review page  (needs SteamAppId)" },
                { "macOS",   "None",         "Rate skipped — silent no-op" },
                { "Windows", "Steam",        "Steam review page  (needs SteamAppId)" },
                { "Windows", "None",         "Rate skipped — silent no-op" },
                { "Linux",   "Steam",        "Steam review page  (needs SteamAppId)" },
                { "Linux",   "None",         "Rate skipped — silent no-op" },
            }));
            p.Add(Gap());
            p.Add(H2("Build-time warnings"));
            p.Add(Body("Before every build, " + C("RateConfigValidator") + " checks your config and logs a warning when:"));
            p.Add(Bullets(
                "The channel for the active build target is None",
                "Channel is Steam but SteamAppId is empty",
                "Channel is MacAppStore but MacAppStoreId is empty",
                "Building for iOS with an empty iOSAppId"));
            p.Add(Info("Warnings are advisory — they do not block the build. " +
                       "None is a valid choice when you intentionally skip rate on a platform."));
            return p;
        }

        private static VisualElement BuildStoreIds()
        {
            var p = Page();
            p.Add(H1("Store IDs", "rc-h1--accent"));
            p.Add(Body("Found in the " + B("Store IDs") + " section of RateConfig. " +
                       "All fields are optional where Rate Control can auto-detect the value at runtime."));
            p.Add(Gap());
            p.Add(H2("Android Package ID", "rc-h2--green"));
            p.Add(Body("Leave empty — Rate Control uses " + C("Application.identifier") + " automatically. " +
                       "Only set if your package name differs from the Unity project identifier."));
            p.Add(Hint("Example: com.mystudio.mygame"));
            p.Add(H2("iOS App ID", "rc-h2--silver"));
            p.Add(Body("Numeric Apple ID used as a fallback URL when SKStoreReviewManager is unavailable."));
            p.Add(Body(B("Where to find:") + " App Store Connect → [your app] → App Information → Apple ID"));
            p.Add(Hint("Example: 123456789"));
            p.Add(H2("Mac App Store ID", "rc-h2--silver"));
            p.Add(Body("Same numeric Apple ID as iOS for universal apps. Builds the " + C("macappstore://") + " review URL."));
            p.Add(Body(B("Where to find:") + " App Store Connect → [your app] → App Information → Apple ID"));
            p.Add(H2("Steam App ID", "rc-h2--steam"));
            p.Add(Body("The numeric Steam Application ID. Used by macOS / Windows / Linux Steam builds."));
            p.Add(Body(B("Where to find:") + " Steamworks dashboard — the number after " + C("/apps/") + " in the URL."));
            p.Add(Hint("Example: 1203050  →  store.steampowered.com/app/1203050/reviews/"));
            return p;
        }

        private static VisualElement BuildMoreGames()
        {
            var p = Page();
            p.Add(H1("More Games", "rc-h1--green"));
            p.Add(Body("Call " + C("RateControl.ShowMoreGames()") + " (e.g. from a \"More Games\" button) " +
                       "to open your publisher page on the relevant store."));
            p.Add(Gap());
            p.Add(H2("Google Play  —  Developer name", "rc-h2--green"));
            p.Add(Body("Your publisher name exactly as shown on Google Play. " +
                       "Auto-builds " + C("market://search?q=pub:{name}") + "."));
            p.Add(Body(B("Where to find:") + " play.google.com/console → Setup → App info → Developer name"));
            p.Add(Hint("Example: Pixel Crate Games"));
            p.Add(H2("Amazon Appstore  —  automatic", "rc-h2--orange"));
            p.Add(Body("No configuration needed. Uses " + C("Application.identifier") + " automatically."));
            p.Add(H2("Apple App Store / Mac  —  Developer ID", "rc-h2--silver"));
            p.Add(Body("Numeric Apple Developer ID. Auto-builds " + C("apps.apple.com/developer/id{id}") + "."));
            p.Add(Body(B("Fastest way:") + " apps.apple.com → search your app → click developer name → copy number after " + C("/id") + " in the URL."));
            p.Add(Hint("Example: 1780103848"));
            p.Add(H2("Windows Store  —  Publisher display name", "rc-h2--accent"));
            p.Add(Body("Your publisher display name from Microsoft Partner Center. " +
                       "Auto-builds " + C("ms-windows-store://search/?query={name}") + "."));
            p.Add(Body(B("Where to find:") + " partner.microsoft.com/dashboard → [app] → Product identity → Publisher display name"));
            p.Add(H2("Steam  —  Developer slug", "rc-h2--steam"));
            p.Add(Body("The slug from your developer page URL (part after " + C("/developer/") + "). Covers Win, macOS, and Linux."));
            p.Add(Body(B("Where to find:") + " Open store.steampowered.com/developer/YOUR_SLUG and copy the slug from the URL."));
            p.Add(Hint("Example: sevensailsgames"));
            p.Add(H2("Fallback / Website"));
            p.Add(Body("Used when no platform-specific field is set, or for sideloaded builds. Any URL."));
            return p;
        }

        private static VisualElement BuildThresholds()
        {
            var p = Page();
            p.Add(H1("Trigger Thresholds", "rc-h1--yellow"));
            p.Add(Body("These values control when the rate prompt appears."));
            p.Add(Gap());
            p.Add(H2("Events Per Prompt"));
            p.Add(Body("Calls to " + C("RateControl.LogEvent()") + " needed before the prompt is queued."));
            p.Add(Hint("Recommended: 5–15.  Default: 10"));
            p.Add(H2("Starts Before First Prompt"));
            p.Add(Body("Minimum app launches before the very first prompt."));
            p.Add(Hint("Recommended: 3–5.  Default: 3"));
            p.Add(H2("Starts Before Subsequent Prompts"));
            p.Add(Body("Minimum launches between re-prompts (e.g. after \"Remind Me Later\")."));
            p.Add(Hint("Recommended: 7–14.  Default: 8"));
            p.Add(H2("Remind Later Cooldown Days"));
            p.Add(Body("Real calendar days before re-showing after \"Remind Me Later\". Set to 0 to rely only on session count."));
            p.Add(Hint("Recommended: 3–7.  Default: 3"));
            p.Add(H2("Require Event Before Prompt"));
            p.Add(Body("On (default): reaching the start count only makes the player eligible. The prompt is queued at the next " +
                       C("LogEvent()") + " of the session, so it never pops at launch."));
            p.Add(Hint("Scene filters, setbacks and the crash guard: see \"When & Where It Shows\"."));
            return p;
        }

        private static VisualElement BuildWhenWhere()
        {
            var p = Page();
            p.Add(H1("When & Where It Shows", "rc-h1--accent"));
            p.Add(Body("Thresholds only " + B("queue") + " the prompt. A queued prompt is re-checked every second and appears " +
                       "only when every gate below is open."));
            p.Add(Gap());

            p.Add(H2("Moments: LogEvent and LogSetback"));
            p.Add(TableEl(new[,]
            {
                { "Call",            "Counts",          "Use it when" },
                { "LogEvent()",      "EventCount +1",   "a good moment: level complete, match won, record" },
                { "LogSetback()",    "nothing",         "a bad moment: level lost, out of lives, puzzle failed" },
            }));
            p.Add(Body("After " + C("LogSetback()") + " a queued prompt waits for the next " + C("LogEvent()") +
                       ": the player is never asked right after losing. Optional — games that never call it behave as before."));
            p.Add(Code(
                "// level won\nRateControl.LogEvent();\n\n" +
                "// level lost\nRateControl.LogSetback();"));
            p.Add(Hint("Example: level 10 completes the window → prompt queued → next level lost → back in the hub the prompt " +
                       "waits → next level won → it shows in the hub."));

            p.Add(H2("Scene gates"));
            p.Add(Bullets(
                B("Never Prompt On Startup Screens") + " (default on): never on build index 0, the scene the game started in, " +
                    "or splash / preload / loading / main menu / title scenes.",
                B("Ignored Scenes") + ": never prompt there (menus, loading, gameplay levels, cutscenes).",
                B("Allowed Scenes") + ": when the list has entries, prompt ONLY there — e.g. the hub the player returns to " +
                    "after a level (" + C("school") + ", " + C("map") + ", " + C("lobby") + "). A scene listed here is exempt " +
                    "from the startup-name guess, never from build index 0.",
                B("Scene Settle Seconds") + " (default 1.5): the scene must be open this long, so it never pops mid-transition."));
            p.Add(Info("The RateConfig inspector lists every Build Settings scene as CAN PROMPT or BLOCKED, warns about menus " +
                       "or gameplay scenes that can still prompt, and its Suggest Ignored / Suggest Allowed (Hub) buttons fill " +
                       "the lists from scene names. Matching ignores case."));

            p.Add(H2("Crash guard"));
            p.Add(Body(B("Skip Session After Crash") + " (default on): when the previous session ended without the app " +
                       "being paused or closed, the whole next session skips the prompt. A player who just crashed is the " +
                       "worst person to ask."));

            p.Add(H2("Blocker"));
            p.Add(Body("Your " + C("IRateBlocker.CanShowRate()") + " is the last gate: return false during tutorials, " +
                       "dialogs or anything else the game knows about."));

            p.Add(H2("Why is it not showing?"));
            p.Add(Body("The in-game debug overlay (Editor / development builds) and " + C("RateControl.Instance.PendingBlockReason") +
                       " say exactly which gate is closed. The console also logs " + C("Prompt queued, waiting: …") +
                       " each time the reason changes."));
            return p;
        }

        private static VisualElement BuildAnalyticsCloud()
        {
            var p = Page();
            p.Add(H1("Analytics & Cloud Save", "rc-h1--green"));

            p.Add(H2("Funnel events"));
            p.Add(TableEl(new[,]
            {
                { "Event",                        "When" },
                { "rate_prompt_queued",           "thresholds met, waiting for an allowed scene" },
                { "rate_prompt_shown",            "the prompt appeared (Forced = true for F8 / ForceShowPrompt)" },
                { "rate_prompt_rated",            "Rate Now" },
                { "rate_prompt_later",            "Remind Me Later" },
                { "rate_prompt_declined",         "No Thanks" },
                { "rate_prompt_session_skipped",  "the session will not prompt (previous one crashed)" },
            }));
            p.Add(Body("Each event carries scene, show / event / start counts and app version."));
            p.Add(Code(
                "RateControl.OnAnalyticsEvent += e =>\n" +
                "    MyAnalytics.Track(e.EventName, (\"scene\", e.Scene), (\"shows\", e.ShowCount));"));
            p.Add(Body("Or implement " + C("IRateAnalytics") + " on a MonoBehaviour (found automatically) or pass it to " +
                       C("Initialize(analytics: …)") + "."));
            p.Add(Info("With Sentry for Unity 4.10+ installed, every step is also added as a Sentry breadcrumb automatically — " +
                       "error reports show whether the rate prompt was on screen."));

            p.Add(H2("Cloud save"));
            p.Add(Body("The whole state is one JSON value in PlayerPrefs: " + C("{StorageKeyPrefix}.State") + ". " +
                       "Upload it when it changes and merge the downloaded copy back, so a reinstall or a second device " +
                       "never asks a player who already rated."));
            p.Add(Code(
                "RateControl.OnStateChanged += json => MyCloudSave.Put(\"rate\", json);\n\n" +
                "// after download — merges: higher counters win, \"don't ask\" on either side wins,\n" +
                "// the later Remind Me Later date wins\n" +
                "RateControl.ImportState(MyCloudSave.Get(\"rate\"));"));
            p.Add(Hint("RateControl.ExportState() returns the current JSON. Versions up to 1.26 saved one key per field; " +
                       "those are read once and left in place."));
            return p;
        }

        private static VisualElement BuildApi()
        {
            var p = Page();
            p.Add(H1("Runtime API", "rc-h1--accent"));
            p.Add(Body("All public methods are on the static " + C("RateControl") + " class."));
            p.Add(Gap());
            p.Add(H2("Initialize"));
            p.Add(Code(
                "// Call once in Awake(). DontDestroyOnLoad is applied automatically.\n" +
                "RateControl.Initialize(rateConfig);\n\n" +
                "// Optional overloads:\n" +
                "RateControl.Initialize(config, blocker: myBlocker);\n" +
                "RateControl.Initialize(config, opener: myOpener);\n" +
                "RateControl.Initialize(config, dialog: myDialogInstance);"));
            p.Add(H2("LogEvent / LogSetback"));
            p.Add(Code(
                "// Call at meaningful positive moments (level complete, puzzle solved, etc.).\n" +
                "RateControl.LogEvent();\n\n" +
                "// Optional: after a defeat, a queued prompt waits for the next LogEvent().\n" +
                "RateControl.LogSetback();"));
            p.Add(H2("ShowMoreGames"));
            p.Add(Code("RateControl.ShowMoreGames();"));
            p.Add(H2("RateNow"));
            p.Add(Code(
                "// Opens the store review page / In-App Review directly.\n" +
                "// Wire this to a \"Rate Us\" button in your settings menu.\n" +
                "RateControl.RateNow();"));
            p.Add(H2("ForceShowPrompt"));
            p.Add(Code(
                "// Shows the dialog now, bypassing thresholds and gates (QA). F8 does the same in Play Mode.\n" +
                "RateControl.Instance.ForceShowPrompt();"));
            p.Add(H2("ResetAll"));
            p.Add(Code(
                "// Clears the saved state — use during development to test the full flow.\n" +
                "RateControl.ResetAll();"));
            p.Add(H2("Diagnostics"));
            p.Add(Code(
                "RateControl.Instance.PendingBlockReason       // why a queued prompt is waiting\n" +
                "RateControl.Instance.SceneBlockReason         // why this scene cannot prompt\n" +
                "RateControl.Instance.SessionSuppressedReason  // e.g. previous session crashed\n" +
                "RateControl.Instance.State                    // copy of the saved state"));
            p.Add(H2("Storage Key Prefix"));
            p.Add(Body("Rate Control stores state in " + C("PlayerPrefs") + " using the prefix in " +
                       B("Storage Key Prefix") + ". Use a unique value per game to avoid collisions."));
            p.Add(Hint("Format: Studio.GameName.Rate   e.g. PixelCrate.NordStorm.Rate"));
            return p;
        }

        private static VisualElement BuildCustomDialog()
        {
            var p = Page();
            p.Add(H1("Custom Dialog", "rc-h1--green"));
            p.Add(Body("To replace the built-in dialog UI, create a prefab with a component that inherits from " + C("RateDialog") + "."));
            p.Add(Gap());
            p.Add(H2("1 · Inherit from RateDialog"));
            p.Add(Body("Override " + C("Show()") + " and " + C("Hide()") + ". " +
                       "The three button callbacks are already implemented in the base class — " +
                       "just wire your Unity buttons to them:"));
            p.Add(Code(
                "public class MyRateDialog : RateDialog\n{\n" +
                "    public override void Show() { /* animate in */ }\n" +
                "    public override void Hide() { /* animate out */ }\n\n" +
                "    // Wire buttons in the prefab:\n" +
                "    //   Rate Now   → OnRateNow()\n" +
                "    //   Remind Me  → OnRemindLater()\n" +
                "    //   No Thanks  → OnNoThanks()\n}"));
            p.Add(H2("2 · Assign in RateConfig"));
            p.Add(Body("Drag the prefab into the " + B("Dialog Prefab") + " field of your " +
                       C("RateConfig") + " asset. The package instantiates it automatically — " +
                       "no " + C("Resources/") + " folder needed."));
            p.Add(H2("Alternative · Pass a scene instance directly"));
            p.Add(Body("Use this when the dialog must live inside your canvas for correct UI sorting:"));
            p.Add(Code(
                "var dialog = Instantiate(rateConfig.DialogPrefab, myCanvas.transform, false);\n" +
                "RateControl.Initialize(config, dialog: dialog);"));
            p.Add(Gap());
            p.Add(H2("Text & Localization"));
            p.Add(Body(B("DefaultRateDialog does not set any text at runtime.") + " " +
                       "All labels are owned by the prefab, so any localization system works without extra configuration:"));
            p.Add(Bullets(
                "I2 Localization — attach a Localize component to each TextMeshProUGUI label in the prefab",
                "Unity Localization — use a LocalizeStringEvent on each label",
                "Manual — set text directly in the prefab; it will never be overwritten"));
            p.Add(Info("The old \"Default Text\" Inspector fields were removed in v1.2.21 to avoid " +
                       "overwriting localized strings on Awake."));
            return p;
        }

        private static VisualElement BuildAdvanced()
        {
            var p = Page();
            p.Add(H1("Advanced / Extending", "rc-h1--silver"));
            p.Add(Gap());
            p.Add(H2("Custom Store Opener  (IRateStoreOpener)"));
            p.Add(Body("Implement " + C("IRateStoreOpener") + " to override how the store is opened."));
            p.Add(Code(
                "public class MyOpener : IRateStoreOpener\n{\n" +
                "    public IEnumerator OpenRatePage()\n    {\n" +
                "        // your logic here\n        yield break;\n    }\n" +
                "    public void OpenMoreGames() { /* your logic */ }\n}\n\n" +
                "RateControl.Initialize(config, opener: new MyOpener());"));
            p.Add(H2("Custom Blocker  (IRateBlocker)"));
            p.Add(Body("Implement " + C("IRateBlocker") + " to suppress the prompt based on game state."));
            p.Add(Code(
                "public class MyBlocker : IRateBlocker\n{\n" +
                "    public bool IsBlocked => TutorialManager.IsActive || BossManager.InFight;\n}\n\n" +
                "RateControl.Initialize(config, blocker: new MyBlocker());"));
            p.Add(H2("Google Play In-App Review"));
            p.Add(Body("The native flow is used automatically when " + C("com.google.play.review") +
                       " is in your project. The asmdef " + C("versionDefines") + " entry auto-defines " +
                       C("RATECONTROL_GOOGLE_PLAY_REVIEW") + " — no manual scripting define needed. " +
                       "Without it, falls back to " + C("market://details?id={packageId}") + "."));
            return p;
        }

        // ── UI helpers ────────────────────────────────────────────────────────────

        private static VisualElement Page()
        {
            var e = new VisualElement();
            e.style.flexGrow = 1;
            return e;
        }

        private static Label H1(string text, string colorClass = null)
        {
            var l = new Label(text);
            l.AddToClassList("rc-h1");
            if (colorClass != null) l.AddToClassList(colorClass);
            return l;
        }

        private static Label H2(string text, string colorClass = null)
        {
            var l = new Label(text);
            l.AddToClassList("rc-h2");
            if (colorClass != null) l.AddToClassList(colorClass);
            return l;
        }

        private static Label Body(string text)
        {
            var l = new Label(text);
            l.AddToClassList("rc-body");
            return l;
        }

        private static Label Hint(string text)
        {
            var l = new Label(text);
            l.AddToClassList("rc-hint");
            return l;
        }

        private static VisualElement Code(string code)
        {
            var box = new VisualElement();
            box.AddToClassList("rc-code");

            var header = new VisualElement();
            header.AddToClassList("rc-code__header");

            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            header.Add(spacer);

            var copyBtn = new Button();
            copyBtn.AddToClassList("rc-code__copy-btn");
            RateControlUIStyle.ApplyIconText(copyBtn, "Copy");
            copyBtn.clicked += () =>
            {
                GUIUtility.systemCopyBuffer = code;
                RateControlUIStyle.ApplyIconText(copyBtn, "✓ Copied");
                copyBtn.schedule.Execute(() => RateControlUIStyle.ApplyIconText(copyBtn, "Copy")).StartingIn(1500);
            };
            header.Add(copyBtn);
            box.Add(header);

            var l = new Label(code);
            l.AddToClassList("rc-code__text");
            box.Add(l);
            return box;
        }

        private static VisualElement Info(string text)
        {
            var box = new VisualElement();
            box.AddToClassList("rc-info");
            var l = new Label("ℹ  " + text);
            l.AddToClassList("rc-info__text");
            box.Add(l);
            return box;
        }

        private static VisualElement Bullets(params string[] items)
        {
            var box = new VisualElement();
            box.AddToClassList("rc-bullets");
            foreach (var item in items)
            {
                var l = new Label("•  " + item);
                l.AddToClassList("rc-bullet");
                box.Add(l);
            }
            return box;
        }

        private static VisualElement Gap(float h = 10)
        {
            var e = new VisualElement();
            e.AddToClassList(h > 10 ? "rc-gap--lg" : "rc-gap");
            return e;
        }

        private static VisualElement TableEl(string[,] data)
        {
            int rows = data.GetLength(0), cols = data.GetLength(1);
            var t = new VisualElement();
            t.AddToClassList("rc-table");
            for (int r = 0; r < rows; r++)
            {
                bool hdr = r == 0;
                var row = new VisualElement();
                row.AddToClassList("rc-table-row");
                if (hdr)         row.AddToClassList("rc-table-row--header");
                else if (r % 2 != 0) row.AddToClassList("rc-table-row--alt");
                for (int c = 0; c < cols; c++)
                {
                    var cell = new Label(data[r, c]);
                    cell.AddToClassList("rc-table-cell");
                    if (hdr) cell.AddToClassList("rc-table-cell--header");
                    row.Add(cell);
                }
                t.Add(row);
            }
            return t;
        }

        private static string B(string t) => $"<b>{t}</b>";
        private static string C(string t) => $"<color=#7EC8E3>{t}</color>";
    }
}
