using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wagenheimer.RateControl.Editor
{
    // Scene Filter section: lists, startup rule, per-scene checker and the Suggest buttons.
    internal sealed partial class RateConfigEditor
    {
        private static VisualElement SceneFilterContent(SerializedObject so)
        {
            var c = new VisualElement();
            var cfg = (RateConfig)so.targetObject;

            c.Add(new PropertyField(so.FindProperty("BlacklistedScenes"), "Ignored Scenes (never prompt)"));
            c.Add(new PropertyField(so.FindProperty("AllowedScenes"), "Allowed Scenes (only prompt here)"));
            c.Add(new PropertyField(so.FindProperty("NeverPromptOnStartupScreens"), "Never On Startup Screens"));
            c.Add(new PropertyField(so.FindProperty("RequireEventBeforePrompt"), "Wait For LogEvent"));
            c.Add(new PropertyField(so.FindProperty("SceneSettleSeconds"), "Scene Settle Seconds"));

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.marginTop = 6;
            buttons.style.marginBottom = 4;
            var suggestIgnore = new Button(() => ApplySuggestion(so, ignored: true)) { text = "Suggest Ignored Scenes" };
            var suggestAllow  = new Button(() => ApplySuggestion(so, ignored: false)) { text = "Suggest Allowed (Hub) Scenes" };
            suggestIgnore.style.flexGrow = suggestAllow.style.flexGrow = 1;
            suggestIgnore.tooltip = "Adds menu, loading, splash, credits and gameplay scenes from Build Settings to Ignored Scenes.";
            suggestAllow.tooltip  = "Adds the hub scenes the player returns to after a level (school, map, lobby...) to Allowed Scenes.";
            buttons.Add(suggestIgnore);
            buttons.Add(suggestAllow);
            c.Add(buttons);

            var warnings = new VisualElement();
            c.Add(warnings);

            var checkerTitle = new Label("Scene checker (Build Settings)");
            checkerTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            checkerTitle.style.marginTop = 6;
            checkerTitle.style.marginBottom = 2;
            c.Add(checkerTitle);
            var table = new VisualElement();
            c.Add(table);

            string lastKey = null;
            void Refresh()
            {
                if (cfg == null) return;
                var scenes = RateSceneAdvisor.Analyze(cfg);
                var warn = RateSceneAdvisor.Warnings(cfg);
                var key = string.Join("|", scenes.Select(s => s.Name + s.Allowed + s.EnabledInBuild)) + "#" + string.Join("|", warn);
                if (key == lastKey) return;
                lastKey = key;

                warnings.Clear();
                foreach (var w in warn)
                {
                    var box = new HelpBox(w, HelpBoxMessageType.Warning);
                    box.style.marginBottom = 2;
                    warnings.Add(box);
                }

                table.Clear();
                if (scenes.Count == 0)
                {
                    table.Add(new HelpBox("No scenes in Build Settings.", HelpBoxMessageType.Info));
                    return;
                }
                foreach (var s in scenes) table.Add(SceneRow(s));
            }

            Refresh();
            c.schedule.Execute(Refresh).Every(500);
            return c;
        }

        private static VisualElement SceneRow(RateSceneAdvisor.SceneInfo s)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 1;
            if (!s.EnabledInBuild) row.style.opacity = 0.5f;

            var chip = new Label(s.Allowed ? "CAN PROMPT" : "BLOCKED");
            chip.style.width = 78;
            chip.style.unityTextAlign = TextAnchor.MiddleCenter;
            chip.style.fontSize = 9;
            chip.style.unityFontStyleAndWeight = FontStyle.Bold;
            chip.style.color = Color.white;
            chip.style.paddingTop = chip.style.paddingBottom = 1;
            chip.style.marginRight = 6;
            chip.style.borderTopLeftRadius = chip.style.borderTopRightRadius =
            chip.style.borderBottomLeftRadius = chip.style.borderBottomRightRadius = 3;
            bool suspicious = s.Allowed && (s.Role == RateSceneAdvisor.SceneRole.NeverPrompt || s.Role == RateSceneAdvisor.SceneRole.Gameplay);
            chip.style.backgroundColor = suspicious ? kOrange : s.Allowed ? kGreen : kGray;
            row.Add(chip);

            var name = new Label(s.Name + (s.EnabledInBuild ? "" : "  (disabled in build)"));
            name.style.width = 150;
            name.style.overflow = Overflow.Hidden;
            row.Add(name);

            var hint = new Label(s.Allowed ? s.RoleWhy ?? "" : s.Reason ?? "");
            hint.style.flexGrow = 1;
            hint.style.flexShrink = 1;
            hint.style.fontSize = 10;
            hint.style.color = suspicious ? kOrange : kSilver;
            hint.style.whiteSpace = WhiteSpace.Normal;
            row.Add(hint);
            row.tooltip = s.Path;
            return row;
        }

        internal static void ApplySuggestion(SerializedObject so, bool ignored)
        {
            var cfg = (RateConfig)so.targetObject;
            var names = ignored ? RateSceneAdvisor.SuggestIgnored(cfg) : RateSceneAdvisor.SuggestAllowed(cfg);
            var listName = ignored ? "Ignored Scenes" : "Allowed Scenes";
            if (names.Count == 0)
            {
                EditorUtility.DisplayDialog("Rate Control", $"Nothing to add to {listName}: no matching scene in Build Settings is missing from it.", "OK");
                return;
            }

            var lines = string.Join("\n", names.Select(n => $"  {n}  ({RateSceneAdvisor.Classify(n).why})"));
            if (!EditorUtility.DisplayDialog("Rate Control", $"Add these scenes to {listName}?\n\n{lines}\n\nReview the list: the guess is based on scene names.", "Add", "Cancel"))
                return;

            Undo.RecordObject(cfg, $"Suggest {listName}");
            var list = ignored ? (cfg.BlacklistedScenes ??= new System.Collections.Generic.List<string>())
                               : (cfg.AllowedScenes ??= new System.Collections.Generic.List<string>());
            foreach (var n in names) list.Add(n);
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssetIfDirty(cfg);
            so.Update();
        }
    }
}
