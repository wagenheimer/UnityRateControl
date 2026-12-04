using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wagenheimer.RateControl.Editor
{
    /// <summary>
    /// RateConfig inspector: a health panel on top (every problem, why it matters and a one-click fix), then one section
    /// per question the developer has: where players rate, when it asks, where it can appear, which dialog, More Games,
    /// saved state and automation. Problems come from <see cref="RateConfigHealth"/>, the same checker the Setup &amp;
    /// Checklist window, the Dashboard and the build validator use.
    /// </summary>
    [CustomEditor(typeof(RateConfig))]
    internal sealed partial class RateConfigEditor : UnityEditor.Editor
    {
        private static readonly Color kCyan   = new Color(0.30f, 0.62f, 0.82f);
        private static readonly Color kGreen  = new Color(0.20f, 0.68f, 0.32f);
        private static readonly Color kOrange = new Color(0.95f, 0.58f, 0.10f);
        private static readonly Color kSilver = new Color(0.65f, 0.65f, 0.68f);
        private static readonly Color kBlue   = new Color(0.15f, 0.47f, 0.83f);
        private static readonly Color kSteam  = new Color(0.24f, 0.52f, 0.80f);
        private static readonly Color kGray   = new Color(0.48f, 0.48f, 0.48f);
        private static readonly Color kYellow = new Color(0.85f, 0.68f, 0.20f);
        private static readonly Color kRed    = new Color(0.86f, 0.30f, 0.30f);
        private static readonly Color kDim    = new Color(0.62f, 0.62f, 0.62f);

        private readonly Dictionary<HealthArea, Foldout> _foldouts = new();
        private readonly Dictionary<HealthArea, VisualElement> _sectionWrappers = new();
        private RateHealthModel _health;

        private RateConfig Cfg => (RateConfig)target;

        public override VisualElement CreateInspectorGUI()
        {
            var so = serializedObject;
            var root = new VisualElement();
            RateControlUIStyle.Apply(root);
            root.style.paddingBottom = 8;

            _foldouts.Clear();
            _sectionWrappers.Clear();
            _health = new RateHealthModel(Cfg, () => so.Update());

            root.Add(RateHealthPanel.Build(_health, ShowArea, "Everything checks out. The prompt waits for a good moment and never shows on a startup screen."));

            AddSection(root, HealthArea.Stores, kCyan, "Which store opens when the player taps Rate, on each platform.", StoresContent(so), true);
            AddSection(root, HealthArea.Timing, kYellow, "How many launches and good moments before the player is asked.", TimingContent(so), true);
            AddSection(root, HealthArea.Scenes, kRed, "Scenes where the prompt may appear: gameplay queues it, the hub shows it.", SceneFilterContent(so), true);
            AddSection(root, HealthArea.Dialog, kGreen, "The popup shown to the player.", DialogContent(so), true);
            AddSection(root, HealthArea.MoreGames, kGreen, "Developer pages opened by RateControl.ShowMoreGames().", MoreGamesContent(so), false);
            AddSection(root, HealthArea.Storage, kGray, "Where the player's answer and counters are saved.", StorageContent(so), false);
            AddSection(root, HealthArea.Automation, kGray, "Start-up, build sync, debug overlay and legacy migration.", AutomationContent(so), false);

            _health.Attach(root);
            return root;
        }

        private void ShowArea(HealthArea area)
        {
            if (!_foldouts.TryGetValue(area, out var foldout)) return;
            foldout.value = true;
            var wrapper = _sectionWrappers[area];
            wrapper.schedule.Execute(() =>
            {
                wrapper.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(wrapper);
                wrapper.style.backgroundColor = new Color(1f, 0.85f, 0.3f, 0.12f);
                wrapper.schedule.Execute(() => wrapper.style.backgroundColor = StyleKeyword.Null).StartingIn(900);
            }).StartingIn(50);
        }

        private void AddSection(VisualElement root, HealthArea area, Color accent, string subtitle, VisualElement content, bool open)
        {
            var wrapper = new VisualElement();
            wrapper.style.marginBottom = 6;
            wrapper.style.borderLeftWidth = 2;
            wrapper.style.borderLeftColor = accent;

            bool hasProblem = _health.Issues.Any(i => i.Area == area && i.Severity != HealthSeverity.Info);
            var foldout = new Foldout { text = string.Empty, value = open || hasProblem };

            var toggle = foldout.Q<Toggle>();
            toggle.style.backgroundColor = new Color(0.20f, 0.20f, 0.20f);
            toggle.style.paddingTop = 4;
            toggle.style.paddingBottom = 4;
            toggle.style.paddingLeft = 8;
            toggle.style.marginBottom = 0;

            var head = new VisualElement();
            head.style.flexGrow = 1;
            var titleRow = RateHealthPanel.Row();
            var lbl = new Label(RateConfigHealth.AreaTitle(area).ToUpperInvariant());
            lbl.style.fontSize = 10;
            lbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            lbl.style.color = accent;
            lbl.style.flexGrow = 1;
            titleRow.Add(lbl);
            var badge = RateHealthPanel.Chip("", kGreen);
            badge.style.marginRight = 6;
            titleRow.Add(badge);
            head.Add(titleRow);
            var sub = new Label(subtitle);
            sub.style.fontSize = 9;
            sub.style.color = kDim;
            sub.style.whiteSpace = WhiteSpace.Normal;
            head.Add(sub);
            // Put the header inside the toggle's input row, next to the arrow: appended to the toggle itself it lands
            // after the input (centred on wide inspectors) and its unwrapped subtitle widens the whole inspector.
            var input = toggle.Q(className: "unity-toggle__input") ?? toggle;
            input.style.flexGrow = 1;
            input.style.flexShrink = 1;
            input.style.minWidth = 0;
            var text = toggle.Q<Label>(className: "unity-toggle__text");
            if (text != null) text.style.display = DisplayStyle.None;
            head.style.flexShrink = 1;
            head.style.minWidth = 0;
            head.style.marginLeft = 4;
            input.Add(head);

            void RenderBadge()
            {
                var mine = _health.Issues.Where(i => i.Area == area).ToList();
                int errors = mine.Count(i => i.Severity == HealthSeverity.Error);
                int warnings = mine.Count(i => i.Severity == HealthSeverity.Warning);
                int tips = mine.Count - errors - warnings;
                badge.text = errors > 0 ? $"{errors} ERROR" : warnings > 0 ? $"{warnings} WARN" : tips > 0 ? $"OK · {tips} TIP" : "OK";
                badge.style.backgroundColor = errors > 0 ? kRed : warnings > 0 ? kOrange : new Color(kGreen.r, kGreen.g, kGreen.b, 0.75f);
            }
            RenderBadge();
            _health.Changed += RenderBadge;

            var inner = foldout.Q<VisualElement>(className: "unity-foldout__content");
            if (inner != null) { inner.style.marginLeft = 0; inner.style.paddingTop = 4; inner.style.paddingLeft = 4; }

            foldout.Add(RateHealthPanel.AreaIssues(_health, area));
            foldout.Add(content);
            wrapper.Add(foldout);
            root.Add(wrapper);

            _foldouts[area] = foldout;
            _sectionWrappers[area] = wrapper;
        }
    }
}
