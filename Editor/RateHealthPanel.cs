using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wagenheimer.RateControl.Editor
{
    /// <summary>Live list of <see cref="HealthIssue"/>s for one config, refreshed while the owning UI is visible.</summary>
    internal sealed class RateHealthModel
    {
        private const int RefreshMs = 700;

        private readonly Action _afterFix;
        private string _key;

        public RateConfig Config { get; private set; }
        public List<HealthIssue> Issues { get; private set; } = new();
        public event Action Changed;

        public RateHealthModel(RateConfig config, Action afterFix = null)
        {
            _afterFix = afterFix;
            SetConfig(config);
        }

        public IEnumerable<HealthIssue> Problems => Issues.Where(i => i.Severity != HealthSeverity.Info);
        public int Errors => Issues.Count(i => i.Severity == HealthSeverity.Error);
        public int Warnings => Issues.Count(i => i.Severity == HealthSeverity.Warning);

        public void SetConfig(RateConfig config)
        {
            Config = config;
            _key = null;
            Refresh();
        }

        /// <summary>Keeps the issues current while <paramref name="host"/> is in a panel.</summary>
        public void Attach(VisualElement host) => host.schedule.Execute(Refresh).Every(RefreshMs);

        public void Refresh()
        {
            var fresh = Config != null ? RateConfigHealth.Check(Config) : new List<HealthIssue>();
            var key = string.Join("\n", fresh.Select(i => i.Key));
            if (key == _key) return;
            _key = key;
            Issues = fresh;
            Changed?.Invoke();
        }

        public void Apply(HealthIssue issue)
        {
            RateConfigHealth.ApplyFix(Config, issue);
            _afterFix?.Invoke();
            Refresh();
        }

        public void FixAllSafe()
        {
            var fixable = Problems.Where(i => i.Fix != null && i.SafeFix).ToList();
            if (fixable.Count == 0) return;
            var lines = string.Join("\n", fixable.Select(i => $"• {i.FixLabel}  ({i.Title})"));
            if (!EditorUtility.DisplayDialog("Rate Control", $"Apply these fixes?\n\n{lines}", "Apply", "Cancel")) return;
            foreach (var issue in fixable) RateConfigHealth.ApplyFix(Config, issue);
            _afterFix?.Invoke();
            Refresh();
        }
    }

    /// <summary>
    /// The health card shown at the top of the RateConfig inspector and on the Dashboard: status, active target,
    /// every error / warning with its fix, and the tips folded away.
    /// </summary>
    internal static class RateHealthPanel
    {
        internal static readonly Color Cyan   = new Color(0.30f, 0.62f, 0.82f);
        internal static readonly Color Green  = new Color(0.20f, 0.68f, 0.32f);
        internal static readonly Color Orange = new Color(0.95f, 0.58f, 0.10f);
        internal static readonly Color Red    = new Color(0.86f, 0.30f, 0.30f);
        internal static readonly Color Silver = new Color(0.65f, 0.65f, 0.68f);
        internal static readonly Color Dim    = new Color(0.62f, 0.62f, 0.62f);

        /// <param name="showArea">Opens the section of an area; null hides the Show buttons.</param>
        public static VisualElement Build(RateHealthModel model, Action<HealthArea> showArea, string okMessage)
        {
            var card = new VisualElement();
            card.style.backgroundColor = new Color(0.15f, 0.17f, 0.20f);
            card.style.borderLeftWidth = 3;
            card.style.paddingLeft = card.style.paddingRight = 10;
            card.style.paddingTop = card.style.paddingBottom = 8;
            card.style.marginBottom = 8;
            Round(card, 4);

            var titleRow = Row();
            var title = new Label("RATE CONTROL HEALTH");
            title.style.fontSize = 12;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = Cyan;
            title.style.flexGrow = 1;
            titleRow.Add(title);
            var pill = Chip("", Green);
            titleRow.Add(pill);
            card.Add(titleRow);

            var targetLine = new Label();
            targetLine.style.fontSize = 10;
            targetLine.style.color = Dim;
            targetLine.style.whiteSpace = WhiteSpace.Normal;
            targetLine.style.marginTop = 2;
            targetLine.style.marginBottom = 6;
            card.Add(targetLine);

            var buttons = Row();
            buttons.style.flexWrap = Wrap.Wrap;
            var fixAll = ToolButton("Fix All Safe", model.FixAllSafe, Green);
            buttons.Add(fixAll);
            buttons.Add(ToolButton("Setup & Checklist", SetupChecklistWindow.Open, Cyan));
            buttons.Add(ToolButton("Guide", RateControlDocWindow.Open, Silver));
            card.Add(buttons);

            var list = new VisualElement();
            list.style.marginTop = 6;
            card.Add(list);

            var tips = new Foldout { value = false };
            tips.style.marginTop = 4;
            card.Add(tips);

            void Render()
            {
                var problems = model.Problems.ToList();
                int errors = model.Errors, warnings = model.Warnings;
                var infos = model.Issues.Where(i => i.Severity == HealthSeverity.Info).ToList();
                var color = errors > 0 ? Red : warnings > 0 ? Orange : Green;

                pill.text = model.Config == null ? "NO CONFIG"
                          : errors > 0 ? $"{errors} ERROR{(errors > 1 ? "S" : "")}" + (warnings > 0 ? $" · {warnings} WARN" : "")
                          : warnings > 0 ? $"{warnings} WARNING{(warnings > 1 ? "S" : "")}"
                          : "READY";
                pill.style.backgroundColor = model.Config == null ? Red : color;
                card.style.borderLeftColor = model.Config == null ? Red : color;

                var bt = EditorUserBuildSettings.activeBuildTarget;
                targetLine.text = model.Config == null
                    ? "No RateConfig asset. Create one with Tools > Wagenheimer > Rate Control > Quick Actions > Create Rate Config Asset."
                    : $"Active build target: {bt}.  {ActivePlatformSummary(model.Config, bt)}";

                int safe = problems.Count(i => i.Fix != null && i.SafeFix);
                fixAll.text = $"Fix All Safe ({safe})";
                fixAll.style.display = safe > 1 ? DisplayStyle.Flex : DisplayStyle.None;

                list.Clear();
                if (model.Config != null && problems.Count == 0) list.Add(Callout(okMessage, Green));
                foreach (var issue in problems) list.Add(IssueRow(model, issue, showArea));

                tips.text = $"Tips ({infos.Count})";
                tips.style.display = infos.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                tips.Clear();
                foreach (var issue in infos) tips.Add(IssueRow(model, issue, showArea));
            }

            Render();
            model.Changed += Render;
            return card;
        }

        /// <summary>The issues of one area, shown at the top of its inspector section.</summary>
        public static VisualElement AreaIssues(RateHealthModel model, HealthArea area)
        {
            var box = new VisualElement();
            box.style.marginBottom = 4;
            void Render()
            {
                box.Clear();
                foreach (var issue in model.Issues.Where(i => i.Area == area)) box.Add(IssueRow(model, issue, null));
            }
            Render();
            model.Changed += Render;
            return box;
        }

        public static string ActivePlatformSummary(RateConfig cfg, BuildTarget bt)
        {
            foreach (StorePlatform p in Enum.GetValues(typeof(StorePlatform)))
            {
                if (!RateConfigHealth.IsActive(p, bt)) continue;
                var s = RateConfigHealth.Describe(cfg, p);
                return !s.Enabled ? $"Rate is OFF on {p}." : s.Ready ? $"Tapping Rate opens: {s.Summary}." : $"{p}: {s.Summary} (needs an id).";
            }
            return "Rate uses the platform's default store.";
        }

        private static VisualElement IssueRow(RateHealthModel model, HealthIssue issue, Action<HealthArea> showArea)
        {
            var color = issue.Severity == HealthSeverity.Error ? Red : issue.Severity == HealthSeverity.Warning ? Orange : Cyan;

            var row = Row();
            row.style.alignItems = Align.FlexStart;
            row.style.marginBottom = 3;
            row.style.paddingLeft = 6;
            row.style.paddingRight = 4;
            row.style.paddingTop = 4;
            row.style.paddingBottom = 4;
            row.style.backgroundColor = new Color(color.r, color.g, color.b, 0.09f);
            row.style.borderLeftWidth = 3;
            row.style.borderLeftColor = color;
            Round(row, 3);

            var chip = Chip(issue.Severity == HealthSeverity.Error ? "ERROR" : issue.Severity == HealthSeverity.Warning ? "WARN" : "TIP", color);
            chip.style.width = 44;
            chip.style.marginRight = 6;
            chip.style.marginTop = 1;
            row.Add(chip);

            var text = new VisualElement();
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            var title = new Label(issue.Title);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.whiteSpace = WhiteSpace.Normal;
            text.Add(title);
            var detail = new Label(showArea != null ? $"{issue.Detail}  [{RateConfigHealth.AreaTitle(issue.Area)}]" : issue.Detail);
            detail.style.fontSize = 10;
            detail.style.color = Dim;
            detail.style.whiteSpace = WhiteSpace.Normal;
            text.Add(detail);
            row.Add(text);

            var actions = new VisualElement();
            actions.style.flexShrink = 0;
            if (issue.Fix != null)
            {
                var fix = new Button(() => model.Apply(issue)) { text = issue.FixLabel };
                StyleSmall(fix, Green, filled: true);
                actions.Add(fix);
            }
            if (showArea != null)
            {
                var go = new Button(() => showArea(issue.Area)) { text = "Show" };
                StyleSmall(go, Silver, filled: false);
                actions.Add(go);
            }
            row.Add(actions);
            return row;
        }

        // ── Small widgets ─────────────────────────────────────────────────────────

        public static VisualElement Row()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            return row;
        }

        public static Label Chip(string text, Color color)
        {
            var chip = new Label(text);
            chip.style.fontSize = 9;
            chip.style.unityFontStyleAndWeight = FontStyle.Bold;
            chip.style.color = Color.white;
            chip.style.backgroundColor = color;
            chip.style.unityTextAlign = TextAnchor.MiddleCenter;
            chip.style.paddingLeft = chip.style.paddingRight = 5;
            chip.style.paddingTop = chip.style.paddingBottom = 1;
            Round(chip, 3);
            return chip;
        }

        public static VisualElement Callout(string message, Color color)
        {
            var box = new VisualElement();
            box.style.backgroundColor = new Color(color.r, color.g, color.b, 0.10f);
            box.style.borderLeftWidth = 3;
            box.style.borderLeftColor = color;
            box.style.paddingLeft = 8;
            box.style.paddingRight = 6;
            box.style.paddingTop = box.style.paddingBottom = 5;
            box.style.marginBottom = 4;
            Round(box, 3);
            var lbl = new Label(message);
            lbl.style.whiteSpace = WhiteSpace.Normal;
            lbl.style.fontSize = 10;
            box.Add(lbl);
            return box;
        }

        public static Button ToolButton(string text, Action clicked, Color accent)
        {
            var b = new Button(clicked) { text = text };
            b.style.fontSize = 10;
            b.style.paddingLeft = b.style.paddingRight = 10;
            b.style.paddingTop = b.style.paddingBottom = 3;
            b.style.marginLeft = 0;
            b.style.marginRight = 5;
            b.style.marginBottom = 2;
            b.style.color = accent;
            b.style.backgroundColor = new Color(accent.r * 0.35f, accent.g * 0.35f, accent.b * 0.35f, 1f);
            Border(b, accent, 1);
            Round(b, 3);
            return b;
        }

        public static void StyleSmall(Button b, Color accent, bool filled)
        {
            b.style.fontSize = 9;
            b.style.paddingLeft = b.style.paddingRight = 7;
            b.style.paddingTop = b.style.paddingBottom = 2;
            b.style.marginLeft = 4;
            b.style.marginBottom = 2;
            b.style.color = filled ? Color.white : accent;
            b.style.backgroundColor = filled
                ? new StyleColor(new Color(accent.r * 0.7f, accent.g * 0.7f, accent.b * 0.7f, 1f))
                : new StyleColor(StyleKeyword.Null);
            Border(b, accent, 1);
            Round(b, 3);
        }

        public static void Border(VisualElement e, Color color, float width)
        {
            e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = color;
            e.style.borderTopWidth = e.style.borderBottomWidth = e.style.borderLeftWidth = e.style.borderRightWidth = width;
        }

        public static void Round(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius =
            e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;
        }
    }
}
