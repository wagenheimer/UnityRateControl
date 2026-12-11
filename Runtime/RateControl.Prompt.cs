using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Wagenheimer.RateControl
{
    // Prompt flow: moments (LogEvent / LogSetback), the scene checker, showing, user actions,
    // saved state and the analytics funnel. Setup and service discovery live in RateControl.cs.
    public sealed partial class RateControl
    {
        /// <summary>Every step of the rate funnel (queued, shown, rated, later, declined, session skipped).</summary>
        public static event Action<RateAnalyticsEvent> OnAnalyticsEvent;

        /// <summary>
        /// Fired with the state JSON whenever it is saved. Hook a cloud save here and feed the downloaded
        /// value back through <see cref="ImportState"/>.
        /// </summary>
        public static event Action<string> OnStateChanged;

        // ── Public static API ──────────────────────────────────────────────────────

        /// <summary>
        /// Records a positive moment (a completed level, a win, a record).
        /// Every <see cref="RateConfig.EventsPerPrompt"/> moments, or once the start count is reached, the prompt is
        /// queued; it then shows in the next allowed scene.
        /// </summary>
        public static void LogEvent()
        {
            if (Instance == null) return;
            var i = Instance;
            i._session.PositiveEventLogged = true;
            i._session.LastMomentWasSetback = false;
            i.Commit(RatePromptRules.WithEvent(i._state, DateTime.UtcNow));
            i.EvaluateQueue();
        }

        /// <summary>
        /// Records a bad moment (a lost level, a failed puzzle, running out of lives). Nothing is counted, but a
        /// queued prompt waits until the next <see cref="LogEvent"/>, so the player is never asked right after losing.
        /// </summary>
        public static void LogSetback()
        {
            if (Instance == null) return;
            Instance._session.LastMomentWasSetback = true;
        }

        /// <summary>
        /// Records an app start and evaluates thresholds.
        /// Called automatically by <see cref="Initialize"/> — do not call manually.
        /// </summary>
        public static void LogStart()
        {
            if (Instance == null) return;
            Instance.Commit(RatePromptRules.WithStart(Instance._state, DateTime.UtcNow));
            Instance.EvaluateQueue();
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

        /// <summary>The saved state as JSON, e.g. to upload with a cloud save. Null before Initialize.</summary>
        public static string ExportState() => Instance != null ? Instance._state.ToJson() : null;

        /// <summary>
        /// Applies a state downloaded from a cloud save. With <paramref name="merge"/> (default) it is combined with
        /// this device's state so no decision is lost (see <see cref="RateState.Merge"/>); otherwise it replaces it.
        /// Returns false when the JSON is not a valid state.
        /// </summary>
        public static bool ImportState(string json, bool merge = true)
        {
            if (Instance == null) return false;
            var incoming = RateState.FromJson(json);
            if (incoming == null)
            {
                Debug.LogWarning("[RateControl] ImportState: invalid state JSON ignored.");
                return false;
            }
            var next = merge ? RateState.Merge(Instance._state, incoming) : incoming;
            next.SessionOpen = Instance._state.SessionOpen;
            Instance.Commit(next);
            return true;
        }

        /// <summary>
        /// Resets all saved state. Useful for QA and testing.
        /// Run via <c>Tools → Rate Control → Reset Saved State</c> in the Editor menu.
        /// </summary>
        public static void ResetAll()
        {
            if (Instance != null)
            {
                RateStateStore.Delete(Instance._config.StorageKeyPrefix);
                Instance._state = new RateState { SessionOpen = true };
                Instance._pendingPrompt = false;
                Instance.Save();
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

        /// <summary>Clears any active "Remind Me Later" cooldown, allowing prompt re-evaluation.</summary>
        public void ClearRemindCooldown()
        {
            Commit(RatePromptRules.WithRemindCleared(_state, DateTime.UtcNow));
            Debug.Log("[RateControl] RemindLater cooldown cleared.");
        }

        /// <summary>Sets or unsets the pending prompt flag for testing the polling loop.</summary>
        public void SetPendingPrompt(bool pending)
        {
            _pendingPrompt = pending;
            Debug.Log($"[RateControl] PendingPrompt set to: {pending}");
        }

        /// <summary>Persists current state to PlayerPrefs.</summary>
        public void Save()
        {
            RateStateStore.Save(_config.StorageKeyPrefix, _state);
            OnStateChanged?.Invoke(_state.ToJson());
        }

        // ── State ─────────────────────────────────────────────────────────────────

        private void Commit(RateState next)
        {
            if (next == null) return;
            _state = next;
            Save();
        }

        private void BootState()
        {
            var now = DateTime.UtcNow;
            var state = RateStateStore.Load(_config.StorageKeyPrefix);
            state = ImportLegacyStateIfNeeded(state);
            var versioned = RatePromptRules.WithVersion(state, _versionProvider.GetCurrentVersion(), now);
            if (versioned != state)
                Debug.Log($"[RateControl] New version detected ({state.LastVersionRated} → {_versionProvider.GetCurrentVersion()}). Resetting DontAsk.");
            state = versioned;

            // Still open from last time: the previous session ended without pause/quit, i.e. it crashed.
            if (state.SessionOpen && _config.SkipSessionAfterCrash)
                _session.SuppressedReason = "previous session ended unexpectedly (crash), skipping this session";

            _state = RatePromptRules.WithSessionOpen(state, true, now);
            _state = RatePromptRules.WithStart(_state, now);
            Save();

            if (_session.SuppressedReason != null)
                Track(RateAnalyticsKind.SessionSkipped, detail: _session.SuppressedReason);
            EvaluateQueue();
        }

        private void OnApplicationPause(bool paused) => SetSessionOpen(!paused);

        private void OnApplicationQuit() => SetSessionOpen(false);

        private void SetSessionOpen(bool open)
        {
            if (_config == null) return;
            Commit(RatePromptRules.WithSessionOpen(_state, open, DateTime.UtcNow));
            if (!open) PlayerPrefs.Save();
        }

        /// <summary>
        /// One-time import of the counters written by the legacy in-house RateControl
        /// (unprefixed keys), so players who already rated or declined are not prompted again.
        /// </summary>
        private RateState ImportLegacyStateIfNeeded(RateState state)
        {
            if (!_config.ImportLegacyPlayerPrefs) return state;

            var doneKey = $"{_config.StorageKeyPrefix}.LegacyImported";
            if (PlayerPrefs.GetInt(doneKey, 0) == 1) return state;
            PlayerPrefs.SetInt(doneKey, 1);

            var p = _config.LegacyPlayerPrefsPrefix ?? "";
            bool hasLegacy = PlayerPrefs.HasKey(p + "DontAsk") || PlayerPrefs.HasKey(p + "EventCount") ||
                             PlayerPrefs.HasKey(p + "StartCount") || PlayerPrefs.HasKey(p + "ShowCount");
            if (!hasLegacy) return state;

            var legacy = new RateState
            {
                EventCount = PlayerPrefs.GetInt(p + "EventCount", 0),
                StartCount = PlayerPrefs.GetInt(p + "StartCount", 0),
                ShowCount = PlayerPrefs.GetInt(p + "ShowCount", 0),
                DontAsk = PlayerPrefs.GetInt(p + "DontAsk", 0) == 1,
                LastVersionRated = PlayerPrefs.GetString(p + "LastVersionRated", ""),
            };
            var merged = RateState.Merge(state, legacy);
            if (!string.IsNullOrEmpty(state.LastVersionRated)) merged.LastVersionRated = state.LastVersionRated;
            merged.SessionOpen = state.SessionOpen;

            Debug.Log($"[RateControl] Imported legacy rate state: DontAsk={merged.DontAsk} Events={merged.EventCount} " +
                      $"Starts={merged.StartCount} Shows={merged.ShowCount} LastVersion='{merged.LastVersionRated}'.");
            return merged;
        }

        // ── Queue and scene checker ───────────────────────────────────────────────

        private void EvaluateQueue()
        {
            if (_pendingPrompt) return;
            if (RatePromptRules.WhyNotQueue(_state, _config, _session, DateTime.UtcNow) != null) return;
            _pendingPrompt = true;
            Track(RateAnalyticsKind.Queued);
        }

        private IEnumerator PollLoop()
        {
            var wait = new WaitForSecondsRealtime(1f);
            while (true)
            {
                yield return wait;

                // Rated / declined / postponed elsewhere (e.g. a Rate button in the extras menu) while queued: drop it.
                if (_pendingPrompt && (_state.DontAsk || InRemindCooldown)) _pendingPrompt = false;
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
            var ruleReason = RatePromptRules.WhyNotShowQueued(_state, _session, DateTime.UtcNow);
            if (ruleReason != null) return ruleReason;

            var sceneReason = GetSceneBlockReason();
            if (sceneReason != null) return sceneReason;

            if (Time.realtimeSinceStartup - _sceneActiveSince < _config.SceneSettleSeconds)
                return $"scene '{SceneManager.GetActiveScene().name}' loaded less than {_config.SceneSettleSeconds:0.#}s ago";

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

        // ── Show and user actions ─────────────────────────────────────────────────

        private void ShowPrompt(bool automatic)
        {
            // Counters advance only when the prompt is really shown, so a launch in a blocked scene
            // never burns the start threshold.
            if (automatic) Commit(RatePromptRules.WithShown(_state, DateTime.UtcNow));

            Debug.Log($"[RateControl] Showing rate prompt in scene '{SceneManager.GetActiveScene().name}'.");
            Track(RateAnalyticsKind.Shown, forced: !automatic);
            OnPromptRequested?.Invoke();
            EnsureDialogInstance();
            if (_dialog != null) _dialog.Show();
        }

        private void HandleAction(RateUserAction action)
        {
            Commit(RatePromptRules.WithAction(_state, action, _versionProvider.GetCurrentVersion(),
                _config.RemindLaterCooldownDays, DateTime.UtcNow));

            switch (action)
            {
                case RateUserAction.RateNow:
                    Track(RateAnalyticsKind.Rated);
                    StartCoroutine(_storeOpener.OpenRatePage());
                    OnUserRated?.Invoke();
                    break;
                case RateUserAction.RemindLater:
                    Track(RateAnalyticsKind.RemindLater);
                    OnUserRemindedLater?.Invoke();
                    break;
                case RateUserAction.Decline:
                    Track(RateAnalyticsKind.Declined);
                    OnUserDeclined?.Invoke();
                    break;
            }
            _dialog?.Hide();
        }

        // ── Analytics ─────────────────────────────────────────────────────────────

        private void Track(RateAnalyticsKind kind, bool forced = false, string detail = null)
        {
            var e = new RateAnalyticsEvent(kind, SceneManager.GetActiveScene().name, _state.ShowCount, _state.EventCount,
                _state.StartCount, _versionProvider?.GetCurrentVersion(), forced, detail);

            Debug.Log($"[RateControl] {e}");
            Notify(() => OnAnalyticsEvent?.Invoke(e), "OnAnalyticsEvent");
            foreach (var sink in _analytics)
                Notify(() => sink.Track(e), sink.GetType().Name);
        }

        /// <summary>An analytics back end that throws must never break the prompt flow.</summary>
        private static void Notify(Action send, string who)
        {
            try { send(); }
            catch (Exception ex) { Debug.LogWarning($"[RateControl] Analytics receiver '{who}' failed: {ex.Message}"); }
        }

        // ── Editor helpers ────────────────────────────────────────────────────────

#if UNITY_EDITOR && ENABLE_LEGACY_INPUT_MANAGER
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
