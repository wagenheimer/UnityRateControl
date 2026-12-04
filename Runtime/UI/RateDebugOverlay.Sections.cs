using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Wagenheimer.RateControl;

namespace Wagenheimer.RateControl.UI
{
    // Window layout: header and the status, counters, simulation, store and event-log cards.
    public partial class RateDebugOverlay
    {
        #region Main Window

        private void BuildWindow()
        {
            _window = new VisualElement();
            _window.name = "RateDebugWindow";
            _window.pickingMode = PickingMode.Position;
            _window.style.position = Position.Absolute;
            _window.style.right = 24;
            _window.style.top = 30;
            _window.style.width = 460;
            _window.style.maxWidth = new StyleLength(new Length(96, LengthUnit.Percent));
            _window.style.maxHeight = new StyleLength(new Length(86, LengthUnit.Percent));
            _window.style.backgroundColor = new StyleColor(new Color(0.09f, 0.09f, 0.11f, 0.96f));
            _window.style.borderTopWidth = 1;
            _window.style.borderBottomWidth = 1;
            _window.style.borderLeftWidth = 1;
            _window.style.borderRightWidth = 1;
            _window.style.borderTopColor = new StyleColor(new Color(0.25f, 0.26f, 0.32f));
            _window.style.borderBottomColor = new StyleColor(new Color(0.25f, 0.26f, 0.32f));
            _window.style.borderLeftColor = new StyleColor(new Color(0.25f, 0.26f, 0.32f));
            _window.style.borderRightColor = new StyleColor(new Color(0.25f, 0.26f, 0.32f));
            _window.style.borderTopLeftRadius = 10;
            _window.style.borderTopRightRadius = 10;
            _window.style.borderBottomLeftRadius = 10;
            _window.style.borderBottomRightRadius = 10;
            _window.style.overflow = Overflow.Hidden;

            // Header (Draggable)
            var header = BuildHeader();
            _window.Add(header);

            // Scrollable Content
            _scrollView = new ScrollView(ScrollViewMode.Vertical);
            _scrollView.style.flexGrow = 1;
            _scrollView.style.paddingLeft = 12;
            _scrollView.style.paddingRight = 12;
            _scrollView.style.paddingTop = 10;
            _scrollView.style.paddingBottom = 12;

            _scrollView.Add(BuildStatusSection());
            _scrollView.Add(BuildCountersSection());
            _scrollView.Add(BuildSimulationSection());
            _scrollView.Add(BuildStoreSection());
            _scrollView.Add(BuildEventLogSection());

            _window.Add(_scrollView);
            _root.Add(_window);
        }

        private VisualElement BuildHeader()
        {
            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.height = 38;
            header.style.paddingLeft = 12;
            header.style.paddingRight = 8;
            header.style.backgroundColor = new StyleColor(new Color(0.13f, 0.14f, 0.18f));
            header.style.borderBottomWidth = 1;
            header.style.borderBottomColor = new StyleColor(new Color(0.22f, 0.23f, 0.28f));

            var titleRow = new VisualElement();
            titleRow.style.flexDirection = FlexDirection.Row;
            titleRow.style.alignItems = Align.Center;

            var titleLbl = new Label("Rate Control Debug");
            titleLbl.style.fontSize = 13;
            titleLbl.style.color = new StyleColor(Color.white);
            titleLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            titleRow.Add(titleLbl);

            var liveBadge = CreatePill("LIVE", new Color(0.15f, 0.5f, 0.25f), Color.white);
            liveBadge.style.marginLeft = 8;
            titleRow.Add(liveBadge);

            header.Add(titleRow);

            var actions = new VisualElement();
            actions.style.flexDirection = FlexDirection.Row;
            actions.style.alignItems = Align.Center;

            var zoomOutBtn = CreateSmallButton("A-", () => SetZoom(_zoom - ZoomStep));
            actions.Add(zoomOutBtn);

            _zoomLabel = new Label($"{_zoom:0.##}x");
            _zoomLabel.style.minWidth = 34;
            _zoomLabel.style.fontSize = 10;
            _zoomLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _zoomLabel.style.color = new StyleColor(new Color(0.65f, 0.68f, 0.75f));
            actions.Add(_zoomLabel);

            var zoomInBtn = CreateSmallButton("A+", () => SetZoom(_zoom + ZoomStep));
            zoomInBtn.style.marginRight = 6;
            actions.Add(zoomInBtn);

            var maxBtn = CreateSmallButton("[ ]", ToggleMaximize);
            maxBtn.style.fontSize = 9;
            maxBtn.style.marginRight = 4;
            actions.Add(maxBtn);

            var minBtn = CreateSmallButton("-", () => SetOpen(false));
            minBtn.style.marginRight = 4;
            actions.Add(minBtn);

            var closeBtn = CreateSmallButton("X", () => SetOpen(false));
            actions.Add(closeBtn);

            header.Add(actions);

            // Drag handling for header
            header.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                _isDragging = true;
                _dragStartPointer = evt.position;
                _dragStartWindowPos = new Vector2(_window.resolvedStyle.left, _window.resolvedStyle.top);
                header.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });

            header.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!_isDragging) return;
                Vector2 delta = (Vector2)evt.position - _dragStartPointer;
                _window.style.right = StyleKeyword.Auto;
                _window.style.left = Mathf.Max(0, _dragStartWindowPos.x + delta.x);
                _window.style.top = Mathf.Max(0, _dragStartWindowPos.y + delta.y);
                evt.StopPropagation();
            });

            header.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (!_isDragging) return;
                _isDragging = false;
                header.ReleasePointer(evt.pointerId);
                evt.StopPropagation();
            });

            return header;
        }

        #endregion

        #region Content Sections

        private VisualElement BuildStatusSection()
        {
            var card = CreateCard("Gate & Readiness Status");

            _statusBanner = new Label("INITIALIZING...");
            _statusBanner.style.fontSize = 13;
            _statusBanner.style.unityFontStyleAndWeight = FontStyle.Bold;
            _statusBanner.style.paddingTop = 4;
            _statusBanner.style.paddingBottom = 4;
            _statusBanner.style.paddingLeft = 8;
            _statusBanner.style.paddingRight = 8;
            _statusBanner.style.borderTopLeftRadius = 4;
            _statusBanner.style.borderTopRightRadius = 4;
            _statusBanner.style.borderBottomLeftRadius = 4;
            _statusBanner.style.borderBottomRightRadius = 4;
            _statusBanner.style.marginBottom = 6;
            card.Add(_statusBanner);

            _statusSubtext = new Label("");
            _statusSubtext.style.fontSize = 10.5f;
            _statusSubtext.style.color = new StyleColor(new Color(0.75f, 0.75f, 0.8f));
            _statusSubtext.style.marginBottom = 6;
            card.Add(_statusSubtext);

            _activeSceneLabel = CreateRow(card, "Active Scene", "");
            _blockerLabel = CreateRow(card, "Blocker (IRateBlocker)", "");
            _cooldownLabel = CreateRow(card, "Remind Cooldown", "");
            _dontAskLabel = CreateRow(card, "DontAsk Flag", "");
            _sessionLabel = CreateRow(card, "Session (setback / crash)", "");
            _gatesLabel = CreateRow(card, "Scene Gates", "");
            _analyticsLabel = CreateRow(card, "Analytics Receivers", "");

            return card;
        }

        private VisualElement BuildCountersSection()
        {
            var card = CreateCard("Counters & Thresholds");

            var startsRow = new VisualElement();
            startsRow.style.flexDirection = FlexDirection.Row;
            startsRow.style.justifyContent = Justify.SpaceBetween;
            var startsTitle = new Label("App Launches (Starts)");
            startsTitle.style.fontSize = 11;
            startsTitle.style.color = new StyleColor(new Color(0.85f, 0.85f, 0.9f));
            _startsCountLabel = new Label("0 / 3");
            _startsCountLabel.style.fontSize = 11;
            _startsCountLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _startsCountLabel.style.color = new StyleColor(Color.white);
            startsRow.Add(startsTitle);
            startsRow.Add(_startsCountLabel);
            card.Add(startsRow);

            var startsBar = CreateProgressBar(out _startsProgressFill, new Color(0.2f, 0.6f, 0.95f));
            card.Add(startsBar);

            var eventsRow = new VisualElement();
            eventsRow.style.flexDirection = FlexDirection.Row;
            eventsRow.style.justifyContent = Justify.SpaceBetween;
            eventsRow.style.marginTop = 6;
            var eventsTitle = new Label("Milestone Events");
            eventsTitle.style.fontSize = 11;
            eventsTitle.style.color = new StyleColor(new Color(0.85f, 0.85f, 0.9f));
            _eventsCountLabel = new Label("0 / 10");
            _eventsCountLabel.style.fontSize = 11;
            _eventsCountLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _eventsCountLabel.style.color = new StyleColor(Color.white);
            eventsRow.Add(eventsTitle);
            eventsRow.Add(_eventsCountLabel);
            card.Add(eventsRow);

            var eventsBar = CreateProgressBar(out _eventsProgressFill, new Color(0.24f, 0.82f, 0.45f));
            card.Add(eventsBar);

            _shownCountLabel = CreateRow(card, "Times Prompt Displayed", "0");
            _pendingLabel = CreateRow(card, "Pending In Polling Loop", "NO");

            return card;
        }

        private VisualElement BuildSimulationSection()
        {
            var card = CreateCard("Simulation & QA Controls");

            // Primary: Force Prompt
            var forceBtn = CreateButton("Force Show Prompt (Bypass Gates)", new Color(0.18f, 0.52f, 0.32f), Color.white, () =>
            {
                var rc = RateControl.Instance;
                if (rc != null) rc.ForceShowPrompt();
                else Debug.LogWarning("[RateControl] RateControl instance is not active.");
            });
            forceBtn.style.height = 30;
            forceBtn.style.marginBottom = 6;
            card.Add(forceBtn);

            // Counter triggers row
            var counterRow = new VisualElement();
            counterRow.style.flexDirection = FlexDirection.Row;
            counterRow.style.marginBottom = 6;

            var logEventBtn = CreateButton("+1 Event", new Color(0.22f, 0.23f, 0.28f), Color.white, () =>
            {
                RateControl.LogEvent();
                RefreshData();
            });
            logEventBtn.style.flexGrow = 1;
            logEventBtn.style.marginRight = 4;
            counterRow.Add(logEventBtn);

            var log5EventsBtn = CreateButton("+5 Events", new Color(0.22f, 0.23f, 0.28f), Color.white, () =>
            {
                for (int i = 0; i < 5; i++) RateControl.LogEvent();
                RefreshData();
            });
            log5EventsBtn.style.flexGrow = 1;
            log5EventsBtn.style.marginRight = 4;
            counterRow.Add(log5EventsBtn);

            var setbackBtn = CreateButton("Setback", new Color(0.45f, 0.20f, 0.22f), Color.white, () =>
            {
                RateControl.LogSetback();
                LogEvent("LogSetback(): a queued prompt now waits for the next LogEvent().");
                RefreshData();
            });
            setbackBtn.style.flexGrow = 1;
            setbackBtn.style.marginRight = 4;
            counterRow.Add(setbackBtn);

            var logStartBtn = CreateButton("+1 Start", new Color(0.22f, 0.23f, 0.28f), Color.white, () =>
            {
                RateControl.LogStart();
                RefreshData();
            });
            logStartBtn.style.flexGrow = 1;
            counterRow.Add(logStartBtn);

            card.Add(counterRow);

            // State modifiers row
            var modRow = new VisualElement();
            modRow.style.flexDirection = FlexDirection.Row;
            modRow.style.marginBottom = 6;

            var clearCooldownBtn = CreateButton("Clear Cooldown", new Color(0.22f, 0.23f, 0.28f), Color.white, () =>
            {
                var rc = RateControl.Instance;
                if (rc != null) rc.ClearRemindCooldown();
                RefreshData();
            });
            clearCooldownBtn.style.flexGrow = 1;
            clearCooldownBtn.style.marginRight = 4;
            modRow.Add(clearCooldownBtn);

            var toggleDontAskBtn = CreateButton("Toggle DontAsk", new Color(0.22f, 0.23f, 0.28f), Color.white, () =>
            {
                var rc = RateControl.Instance;
                if (rc != null)
                {
                    rc.DontAsk = !rc.DontAsk;
                    rc.Save();
                }
                RefreshData();
            });
            toggleDontAskBtn.style.flexGrow = 1;
            toggleDontAskBtn.style.marginRight = 4;
            modRow.Add(toggleDontAskBtn);

            var togglePendingBtn = CreateButton("Toggle Pending", new Color(0.22f, 0.23f, 0.28f), Color.white, () =>
            {
                var rc = RateControl.Instance;
                if (rc != null) rc.SetPendingPrompt(!rc.IsPendingPrompt);
                RefreshData();
            });
            togglePendingBtn.style.flexGrow = 1;
            modRow.Add(togglePendingBtn);

            card.Add(modRow);

            // Dialog simulation actions row
            var simActionsRow = new VisualElement();
            simActionsRow.style.flexDirection = FlexDirection.Row;
            simActionsRow.style.marginBottom = 6;

            var simRateBtn = CreateButton("Rate Now", new Color(0.18f, 0.38f, 0.62f), Color.white, () =>
            {
                RateControl.UserActed(RateUserAction.RateNow);
                RefreshData();
            });
            simRateBtn.style.flexGrow = 1;
            simRateBtn.style.marginRight = 4;
            simActionsRow.Add(simRateBtn);

            var simRemindBtn = CreateButton("Remind Later", new Color(0.48f, 0.36f, 0.12f), Color.white, () =>
            {
                RateControl.UserActed(RateUserAction.RemindLater);
                RefreshData();
            });
            simRemindBtn.style.flexGrow = 1;
            simRemindBtn.style.marginRight = 4;
            simActionsRow.Add(simRemindBtn);

            var simDeclineBtn = CreateButton("Decline", new Color(0.45f, 0.20f, 0.22f), Color.white, () =>
            {
                RateControl.UserActed(RateUserAction.Decline);
                RefreshData();
            });
            simDeclineBtn.style.flexGrow = 1;
            simActionsRow.Add(simDeclineBtn);

            card.Add(simActionsRow);

            // Danger Reset button
            var resetBtn = CreateButton("Reset All Saved State (PlayerPrefs)", new Color(0.55f, 0.18f, 0.20f), Color.white, () =>
            {
                RateControl.ResetAll();
                RefreshData();
            });
            resetBtn.style.height = 26;
            card.Add(resetBtn);

            return card;
        }

        private VisualElement BuildStoreSection()
        {
            var card = CreateCard("Store & System Info");

            var rc = RateControl.Instance;
            var cfg = rc != null ? rc.Config : null;

            CreateRow(card, "Platform / Installer", $"{Application.platform} / \"{Application.installerName}\"");
            CreateRow(card, "App Identifier / Version", $"{Application.identifier} / v{Application.version}");

            if (cfg != null)
            {
                CreateRow(card, "Key Prefix", cfg.StorageKeyPrefix);
                CreateRow(card, "Android Package ID", cfg.ResolvedAndroidId);
                CreateRow(card, "iOS / Steam App ID", $"{(string.IsNullOrEmpty(cfg.iOSAppId) ? "-" : cfg.iOSAppId)} / {(string.IsNullOrEmpty(cfg.SteamAppId) ? "-" : cfg.SteamAppId)}");
            }

            var linksRow = new VisualElement();
            linksRow.style.flexDirection = FlexDirection.Row;
            linksRow.style.marginTop = 6;

            var testRateBtn = CreateButton("Test RateNow()", new Color(0.22f, 0.23f, 0.28f), Color.white, () =>
            {
                RateControl.RateNow();
            });
            testRateBtn.style.flexGrow = 1;
            testRateBtn.style.marginRight = 4;
            linksRow.Add(testRateBtn);

            var testMoreGamesBtn = CreateButton("Test MoreGames()", new Color(0.22f, 0.23f, 0.28f), Color.white, () =>
            {
                RateControl.ShowMoreGames();
            });
            testMoreGamesBtn.style.flexGrow = 1;
            testMoreGamesBtn.style.marginRight = 4;
            linksRow.Add(testMoreGamesBtn);

            var copyReportBtn = CreateButton("Copy Report", new Color(0.22f, 0.23f, 0.28f), Color.white, () =>
            {
                string report = GenerateDiagnosticReport();
                GUIUtility.systemCopyBuffer = report;
                Debug.Log($"[RateDebugOverlay] Diagnostic report copied:\n{report}");
            });
            copyReportBtn.style.flexGrow = 1;
            linksRow.Add(copyReportBtn);

            card.Add(linksRow);
            return card;
        }

        private VisualElement BuildEventLogSection()
        {
            var card = CreateCard("Recent Event Log");

            var headerRow = new VisualElement();
            headerRow.style.flexDirection = FlexDirection.Row;
            headerRow.style.justifyContent = Justify.SpaceBetween;
            headerRow.style.alignItems = Align.Center;
            headerRow.style.marginBottom = 6;

            var logTitle = new Label("Captured Events");
            logTitle.style.fontSize = 11;
            logTitle.style.color = new StyleColor(new Color(0.7f, 0.7f, 0.75f));
            headerRow.Add(logTitle);

            var clearLogBtn = CreateSmallButton("Clear", () =>
            {
                _eventHistory.Clear();
                RefreshEventLog();
            });
            headerRow.Add(clearLogBtn);
            card.Add(headerRow);

            _eventLogContainer = new VisualElement();
            _eventLogContainer.style.backgroundColor = new StyleColor(new Color(0.06f, 0.06f, 0.08f));
            _eventLogContainer.style.borderTopWidth = 1;
            _eventLogContainer.style.borderBottomWidth = 1;
            _eventLogContainer.style.borderLeftWidth = 1;
            _eventLogContainer.style.borderRightWidth = 1;
            _eventLogContainer.style.borderTopColor = new StyleColor(new Color(0.18f, 0.18f, 0.22f));
            _eventLogContainer.style.borderBottomColor = new StyleColor(new Color(0.18f, 0.18f, 0.22f));
            _eventLogContainer.style.borderLeftColor = new StyleColor(new Color(0.18f, 0.18f, 0.22f));
            _eventLogContainer.style.borderRightColor = new StyleColor(new Color(0.18f, 0.18f, 0.22f));
            _eventLogContainer.style.borderTopLeftRadius = 6;
            _eventLogContainer.style.borderTopRightRadius = 6;
            _eventLogContainer.style.borderBottomLeftRadius = 6;
            _eventLogContainer.style.borderBottomRightRadius = 6;
            _eventLogContainer.style.paddingTop = 6;
            _eventLogContainer.style.paddingBottom = 6;
            _eventLogContainer.style.paddingLeft = 8;
            _eventLogContainer.style.paddingRight = 8;
            _eventLogContainer.style.minHeight = 60;

            card.Add(_eventLogContainer);
            RefreshEventLog();

            return card;
        }

        #endregion
    }
}
