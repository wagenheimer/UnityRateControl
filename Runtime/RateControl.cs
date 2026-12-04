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
    public sealed class RateControl : MonoBehaviour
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
        [SerializeField] private int _eventCount;
        [SerializeField] private int _startCount;
        [SerializeField] private bool _dontAsk;
        [SerializeField] private int _showCount;
        [SerializeField] private string _lastVersionRated;
        [SerializeField] private string _remindLaterUntil;

        /// <summary>When true, no further prompts will be shown until a new app version is detected.</summary>
        public bool DontAsk        { get => _dontAsk;          set => _dontAsk = value; }
        public string LastVersionRated { get => _lastVersionRated; set => _lastVersionRated = value; }

        // ── Diagnostics & State Inspection (Debug / QA) ───────────────────────────

        /// <summary>Current cumulative event counter.</summary>
        public int EventCount => _eventCount;

        /// <summary>Current session/start counter.</summary>
        public int StartCount => _startCount;

        /// <summary>Total number of times the rate prompt has been displayed.</summary>
        public int ShowCount => _showCount;

        /// <summary>ISO 8601 timestamp string until which prompts are suppressed after "Remind Me Later".</summary>
        public string RemindLaterUntil => _remindLaterUntil;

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
        public bool InRemindCooldown => IsInRemindCooldown();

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
        public bool EventLoggedThisSession => _eventLoggedThisSession;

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
        private bool _eventLoggedThisSession;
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
        public static void Initialize(
            RateConfig config = null,
            IRateBlocker blocker = null,
            IRateVersionProvider version = null,
            IRateStoreOpener opener = null,
            RateDialog dialog = null)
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
            Instance.Boot(config, blocker, version, opener, dialog);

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

        private void Boot(RateConfig config, IRateBlocker blocker, IRateVersionProvider version, IRateStoreOpener opener, RateDialog dialog)
        {
            _config          = config;
            _blockerExplicit = blocker != null;
            _versionExplicit = version != null;
            _blocker         = blocker          ?? AlwaysAllowBlocker.Instance;
            _versionProvider = version          ?? ApplicationVersionProvider.Instance;
            _storeOpener     = opener           ?? new DefaultRateStoreOpener(config);

            DiscoverServices();

            LoadState();
            ImportLegacyStateIfNeeded();
            ResetDontAskIfNewVersion();
            RecordStart();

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
            if (GetComponent<UI.RateDebugOverlay>() == null && FindObjectOfType<UI.RateDebugOverlay>() == null)
            {
                gameObject.AddComponent<UI.RateDebugOverlay>();
            }
        }

        /// <summary>
        /// Finds scene MonoBehaviours implementing the optional service interfaces when they were not
        /// passed to <see cref="Initialize"/>. Enables zero-code setups with <see cref="RateConfig.AutoInitialize"/>.
        /// </summary>
        private void DiscoverServices()
        {
            if (!_config.AutoDiscoverServices) return;
            if (_blockerExplicit && _versionExplicit) return;

            foreach (var behaviour in FindAllBehaviours())
            {
                if (behaviour == null || behaviour == this) continue;

                if (!_blockerExplicit && _blocker == AlwaysAllowBlocker.Instance && behaviour is IRateBlocker b)
                {
                    _blocker = b;
                    Debug.Log($"[RateControl] Auto-discovered IRateBlocker on '{behaviour.GetType().Name}'.");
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
            if (go.GetComponent<Canvas>() != null) return;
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

        // ── Public static API ──────────────────────────────────────────────────────

        /// <summary>
        /// Records a meaningful game event (e.g. completing a level).
        /// When the cumulative count reaches a multiple of <see cref="RateConfig.EventsPerPrompt"/>,
        /// the prompt is queued.
        /// </summary>
        public static void LogEvent()
        {
            if (Instance == null) return;
            Instance._eventCount++;
            Instance._eventLoggedThisSession = true;
            Instance.EvaluateAndSave();
        }

        /// <summary>
        /// Records an app start and evaluates thresholds.
        /// Called automatically by <see cref="Initialize"/> — do not call manually.
        /// </summary>
        public static void LogStart()
        {
            if (Instance != null) Instance.RecordStart();
        }

        /// <summary>
        /// Opens the platform rate page immediately, bypassing all thresholds.
        /// Triggers the In-App Review flow on Android/iOS when available.
        /// </summary>
        public static void RateNow()
        {
            if (Instance == null)
            {
                Debug.LogWarning("[RateControl] RateNow() called before Initialize().");
                return;
            }
            Instance.StartCoroutine(Instance._storeOpener.OpenRatePage());
        }

        /// <summary>Opens the publisher more-games page configured in <see cref="RateConfig.MoreGamesUrl"/>.</summary>
        public static void ShowMoreGames()
        {
            if (Instance == null) return;
            Instance._storeOpener.OpenMoreGames();
        }

        /// <summary>
        /// Reports the user action from the dialog. Called by <see cref="RateDialog"/> button methods.
        /// Call this directly when using the events-only flow (no dialog prefab).
        /// </summary>
        public static void UserActed(RateUserAction action)
        {
            if (Instance != null) Instance.HandleAction(action);
        }

        /// <summary>
        /// Resets all saved state. Useful for QA and testing.
        /// Run via <c>Tools → Rate Control → Reset Saved State</c> in the Editor menu.
        /// </summary>
        public static void ResetAll()
        {
            if (Instance != null)
            {
                PlayerPrefs.DeleteKey(Instance.Key("EventCount"));
                PlayerPrefs.DeleteKey(Instance.Key("StartCount"));
                PlayerPrefs.DeleteKey(Instance.Key("DontAsk"));
                PlayerPrefs.DeleteKey(Instance.Key("ShowCount"));
                PlayerPrefs.DeleteKey(Instance.Key("LastVersion"));
                PlayerPrefs.DeleteKey(Instance.Key("RemindLaterUntil"));
                Instance.LoadState();
            }
            Debug.Log("[RateControl] All saved state cleared.");
        }

        /// <summary>
        /// Forces the rate prompt to display immediately, bypassing thresholds,
        /// blockers, and blacklisted scene checks.
        /// </summary>
        public void ForceShowPrompt()
        {
            Debug.Log("[RateControl] Forcing rate prompt (bypassing blockers, scene blacklist, and thresholds).");
            ShowPrompt(automatic: false);
        }

        /// <summary>
        /// Clears any active "Remind Me Later" cooldown, allowing prompt re-evaluation.
        /// </summary>
        public void ClearRemindCooldown()
        {
            _remindLaterUntil = "";
            SaveState();
            Debug.Log("[RateControl] RemindLater cooldown cleared.");
        }

        /// <summary>
        /// Sets or unsets the pending prompt flag for testing the polling loop.
        /// </summary>
        public void SetPendingPrompt(bool pending)
        {
            _pendingPrompt = pending;
            Debug.Log($"[RateControl] PendingPrompt set to: {pending}");
        }

        /// <summary>Persists current state to PlayerPrefs.</summary>
        public void Save() => SaveState();

        // ── Key helpers ───────────────────────────────────────────────────────────

        private string Key(string suffix) => $"{_config.StorageKeyPrefix}.{suffix}";

        // ── Internal logic ────────────────────────────────────────────────────────

        private IEnumerator PollLoop()
        {
            var wait = new WaitForSeconds(1f);
            while (true)
            {
                yield return wait;

                // Rated / declined / postponed elsewhere (e.g. formExtras Rate button) while queued: drop it.
                if (_pendingPrompt && (_dontAsk || IsInRemindCooldown())) _pendingPrompt = false;
                if (!_pendingPrompt) { PendingBlockReason = null; continue; }

                // Services may live in objects created after Initialize (e.g. a Main prefab spawned later).
                if (!_blockerExplicit && _blocker == AlwaysAllowBlocker.Instance) DiscoverServices();

                var reason = GetShowBlockReason();
                if (reason != PendingBlockReason && reason != null)
                    Debug.Log($"[RateControl] Prompt queued, waiting: {reason}.");
                PendingBlockReason = reason;
                if (reason != null) continue;

                _pendingPrompt = false;
                ShowPrompt(automatic: true);
            }
        }

        /// <summary>
        /// The scene checker: returns why the queued prompt cannot appear right now, or null when it can.
        /// Re-checked every second, so a prompt queued during gameplay shows once the player is back in an allowed scene.
        /// </summary>
        private string GetShowBlockReason()
        {
            var sceneReason = GetSceneBlockReason();
            if (sceneReason != null) return sceneReason;

            var scene = SceneManager.GetActiveScene().name;

            if (Time.realtimeSinceStartup - _sceneActiveSince < _config.SceneSettleSeconds)
                return $"scene '{scene}' loaded less than {_config.SceneSettleSeconds:0.#}s ago";

            if (!_blocker.CanShowRate()) return "IRateBlocker.CanShowRate() returned false";
            return null;
        }

        /// <summary>Scene part of the checker: config lists, startup screens and the scene Rate Control booted in.</summary>
        private string GetSceneBlockReason()
        {
            var active = SceneManager.GetActiveScene();
            if (!_config.IsSceneAllowed(active.name, active.buildIndex, out var reason)) return reason;
            if (_config.NeverPromptOnStartupScreens && active.name == _bootSceneName)
                return $"'{active.name}' is the scene the game started in (startup screen)";
            return null;
        }

        private void ShowPrompt(bool automatic)
        {
            if (automatic)
            {
                // Counters advance only when the prompt is really shown, so a launch in a blocked scene
                // never burns the start threshold.
                _startCount = 0;
                _showCount++;
                SaveState();
            }
            Debug.Log($"[RateControl] Showing rate prompt in scene '{SceneManager.GetActiveScene().name}'.");
            OnPromptRequested?.Invoke();
            EnsureDialogInstance();
            if (_dialog != null) _dialog.Show();
        }

        private void HandleAction(RateUserAction action)
        {
            switch (action)
            {
                case RateUserAction.RateNow:
                    _dontAsk = true;
                    _lastVersionRated = _versionProvider.GetCurrentVersion();
                    SaveState();
                    StartCoroutine(_storeOpener.OpenRatePage());
                    OnUserRated?.Invoke();
                    _dialog?.Hide();
                    break;

                case RateUserAction.RemindLater:
                    _remindLaterUntil = DateTime.UtcNow
                        .AddDays(_config.RemindLaterCooldownDays)
                        .ToString("o");
                    SaveState();
                    OnUserRemindedLater?.Invoke();
                    _dialog?.Hide();
                    break;

                case RateUserAction.Decline:
                    _dontAsk = true;
                    SaveState();
                    OnUserDeclined?.Invoke();
                    _dialog?.Hide();
                    break;
            }
        }

        private void RecordStart()
        {
            _startCount++;
            EvaluateAndSave();
        }

        private void EvaluateAndSave()
        {
            if (!_dontAsk && !IsInRemindCooldown())
            {
                bool eventDue = _eventCount > 0 && _eventCount % _config.EventsPerPrompt == 0;
                int startsNeeded = _showCount == 0 ? _config.StartsBeforeFirstPrompt : _config.StartsBeforeSubsequentPrompts;
                bool startsDue = _startCount >= startsNeeded;

                // Start thresholds only make the player eligible; with RequireEventBeforePrompt the prompt
                // waits for a meaningful moment (LogEvent) instead of popping on the launch/main menu.
                if (eventDue || (startsDue && (!_config.RequireEventBeforePrompt || _eventLoggedThisSession)))
                    _pendingPrompt = true;
            }
            SaveState();
        }

        private bool IsInRemindCooldown()
        {
            if (string.IsNullOrEmpty(_remindLaterUntil)) return false;
            return DateTime.TryParse(_remindLaterUntil, null,
                       System.Globalization.DateTimeStyles.RoundtripKind,
                       out var until)
                   && DateTime.UtcNow < until;
        }

        private void ResetDontAskIfNewVersion()
        {
            var current = _versionProvider.GetCurrentVersion();
            if (!string.IsNullOrEmpty(_lastVersionRated) && _lastVersionRated != current)
            {
                Debug.Log($"[RateControl] New version detected ({_lastVersionRated} → {current}). Resetting DontAsk.");
                _dontAsk = false;
            }
        }

        private void LoadState()
        {
            _eventCount       = PlayerPrefs.GetInt(Key("EventCount"),  0);
            _startCount       = PlayerPrefs.GetInt(Key("StartCount"),  0);
            _dontAsk          = PlayerPrefs.GetInt(Key("DontAsk"),     0) == 1;
            _showCount        = PlayerPrefs.GetInt(Key("ShowCount"),   0);
            _lastVersionRated = PlayerPrefs.GetString(Key("LastVersion"),      "");
            _remindLaterUntil = PlayerPrefs.GetString(Key("RemindLaterUntil"), "");
        }

        /// <summary>
        /// One-time import of the counters written by the legacy in-house RateControl
        /// (unprefixed keys), so players who already rated or declined are not prompted again.
        /// </summary>
        private void ImportLegacyStateIfNeeded()
        {
            if (!_config.ImportLegacyPlayerPrefs) return;

            var doneKey = Key("LegacyImported");
            if (PlayerPrefs.GetInt(doneKey, 0) == 1) return;

            var p = _config.LegacyPlayerPrefsPrefix ?? "";
            bool hasLegacy = PlayerPrefs.HasKey(p + "DontAsk") || PlayerPrefs.HasKey(p + "EventCount") ||
                             PlayerPrefs.HasKey(p + "StartCount") || PlayerPrefs.HasKey(p + "ShowCount");

            if (hasLegacy)
            {
                _eventCount = Math.Max(_eventCount, PlayerPrefs.GetInt(p + "EventCount", 0));
                _startCount = Math.Max(_startCount, PlayerPrefs.GetInt(p + "StartCount", 0));
                _showCount  = Math.Max(_showCount,  PlayerPrefs.GetInt(p + "ShowCount",  0));
                _dontAsk    = _dontAsk || PlayerPrefs.GetInt(p + "DontAsk", 0) == 1;

                var legacyVersion = PlayerPrefs.GetString(p + "LastVersionRated", "");
                if (string.IsNullOrEmpty(_lastVersionRated)) _lastVersionRated = legacyVersion;

                Debug.Log($"[RateControl] Imported legacy rate state: DontAsk={_dontAsk} Events={_eventCount} " +
                          $"Starts={_startCount} Shows={_showCount} LastVersion='{_lastVersionRated}'.");
            }

            PlayerPrefs.SetInt(doneKey, 1);
            SaveState();
        }

        private void SaveState()
        {
            PlayerPrefs.SetInt(Key("EventCount"),  _eventCount);
            PlayerPrefs.SetInt(Key("StartCount"),  _startCount);
            PlayerPrefs.SetInt(Key("DontAsk"),     _dontAsk ? 1 : 0);
            PlayerPrefs.SetInt(Key("ShowCount"),   _showCount);
            PlayerPrefs.SetString(Key("LastVersion"),      _lastVersionRated ?? "");
            PlayerPrefs.SetString(Key("RemindLaterUntil"), _remindLaterUntil ?? "");
        }

        // ── Editor helpers ────────────────────────────────────────────────────────

#if UNITY_EDITOR
        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                Debug.Log("[RateControl] F8: forcing rate prompt (bypasses blocker, blacklist, and thresholds).");
                ShowPrompt(automatic: false);
            }
        }
#endif
    }
}
