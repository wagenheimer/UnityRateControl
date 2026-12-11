#if WAGENHEIMER_DEBUGKIT
using UnityEngine;
using UnityEngine.UIElements;
using Wagenheimer.DebugKit;

namespace Wagenheimer.RateControl.UI
{
    // Page content: the status, counters, simulation, store and event-log cards.
    public partial class RateDebugOverlay
    {
        private Label _statusBanner;
        private Label _statusSubtext;
        private Label _activeSceneLabel;
        private Label _blockerLabel;
        private Label _cooldownLabel;
        private Label _dontAskLabel;
        private Label _sessionLabel;
        private Label _gatesLabel;
        private Label _analyticsLabel;

        private Label _startsCountLabel;
        private VisualElement _startsProgressFill;
        private Label _eventsCountLabel;
        private VisualElement _eventsProgressFill;
        private Label _shownCountLabel;
        private Label _pendingLabel;

        private VisualElement _eventLogContainer;

        protected override void BuildContent(VisualElement content)
        {
            BuildStatusSection(content);
            BuildCountersSection(content);
            BuildSimulationSection(content);
            BuildStoreSection(content);
            BuildEventLogSection(content);
        }

        #region Content Sections

        private void BuildStatusSection(VisualElement content)
        {
            var card = DebugUi.Card(content, "Gate & Readiness Status");

            _statusBanner = DebugUi.Badge(card, "INITIALIZING...", DisabledColor);
            _statusBanner.style.alignSelf = Align.Stretch;
            _statusBanner.style.fontSize = 13;
            _statusBanner.style.marginBottom = 6;

            _statusSubtext = DebugUi.Label(card, "", 10.5f, DebugUi.Muted);
            _statusSubtext.style.marginBottom = 6;

            _activeSceneLabel = DebugUi.Row(card, "Active Scene");
            _blockerLabel = DebugUi.Row(card, "Blocker (IRateBlocker)");
            _cooldownLabel = DebugUi.Row(card, "Remind Cooldown");
            _dontAskLabel = DebugUi.Row(card, "DontAsk Flag");
            _sessionLabel = DebugUi.Row(card, "Session (setback / crash)");
            _gatesLabel = DebugUi.Row(card, "Scene Gates");
            _analyticsLabel = DebugUi.Row(card, "Analytics Receivers");
        }

        private void BuildCountersSection(VisualElement content)
        {
            var card = DebugUi.Card(content, "Counters & Thresholds");

            _startsCountLabel = DebugUi.Row(card, "App Launches (Starts)", "0 / 3");
            _startsProgressFill = ProgressBar(card, new Color(0.2f, 0.6f, 0.95f));

            _eventsCountLabel = DebugUi.Row(card, "Milestone Events", "0 / 10");
            _eventsProgressFill = ProgressBar(card, DebugUi.Green);

            _shownCountLabel = DebugUi.Row(card, "Times Prompt Displayed", "0");
            _pendingLabel = DebugUi.Row(card, "Pending In Polling Loop", "NO");
        }

        // The kit has no progress bar. Returns the fill element; set its width in percent.
        private static VisualElement ProgressBar(VisualElement parent, Color fillColor)
        {
            var track = new VisualElement();
            track.style.height = 8;
            track.style.flexShrink = 0;
            track.style.backgroundColor = new Color(0.04f, 0.05f, 0.08f);
            track.style.overflow = Overflow.Hidden;
            track.style.marginBottom = 6;
            DebugUi.Round(track, 4);

            var fill = new VisualElement();
            fill.style.height = Length.Percent(100);
            fill.style.width = Length.Percent(0);
            fill.style.backgroundColor = fillColor;
            DebugUi.Round(fill, 4);
            track.Add(fill);

            parent.Add(track);
            return fill;
        }

        private void BuildSimulationSection(VisualElement content)
        {
            var card = DebugUi.Card(content, "Simulation & QA Controls");

            DebugUi.Button(DebugUi.ButtonRow(card), "Force Show Prompt (Bypass Gates)", () =>
            {
                var rc = RateControl.Instance;
                if (rc != null) rc.ForceShowPrompt();
                else Debug.LogWarning("[RateControl] RateControl instance is not active.");
            }, DebugButtonStyle.Primary);

            var counterRow = DebugUi.ButtonRow(card);
            DebugUi.Button(counterRow, "+1 Event", () =>
            {
                RateControl.LogEvent();
                RefreshContent();
            });
            DebugUi.Button(counterRow, "+5 Events", () =>
            {
                for (int i = 0; i < 5; i++) RateControl.LogEvent();
                RefreshContent();
            });
            DebugUi.Button(counterRow, "Setback", () =>
            {
                RateControl.LogSetback();
                LogEvent("LogSetback(): a queued prompt now waits for the next LogEvent().");
                RefreshContent();
            }, DebugButtonStyle.Danger);
            DebugUi.Button(counterRow, "+1 Start", () =>
            {
                RateControl.LogStart();
                RefreshContent();
            });

            var modRow = DebugUi.ButtonRow(card);
            DebugUi.Button(modRow, "Clear Cooldown", () =>
            {
                var rc = RateControl.Instance;
                if (rc != null) rc.ClearRemindCooldown();
                RefreshContent();
            });
            DebugUi.Button(modRow, "Toggle DontAsk", () =>
            {
                var rc = RateControl.Instance;
                if (rc != null)
                {
                    rc.DontAsk = !rc.DontAsk;
                    rc.Save();
                }
                RefreshContent();
            });
            DebugUi.Button(modRow, "Toggle Pending", () =>
            {
                var rc = RateControl.Instance;
                if (rc != null) rc.SetPendingPrompt(!rc.IsPendingPrompt);
                RefreshContent();
            });

            // Dialog simulation actions
            var simRow = DebugUi.ButtonRow(card);
            DebugUi.Button(simRow, "Rate Now", () =>
            {
                RateControl.UserActed(RateUserAction.RateNow);
                RefreshContent();
            }, DebugButtonStyle.Primary);
            DebugUi.Button(simRow, "Remind Later", () =>
            {
                RateControl.UserActed(RateUserAction.RemindLater);
                RefreshContent();
            });
            DebugUi.Button(simRow, "Decline", () =>
            {
                RateControl.UserActed(RateUserAction.Decline);
                RefreshContent();
            }, DebugButtonStyle.Danger);

            DebugUi.Button(DebugUi.ButtonRow(card), "Reset All Saved State (PlayerPrefs)", () =>
            {
                RateControl.ResetAll();
                RefreshContent();
            }, DebugButtonStyle.Danger);
        }

        private void BuildStoreSection(VisualElement content)
        {
            var card = DebugUi.Card(content, "Store & System Info");

            var rc = RateControl.Instance;
            var cfg = rc != null ? rc.Config : null;

            DebugUi.Row(card, "Platform / Installer", $"{Application.platform} / \"{Application.installerName}\"");
            DebugUi.Row(card, "App Identifier / Version", $"{Application.identifier} / v{Application.version}");

            if (cfg != null)
            {
                DebugUi.Row(card, "Key Prefix", cfg.StorageKeyPrefix);
                DebugUi.Row(card, "Android Package ID", cfg.ResolvedAndroidId);
                DebugUi.Row(card, "iOS / Steam App ID", $"{(string.IsNullOrEmpty(cfg.iOSAppId) ? "-" : cfg.iOSAppId)} / {(string.IsNullOrEmpty(cfg.SteamAppId) ? "-" : cfg.SteamAppId)}");
            }

            var linksRow = DebugUi.ButtonRow(card);
            DebugUi.Button(linksRow, "Test RateNow()", () => RateControl.RateNow());
            DebugUi.Button(linksRow, "Test MoreGames()", () => RateControl.ShowMoreGames());
            DebugUi.Button(linksRow, "Copy Report", () =>
            {
                string report = GenerateDiagnosticReport();
                GUIUtility.systemCopyBuffer = report;
                Debug.Log($"[RateDebugOverlay] Diagnostic report copied:\n{report}");
            });
        }

        private void BuildEventLogSection(VisualElement content)
        {
            var card = DebugUi.Card(content, "Recent Event Log");

            DebugUi.Button(DebugUi.ButtonRow(card), "Clear", () =>
            {
                _eventHistory.Clear();
                RefreshEventLog();
            }, DebugButtonStyle.Mini);

            _eventLogContainer = DebugUi.LogBox(card);
            _eventLogContainer.style.minHeight = 60;
            RefreshEventLog();
        }

        #endregion
    }
}
#endif
