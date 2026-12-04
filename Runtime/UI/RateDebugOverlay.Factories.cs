using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Wagenheimer.RateControl;

namespace Wagenheimer.RateControl.UI
{
    // Small UI factories (cards, rows, progress bars, buttons, pills) and open/close.
    public partial class RateDebugOverlay
    {
        #region Helpers & UI Factories

        public void SetOpen(bool open)
        {
            _isOpen = open;
            if (_window != null)
            {
                _window.style.display = _isOpen ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_floatingBtn != null)
            {
                _floatingBtn.style.display = (showFloatingButton && !_isOpen) ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_isOpen)
            {
                RefreshData();
            }
        }

        private VisualElement CreateCard(string title)
        {
            var card = new VisualElement();
            card.style.backgroundColor = new StyleColor(new Color(0.12f, 0.13f, 0.16f, 0.9f));
            card.style.borderTopWidth = 1;
            card.style.borderBottomWidth = 1;
            card.style.borderLeftWidth = 1;
            card.style.borderRightWidth = 1;
            card.style.borderTopColor = new StyleColor(new Color(0.20f, 0.21f, 0.26f));
            card.style.borderBottomColor = new StyleColor(new Color(0.20f, 0.21f, 0.26f));
            card.style.borderLeftColor = new StyleColor(new Color(0.20f, 0.21f, 0.26f));
            card.style.borderRightColor = new StyleColor(new Color(0.20f, 0.21f, 0.26f));
            card.style.borderTopLeftRadius = 8;
            card.style.borderTopRightRadius = 8;
            card.style.borderBottomLeftRadius = 8;
            card.style.borderBottomRightRadius = 8;
            card.style.paddingTop = 8;
            card.style.paddingBottom = 8;
            card.style.paddingLeft = 10;
            card.style.paddingRight = 10;
            card.style.marginBottom = 8;

            var titleLbl = new Label(title);
            titleLbl.style.fontSize = 11.5f;
            titleLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            titleLbl.style.color = new StyleColor(new Color(0.6f, 0.8f, 1f));
            titleLbl.style.marginBottom = 6;
            card.Add(titleLbl);

            return card;
        }

        private Label CreateRow(VisualElement parent, string key, string value)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 3;

            var keyLbl = new Label(key);
            keyLbl.style.fontSize = 11;
            keyLbl.style.color = new StyleColor(new Color(0.68f, 0.70f, 0.76f));
            row.Add(keyLbl);

            var valLbl = new Label(value);
            valLbl.style.fontSize = 11;
            valLbl.style.color = new StyleColor(Color.white);
            valLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            row.Add(valLbl);

            parent.Add(row);
            return valLbl;
        }

        private VisualElement CreateProgressBar(out VisualElement fill, Color fillColor)
        {
            var track = new VisualElement();
            track.style.height = 8;
            track.style.backgroundColor = new StyleColor(new Color(0.07f, 0.07f, 0.09f));
            track.style.borderTopLeftRadius = 4;
            track.style.borderTopRightRadius = 4;
            track.style.borderBottomLeftRadius = 4;
            track.style.borderBottomRightRadius = 4;
            track.style.overflow = Overflow.Hidden;
            track.style.marginTop = 3;
            track.style.marginBottom = 4;

            fill = new VisualElement();
            fill.style.height = new StyleLength(new Length(100, LengthUnit.Percent));
            fill.style.width = new StyleLength(new Length(0, LengthUnit.Percent));
            fill.style.backgroundColor = new StyleColor(fillColor);
            fill.style.borderTopLeftRadius = 4;
            fill.style.borderTopRightRadius = 4;
            fill.style.borderBottomLeftRadius = 4;
            fill.style.borderBottomRightRadius = 4;
            track.Add(fill);

            return track;
        }

        private Button CreateButton(string text, Color bg, Color textCol, Action onClick)
        {
            var btn = new Button(onClick);
            btn.text = text;
            btn.style.backgroundColor = new StyleColor(bg);
            btn.style.color = new StyleColor(textCol);
            btn.style.fontSize = 11;
            btn.style.unityFontStyleAndWeight = FontStyle.Bold;
            btn.style.borderTopLeftRadius = 5;
            btn.style.borderTopRightRadius = 5;
            btn.style.borderBottomLeftRadius = 5;
            btn.style.borderBottomRightRadius = 5;
            btn.style.borderTopWidth = 0;
            btn.style.borderBottomWidth = 0;
            btn.style.borderLeftWidth = 0;
            btn.style.borderRightWidth = 0;
            btn.style.paddingTop = 4;
            btn.style.paddingBottom = 4;
            btn.style.paddingLeft = 8;
            btn.style.paddingRight = 8;
            return btn;
        }

        private Button CreateSmallButton(string text, Action onClick)
        {
            var btn = new Button(onClick);
            btn.text = text;
            btn.style.width = 22;
            btn.style.height = 22;
            btn.style.fontSize = 11;
            btn.style.unityFontStyleAndWeight = FontStyle.Bold;
            btn.style.backgroundColor = new StyleColor(new Color(0.22f, 0.23f, 0.28f));
            btn.style.color = new StyleColor(Color.white);
            btn.style.borderTopLeftRadius = 4;
            btn.style.borderTopRightRadius = 4;
            btn.style.borderBottomLeftRadius = 4;
            btn.style.borderBottomRightRadius = 4;
            btn.style.borderTopWidth = 0;
            btn.style.borderBottomWidth = 0;
            btn.style.borderLeftWidth = 0;
            btn.style.borderRightWidth = 0;
            return btn;
        }

        private VisualElement CreatePill(string text, Color bg, Color textCol)
        {
            var pill = new VisualElement();
            pill.style.backgroundColor = new StyleColor(bg);
            pill.style.borderTopLeftRadius = 4;
            pill.style.borderTopRightRadius = 4;
            pill.style.borderBottomLeftRadius = 4;
            pill.style.borderBottomRightRadius = 4;
            pill.style.paddingTop = 1;
            pill.style.paddingBottom = 1;
            pill.style.paddingLeft = 5;
            pill.style.paddingRight = 5;

            var lbl = new Label(text);
            lbl.style.fontSize = 9.5f;
            lbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            lbl.style.color = new StyleColor(textCol);
            pill.Add(lbl);

            return pill;
        }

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
