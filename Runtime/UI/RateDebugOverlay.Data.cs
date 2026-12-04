using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Wagenheimer.RateControl;

namespace Wagenheimer.RateControl.UI
{
    // Live data refresh, event log and the diagnostic report.
    public partial class RateDebugOverlay
    {
        #region Data Refresh

        private void RefreshData()
        {
            var rc = RateControl.Instance;
            if (rc == null)
            {
                _statusBanner.text = "NOT INITIALIZED";
                _statusBanner.style.backgroundColor = new StyleColor(new Color(0.6f, 0.18f, 0.2f));
                _statusBanner.style.color = new StyleColor(Color.white);
                _statusSubtext.text = "RateControl.Initialize() has not yet run in this session.";
                return;
            }

            var cfg = rc.Config;
            string activeScene = SceneManager.GetActiveScene().name;
            bool isBlacklisted = rc.IsSceneBlacklisted;
            bool blockerAllows = rc.BlockerAllowsPrompt;
            bool inCooldown = rc.InRemindCooldown;

            // Status evaluation
            if (rc.DontAsk)
            {
                _statusBanner.text = "DISABLED (DONT ASK = TRUE)";
                _statusBanner.style.backgroundColor = new StyleColor(new Color(0.35f, 0.35f, 0.40f));
                _statusBanner.style.color = new StyleColor(new Color(0.9f, 0.9f, 0.9f));
                _statusSubtext.text = $"Player previously rated or declined. Last rated version: {rc.LastVersionRated ?? "(none)"}";
            }
            else if (inCooldown)
            {
                _statusBanner.text = "SUPPRESSED (COOLDOWN ACTIVE)";
                _statusBanner.style.backgroundColor = new StyleColor(new Color(0.65f, 0.45f, 0.12f));
                _statusBanner.style.color = new StyleColor(Color.white);
                _statusSubtext.text = "Prompt postponed via 'Remind Me Later'.";
            }
            else if (isBlacklisted)
            {
                var sceneReason = rc.SceneBlockReason;
                _statusBanner.text = "SUPPRESSED (SCENE NOT ALLOWED)";
                _statusBanner.style.backgroundColor = new StyleColor(new Color(0.6f, 0.2f, 0.2f));
                _statusBanner.style.color = new StyleColor(Color.white);
                _statusSubtext.text = sceneReason + ".";
            }
            else if (!blockerAllows)
            {
                _statusBanner.text = "BLOCKED (IRATEBLOCKER REJECTED)";
                _statusBanner.style.backgroundColor = new StyleColor(new Color(0.6f, 0.2f, 0.2f));
                _statusBanner.style.color = new StyleColor(Color.white);
                _statusSubtext.text = "Custom IRateBlocker.CanShowRate() returned false.";
            }
            else
            {
                _statusBanner.text = "ELIGIBLE / READY";
                _statusBanner.style.backgroundColor = new StyleColor(new Color(0.15f, 0.55f, 0.28f));
                _statusBanner.style.color = new StyleColor(Color.white);
                _statusSubtext.text = "All gates clear. Prompt will appear once threshold conditions are satisfied.";
            }

            // Detail rows
            _activeSceneLabel.text = $"{activeScene} {(isBlacklisted ? "[NOT ALLOWED]" : "[ALLOWED]")}";
            _blockerLabel.text = blockerAllows ? "CanShowRate = TRUE" : "CanShowRate = FALSE";

            if (inCooldown && !string.IsNullOrEmpty(rc.RemindLaterUntil))
            {
                if (DateTime.TryParse(rc.RemindLaterUntil, null, System.Globalization.DateTimeStyles.RoundtripKind, out var until))
                {
                    TimeSpan rem = until - DateTime.UtcNow;
                    _cooldownLabel.text = $"{rem.Days}d {rem.Hours}h {rem.Minutes}m {rem.Seconds}s remaining";
                }
                else
                {
                    _cooldownLabel.text = rc.RemindLaterUntil;
                }
            }
            else
            {
                _cooldownLabel.text = "None (Inactive)";
            }

            _dontAskLabel.text = rc.DontAsk ? "TRUE" : "FALSE";
            _sessionLabel.text = rc.SessionSuppressedReason != null ? "SKIPPED: previous session crashed"
                : rc.LastMomentWasSetback ? "Last moment was a setback (waits for LogEvent)"
                : rc.EventLoggedThisSession ? "OK (LogEvent called this session)"
                : "OK (no LogEvent yet this session)";
            _gatesLabel.text = cfg == null ? "-" :
                $"startup screens {(cfg.NeverPromptOnStartupScreens ? "blocked" : "ALLOWED")}, " +
                $"allowed scenes {(cfg.AllowedScenes != null && cfg.AllowedScenes.Count > 0 ? string.Join("/", cfg.AllowedScenes) : "any")}, " +
                $"settle {cfg.SceneSettleSeconds:0.#}s";
            var receivers = rc.AnalyticsReceivers;
            _analyticsLabel.text = receivers.Length > 0 ? string.Join(", ", receivers) : "none (OnAnalyticsEvent only)";

            // Counters & Progress
            int eventsPerPrompt = cfg != null ? cfg.EventsPerPrompt : 10;
            int startsFirst = cfg != null ? cfg.StartsBeforeFirstPrompt : 3;
            int startsSubsequent = cfg != null ? cfg.StartsBeforeSubsequentPrompts : 8;
            int reqStarts = (rc.ShowCount == 0) ? startsFirst : startsSubsequent;

            _startsCountLabel.text = $"{rc.StartCount} / {reqStarts}";
            float startPct = Mathf.Clamp01((float)rc.StartCount / Mathf.Max(1, reqStarts)) * 100f;
            _startsProgressFill.style.width = new StyleLength(new Length(startPct, LengthUnit.Percent));

            _eventsCountLabel.text = $"{rc.EventCount} / {eventsPerPrompt}";
            float eventPct = Mathf.Clamp01((float)(rc.EventCount % eventsPerPrompt) / Mathf.Max(1, eventsPerPrompt)) * 100f;
            if (rc.EventCount > 0 && rc.EventCount % eventsPerPrompt == 0) eventPct = 100f;
            _eventsProgressFill.style.width = new StyleLength(new Length(eventPct, LengthUnit.Percent));

            _shownCountLabel.text = rc.ShowCount.ToString();
            _pendingLabel.text = rc.IsPendingPrompt
                ? $"YES (waiting: {rc.PendingBlockReason ?? "next check"})"
                : cfg != null && cfg.RequireEventBeforePrompt && !rc.EventLoggedThisSession && rc.StartCount >= reqStarts
                    ? "NO (starts reached, waiting for LogEvent)"
                    : "NO";
        }

        private void RefreshEventLog()
        {
            if (_eventLogContainer == null) return;
            _eventLogContainer.Clear();

            if (_eventHistory.Count == 0)
            {
                var empty = new Label("No events logged yet in this session.");
                empty.style.fontSize = 10.5f;
                empty.style.color = new StyleColor(new Color(0.5f, 0.5f, 0.55f));
                _eventLogContainer.Add(empty);
                return;
            }

            foreach (var item in _eventHistory)
            {
                var lbl = new Label(item);
                lbl.style.fontSize = 10.5f;
                lbl.style.color = new StyleColor(new Color(0.75f, 0.85f, 0.95f));
                lbl.style.marginBottom = 2;
                _eventLogContainer.Add(lbl);
            }
        }

        #endregion

        #region Event Logging

        private void HandlePromptRequested() => LogEvent("OnPromptRequested fired.");
        private void HandleUserRated() => LogEvent("OnUserRated (Rate Now clicked).");
        private void HandleUserRemindedLater() => LogEvent("OnUserRemindedLater fired.");
        private void HandleUserDeclined() => LogEvent("OnUserDeclined (No Thanks clicked).");

        private void LogEvent(string msg)
        {
            string entry = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            _eventHistory.Insert(0, entry);
            if (_eventHistory.Count > MaxHistoryCount)
            {
                _eventHistory.RemoveAt(_eventHistory.Count - 1);
            }
            RefreshEventLog();
        }

        #endregion
    }
}
