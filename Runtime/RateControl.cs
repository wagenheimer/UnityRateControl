using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Wagenheimer.RateControl
{
    /// <summary>
    /// Core rate-prompt service. Initialize once from your game bootstrap and call
    /// <see cref="LogEvent"/> wherever meaningful events occur (e.g. level completions).
    ///
    /// <b>Minimal setup:</b>
    /// <code>
    /// // In your bootstrap MonoBehaviour.Awake():
    /// RateControl.Initialize(myRateConfig, blocker: this, version: this);
    ///
    /// // After each level or meaningful session:
    /// RateControl.LogEvent();
    /// </code>
    ///
    /// <b>PlayerPrefs keys</b> are namespaced using <see cref="RateConfig.StorageKeyPrefix"/>
    /// to avoid collisions between multiple games using this package.
    ///
    /// <b>Editor testing:</b> press <b>F8</b> in Play Mode to force the prompt immediately.
    /// Inspect the "Rate Control" GameObject at runtime to see live state.
    /// </summary>
    [AddComponentMenu("Tools/Rate Control")]
    public sealed partial class RateControl : MonoBehaviour
    {
        // ── Events ────────────────────────────────────────────────────────────────

        /// <summary>Fired when all thresholds are met and the dialog is ready to show.</summary>
        public static event Action OnPromptRequested;

        /// <summary>Fired after the user taps "Rate Now" (before the store page opens).</summary>
        public static event Action OnUserRated;

        /// <summary>Fired after the user taps "Remind Me Later".</summary>
        public static event Action OnUserRemindedLater;

        /// <summary>Fired after the user taps "No Thanks".</summary>
        public static event Action OnUserDeclined;

        // ── Singleton ─────────────────────────────────────────────────────────────

        /// <summary>The active instance. Null before <see cref="Initialize"/> is called.</summary>
        public static RateControl Instance { get; private set; }

        // ── Inspector state (read-only at runtime) ────────────────────────────────

        [Header("Runtime State (read-only)")]
        [SerializeField] private RateState _state = new RateState();

        /// <summary>When true, no further prompts will be shown until a new app version is detected.</summary>
        public bool DontAsk
        {
            get => _state.DontAsk;
            set { var n = _state.Clone(); n.DontAsk = value; Commit(n); }
        }

        public string LastVersionRated
        {
            get => _state.LastVersionRated;
            set { var n = _state.Clone(); n.LastVersionRated = value ?? ""; Commit(n); }
        }

        /// <summary>A copy of the saved state (counters, decisions, dates).</summary>
        public RateState State => _state.Clone();

        // ── Diagnostics & State Inspection (Debug / QA) ───────────────────────────

        /// <summary>Current cumulative event counter.</summary>
        public int EventCount => _state.EventCount;

        /// <summary>Current session/start counter.</summary>
        public int StartCount => _state.StartCount;

        /// <summary>Total number of times the rate prompt has been displayed.</summary>
        public int ShowCount => _state.ShowCount;

        /// <summary>ISO 8601 timestamp string until which prompts are suppressed after "Remind Me Later".</summary>
        public string RemindLaterUntil => _state.RemindLaterUntil;

        /// <summary>True if a prompt is queued waiting for scene and blocker clearance.</summary>
        public bool IsPendingPrompt => _pendingPrompt;

        /// <summary>Active configuration asset.</summary>
        public RateConfig Config => _config;

        /// <summary>Active rate blocker instance.</summary>
        public IRateBlocker Blocker => _blocker;

        /// <summary>Active version provider instance.</summary>
        public IRateVersionProvider VersionProvider => _versionProvider;

        /// <summary>Active store opener instance.</summary>
        public IRateStoreOpener StoreOpener => _storeOpener;

        /// <summary>Active rate dialog UI instance.</summary>
        public RateDialog Dialog => _dialog;

        /// <summary>True if currently within the "Remind Me Later" cooldown period.</summary>
        public bool InRemindCooldown => RatePromptRules.InRemindCooldown(_state, DateTime.UtcNow);

        /// <summary>
        /// True if the active scene is NOT allowed to show the prompt: it is in
        /// <see cref="RateConfig.BlacklistedScenes"/>, or <see cref="RateConfig.AllowedScenes"/> is set and does not list it.
        /// </summary>
        public bool IsSceneBlacklisted => _config != null && GetSceneBlockReason() != null;

        /// <summary>Why the active scene cannot show the prompt, or null when it can.</summary>
        public string SceneBlockReason => _config != null ? GetSceneBlockReason() : null;

        /// <summary>
        /// Why a queued prompt is still waiting (scene, blocker, settle time, waiting for an event), or null
        /// when nothing is queued or it is about to show. Shown by the debug overlay.
        /// </summary>
        public string PendingBlockReason { get; private set; }

        /// <summary>True once <see cref="LogEvent"/> has been called in this app session.</summary>
        public bool EventLoggedThisSession => _session.PositiveEventLogged;

        /// <summary>Non-null when this session will not prompt at all (e.g. the previous session crashed).</summary>
        public string SessionSuppressedReason => _session.SuppressedReason;

        /// <summary>True when the latest moment was <see cref="LogSetback"/>: a queued prompt waits for the next LogEvent().</summary>
        public bool LastMomentWasSetback => _session.LastMomentWasSetback;

        /// <summary>Names of the analytics receivers in use (IRateAnalytics, Sentry), for diagnostics.</summary>
        public string[] AnalyticsReceivers => _analytics.ConvertAll(a => a.GetType().Name).ToArray();

        /// <summary>True if the active blocker allows displaying the prompt.</summary>
        public bool BlockerAllowsPrompt => _blocker != null && _blocker.CanShowRate();

        // ── Dependencies ──────────────────────────────────────────────────────────

        private RateConfig _config;
        private IRateBlocker _blocker;
        private IRateVersionProvider _versionProvider;
        private IRateStoreOpener _storeOpener;
        private RateDialog _dialog;
        private RateDialog _dialogPrefab;

        private bool _blockerExplicit;
        private bool _versionExplicit;

        private bool _pendingPrompt;
        private readonly RateSession _session = new RateSession();
        private readonly System.Collections.Generic.List<IRateAnalytics> _analytics = new System.Collections.Generic.List<IRateAnalytics>();
        private float _sceneActiveSince;
        private string _bootSceneName;

        // ── Initialize ────────────────────────────────────────────────────────────

        /// <summary>
        /// Bootstraps the rate system. Call once from your game bootstrap
        /// (e.g. a persistent MonoBehaviour's <c>Awake</c>).
        /// Safe to call multiple times — subsequent calls are ignored with a warning.
        ///
        /// All parameters except <paramref name="config"/> are optional.
        /// </summary>
        /// <param name="config">Required: ScriptableObject with platform and threshold settings.</param>
        /// <param name="blocker">Prevents the prompt during modals or gameplay. Defaults to always-allow.</param>
        /// <param name="version">Custom version source. Defaults to <c>Application.version</c>.</param>
        /// <param name="opener">Custom store-page opener. Defaults to built-in multi-platform implementation.</param>
        /// <param name="dialog">
        /// Custom dialog component. If null, the system loads <see cref="RateConfig.DialogResourcePath"/>
        /// from Resources. If that prefab is also missing, subscribe to <see cref="OnPromptRequested"/>
        /// to implement a fully custom show flow.
        /// </param>
        /// <param name="analytics">Optional receiver of the rate funnel events (see <see cref="OnAnalyticsEvent"/>).</param>
        public static void Initialize(
            RateConfig config = null,
            IRateBlocker blocker = null,
            IRateVersionProvider version = null,
            IRateStoreOpener opener = null,
            RateDialog dialog = null,
            IRateAnalytics analytics = null)
        {
            if (Instance != null)
            {
                Debug.LogWarning("[RateControl] Initialize() called more than once. Ignoring.");
                return;
            }

            if (config == null)
            {
                config = Resources.Load<RateConfig>("RateConfig");
                if (config == null)
                {
                    Debug.LogError("[RateControl] Initialize() requires a RateConfig asset (passed as parameter or placed in Resources/RateConfig). Rate system disabled.");
                    return;
                }
            }

            var go = new GameObject("Rate Control");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<RateControl>();
            Instance.Boot(config, blocker, version, opener, dialog, analytics);

            Debug.Log($"[RateControl] Initialized. EventsPerPrompt={config.EventsPerPrompt} KeyPrefix={config.StorageKeyPrefix}");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInit()
        {
            if (Instance != null) return;
            var cfg = Resources.Load<RateConfig>("RateConfig");
            if (cfg != null && cfg.AutoInitialize)
            {
                Debug.Log("[RateControl] Auto-initializing via RateConfig.AutoInitialize...");
                Initialize(cfg);
            }
        }

        private void Boot(RateConfig config, IRateBlocker blocker, IRateVersionProvider version, IRateStoreOpener opener,
            RateDialog dialog, IRateAnalytics analytics)
        {
            if (analytics != null) _analytics.Add(analytics);
#if RATECONTROL_SENTRY
            _analytics.Add(new SentryRateAnalytics());
#endif
            _config          = config;
            _blockerExplicit = blocker != null;
            _versionExplicit = version != null;
            _blocker         = blocker          ?? AlwaysAllowBlocker.Instance;
            _versionProvider = version          ?? ApplicationVersionProvider.Instance;
            _storeOpener     = opener           ?? new DefaultRateStoreOpener(config);

            DiscoverServices();

            BootState();

            // An explicit dialog wins. Otherwise the prefab is instantiated now when the game already
            // offers a parent canvas, or lazily on the first prompt (the canvas may not exist yet).
            _dialog = dialog;
            if (_dialog == null)
            {
                _dialogPrefab = ResolveDialogPrefab();
                if (_dialogPrefab != null && _blocker is IRateCanvasProvider provider && provider.GetDialogParent() != null)
                    EnsureDialogInstance();
            }

            if (_config.EnableDebugOverlay && (Application.isEditor || Debug.isDebugBuild))
            {
                EnsureDebugOverlay();
            }

            _sceneActiveSince = Time.realtimeSinceStartup;
            _bootSceneName = SceneManager.GetActiveScene().name;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;

            StartCoroutine(PollLoop());
        }

        private void OnDestroy()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            if (Instance == this) Instance = null;
        }

        private void OnActiveSceneChanged(Scene from, Scene to) => _sceneActiveSince = Time.realtimeSinceStartup;

        /// <summary>
        /// Attaches a <see cref="UI.RateDebugOverlay"/> to the Rate Control GameObject if one does not
        /// already exist anywhere in the scene. Called automatically from <see cref="Boot"/> when
        /// <see cref="RateConfig.EnableDebugOverlay"/> is true in Editor or Development Builds.
        /// </summary>
        private void EnsureDebugOverlay()
        {
#if WAGENHEIMER_DEBUGKIT // without com.wagenheimer.debugkit there is no overlay to attach
            if (Wagenheimer.DebugKit.DebugKit.IsStripped)
                return;

            if (GetComponent<UI.RateDebugOverlay>() == null && FindObjectOfType<UI.RateDebugOverlay>() == null)
            {
                gameObject.AddComponent<UI.RateDebugOverlay>();
            }
#endif
        }

        /// <summary>
        /// Finds scene MonoBehaviours implementing the optional service interfaces when they were not
        /// passed to <see cref="Initialize"/>. Enables zero-code setups with <see cref="RateConfig.AutoInitialize"/>.
        /// </summary>
        private void DiscoverServices()
        {
            if (!_config.AutoDiscoverServices) return;

            foreach (var behaviour in FindAllBehaviours())
            {
                if (behaviour == null || behaviour == this) continue;

                if (!_blockerExplicit && _blocker == AlwaysAllowBlocker.Instance && behaviour is IRateBlocker b)
                {
                    _blocker = b;
                    Debug.Log($"[RateControl] Auto-discovered IRateBlocker on '{behaviour.GetType().Name}'.");
                }

                if (behaviour is IRateAnalytics a && !_analytics.Contains(a))
                {
                    _analytics.Add(a);
                    Debug.Log($"[RateControl] Auto-discovered IRateAnalytics on '{behaviour.GetType().Name}'.");
                }

                if (!_versionExplicit && _versionProvider == ApplicationVersionProvider.Instance && behaviour is IRateVersionProvider v)
                {
                    _versionProvider = v;
                    Debug.Log($"[RateControl] Auto-discovered IRateVersionProvider on '{behaviour.GetType().Name}'.");
                }
            }

            // A canvas provider that is not the blocker is wrapped so InstantiateDialog can still use it.
            if (!(_blocker is IRateCanvasProvider))
            {
                foreach (var behaviour in FindAllBehaviours())
                {
                    if (behaviour is IRateCanvasProvider canvasProvider && behaviour != this)
                    {
                        _blocker = new CanvasProviderBlocker(_blocker, canvasProvider);
                        Debug.Log($"[RateControl] Auto-discovered IRateCanvasProvider on '{behaviour.GetType().Name}'.");
                        break;
                    }
                }
            }
        }

        private static MonoBehaviour[] FindAllBehaviours()
        {
#if UNITY_2023_1_OR_NEWER
            return FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
#else
            return FindObjectsOfType<MonoBehaviour>();
#endif
        }

        private RateDialog ResolveDialogPrefab()
        {
            if (_config.DialogPrefab != null) return _config.DialogPrefab;

            var path = _config.DialogResourcePath;
            var prefab = string.IsNullOrEmpty(path) ? null : Resources.Load<RateDialog>(path);
            if (prefab == null)
            {
                Debug.LogWarning($"[RateControl] No RateDialog prefab found (RateConfig.DialogPrefab is empty and Resources/{path} is missing). " +
                                 "Create one via Tools > Wagenheimer > Rate Control > Create Default Prefab, " +
                                 "or subscribe to RateControl.OnPromptRequested for a custom show flow.");
            }
            return prefab;
        }

        private void EnsureDialogInstance()
        {
            if (_dialog != null || _dialogPrefab == null) return;
            _dialog = InstantiateDialog(_dialogPrefab);
            _dialog.gameObject.SetActive(false);
            Debug.Log($"[RateControl] Dialog '{_dialogPrefab.name}' instantiated.");
        }

        private sealed class CanvasProviderBlocker : IRateBlocker, IRateCanvasProvider
        {
            private readonly IRateBlocker _inner;
            private readonly IRateCanvasProvider _canvas;

            public CanvasProviderBlocker(IRateBlocker inner, IRateCanvasProvider canvas)
            {
                _inner = inner;
                _canvas = canvas;
            }

            public bool CanShowRate() => _inner.CanShowRate();
            public Transform GetDialogParent() => (_canvas as UnityEngine.Object) != null ? _canvas.GetDialogParent() : null;
        }

        /// <summary>
        /// Instantiates the dialog under the game's canvas when the blocker implements
        /// <see cref="IRateCanvasProvider"/> and returns a parent (e.g. a front canvas that already
        /// handles scaling, sorting and scene persistence). Otherwise falls back to a standalone
        /// root object with its own overlay canvas.
        /// </summary>
        private RateDialog InstantiateDialog(RateDialog prefab)
        {
            var parent = (_blocker as IRateCanvasProvider)?.GetDialogParent();
            if (parent != null)
            {
                var child = Instantiate(prefab, parent, false);
                child.transform.SetAsLastSibling();
                return child;
            }

            var instance = Instantiate(prefab);
            EnsureCanvas(instance.gameObject);
            DontDestroyOnLoad(instance.gameObject);
            return instance;
        }

        private static void EnsureCanvas(GameObject go)
        {
            if (go.TryGetComponent<Canvas>(out var existing))
            {
                // Without a scaler an overlay dialog is tiny on phones.
                if (existing.isRootCanvas && existing.renderMode != RenderMode.WorldSpace &&
                    go.GetComponent<UnityEngine.UI.CanvasScaler>() == null)
                    CopyGameScaler(go.AddComponent<UnityEngine.UI.CanvasScaler>());
                return;
            }
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode  = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = go.AddComponent<UnityEngine.UI.CanvasScaler>();
            CopyGameScaler(scaler);
            go.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            Debug.Log("[RateControl] Dialog prefab has no Canvas — added ScreenSpaceOverlay automatically. " +
                      "To control sorting or scaling, add a Canvas to the prefab root or implement IRateCanvasProvider.");
        }

        /// <summary>
        /// Matches the scaling of the game's own root canvas so a dialog designed for the game UI keeps its
        /// size. Falls back to Scale With Screen Size at 1920x1080.
        /// </summary>
        private static void CopyGameScaler(UnityEngine.UI.CanvasScaler target)
        {
#if UNITY_2023_1_OR_NEWER
            var scalers = FindObjectsByType<UnityEngine.UI.CanvasScaler>(FindObjectsSortMode.None);
#else
            var scalers = FindObjectsOfType<UnityEngine.UI.CanvasScaler>();
#endif
            UnityEngine.UI.CanvasScaler source = null;
            foreach (var s in scalers)
            {
                if (s == target) continue;
                var c = s.GetComponent<Canvas>();
                if (c == null || !c.isRootCanvas) continue;
                if (s.uiScaleMode == UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize) { source = s; break; }
                if (source == null) source = s;
            }

            if (source != null)
            {
                target.uiScaleMode            = source.uiScaleMode;
                target.referenceResolution    = source.referenceResolution;
                target.screenMatchMode        = source.screenMatchMode;
                target.matchWidthOrHeight     = source.matchWidthOrHeight;
                target.referencePixelsPerUnit = source.referencePixelsPerUnit;
                target.scaleFactor            = source.scaleFactor;
                return;
            }

            target.uiScaleMode         = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            target.referenceResolution = new Vector2(1920, 1080);
            target.matchWidthOrHeight  = 0.5f;
        }
    }
}
