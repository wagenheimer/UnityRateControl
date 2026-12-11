#if WAGENHEIMER_DEBUGKIT
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Wagenheimer.DebugKit;

namespace Wagenheimer.RateControl.UI
{
    // Live data refresh, event log and the diagnostic report.
    public partial class RateDebugOverlay
    {
        #region Data Refresh

        private static readonly Color ReadyColor = new Color(0.15f, 0.55f, 0.28f);
        private static readonly Color WarningColor = new Color(0.65f, 0.45f, 0.12f);
        private static readonly Color DisabledColor = new Color(0.35f, 0.35f, 0.40f);

        protected override void RefreshContent()
        {
            var rc = RateControl.Instance;
            if (rc == null)
            {
                DebugUi.SetBadge(_statusBanner, "NOT INITIALIZED", DebugUi.DangerColor);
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
                DebugUi.SetBadge(_statusBanner, "DISABLED (DONT ASK = TRUE)", DisabledColor);
                _statusSubtext.text = $"Player previously rated or declined. Last rated version: {rc.LastVersionRated ?? "(none)"}";
            }
            else if (inCooldown)
            {
                DebugUi.SetBadge(_statusBanner, "SUPPRESSED (COOLDOWN ACTIVE)", WarningColor);
                _statusSubtext.text = "Prompt postponed via 'Remind Me Later'.";
            }
            else if (isBlacklisted)
            {
                var sceneReason = rc.SceneBlockReason;
                DebugUi.SetBadge(_statusBanner, "SUPPRESSED (SCENE NOT ALLOWED)", DebugUi.DangerColor);
                _statusSubtext.text = sceneReason + ".";
            }
            else if (!blockerAllows)
            {
                DebugUi.SetBadge(_statusBanner, "BLOCKED (IRATEBLOCKER REJECTED)", DebugUi.DangerColor);
                _statusSubtext.text = "Custom IRateBlocker.CanShowRate() returned false.";
            }
            else
            {
                DebugUi.SetBadge(_statusBanner, "ELIGIBLE / READY", ReadyColor);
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
            _startsProgressFill.style.width = Length.Percent(startPct);

            _eventsCountLabel.text = $"{rc.EventCount} / {eventsPerPrompt}";
            float eventPct = Mathf.Clamp01((float)(rc.EventCount % eventsPerPrompt) / Mathf.Max(1, eventsPerPrompt)) * 100f;
            if (rc.EventCount > 0 && rc.EventCount % eventsPerPrompt == 0) eventPct = 100f;
            _eventsProgressFill.style.width = Length.Percent(eventPct);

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
                DebugUi.LogLine(_eventLogContainer, "No events logged yet in this session.", DebugUi.Muted);
                return;
            }

            foreach (var item in _eventHistory)
                DebugUi.LogLine(_eventLogContainer, item);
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

        #region Diagnostic Report

        private string GenerateDiagnosticReport()
        {
            var rc = RateControl.Instance;
            var cfg = rc != null ? rc.Config : null;

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== Rate Control Diagnostic Report ===");
            sb.AppendLine($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Initialized: {rc != null}");
            sb.AppendLine($"Active Scene: {SceneManager.GetActiveScene().name}");
            sb.AppendLine($"Is Scene Blacklisted: {rc?.IsSceneBlacklisted}");
            sb.AppendLine($"Blocker Allows Prompt: {rc?.BlockerAllowsPrompt}");
            sb.AppendLine($"DontAsk: {rc?.DontAsk}");
            sb.AppendLine($"Last Version Rated: {rc?.LastVersionRated}");
            sb.AppendLine($"In Remind Cooldown: {rc?.InRemindCooldown}");
            sb.AppendLine($"Remind Later Until: {rc?.RemindLaterUntil}");
            sb.AppendLine($"Start Count: {rc?.StartCount}");
            sb.AppendLine($"Event Count: {rc?.EventCount}");
            sb.AppendLine($"Show Count: {rc?.ShowCount}");
            sb.AppendLine($"Pending Prompt: {rc?.IsPendingPrompt}");
            sb.AppendLine($"Pending Block Reason: {rc?.PendingBlockReason ?? "-"}");
            sb.AppendLine($"Scene Block Reason: {rc?.SceneBlockReason ?? "-"}");
            sb.AppendLine($"LogEvent This Session: {rc?.EventLoggedThisSession}");
            sb.AppendLine($"Last Moment Was Setback: {rc?.LastMomentWasSetback}");
            sb.AppendLine($"Session Suppressed: {rc?.SessionSuppressedReason ?? "-"}");
            sb.AppendLine($"Analytics Receivers: {(rc != null ? string.Join(", ", rc.AnalyticsReceivers) : "-")}");
            sb.AppendLine($"Saved State JSON: {RateControl.ExportState()}");
            if (cfg != null)
            {
                sb.AppendLine($"Storage Prefix: {cfg.StorageKeyPrefix}");
                sb.AppendLine($"Android Package ID: {cfg.ResolvedAndroidId}");
                sb.AppendLine($"iOS App ID: {cfg.iOSAppId}");
                sb.AppendLine($"Steam App ID: {cfg.SteamAppId}");
                sb.AppendLine($"Events Per Prompt: {cfg.EventsPerPrompt}");
                sb.AppendLine($"Starts Before First: {cfg.StartsBeforeFirstPrompt}");
                sb.AppendLine($"Starts Before Subsequent: {cfg.StartsBeforeSubsequentPrompts}");
                sb.AppendLine($"Cooldown Days: {cfg.RemindLaterCooldownDays}");
            }
            sb.AppendLine("======================================");
            return sb.ToString();
        }

        #endregion
    }
}
#endif
