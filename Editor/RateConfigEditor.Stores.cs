using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wagenheimer.RateControl.Editor
{
    // "Where Players Rate": one card per platform with its channel, the id it needs, what opens and a Test button.
    internal sealed partial class RateConfigEditor
    {
        private VisualElement StoresContent(SerializedObject so)
        {
            var c = new VisualElement();
            c.Add(SyncBar(so));
            c.Add(LookupCard(so, "Finds the iOS App Id and Steam App Id of the game you already published (plus the More Games pages)."));

            c.Add(PlatformCard(so, StorePlatform.Android, "Android", kGreen, body =>
            {
                body.Add(new PropertyField(so.FindProperty("AndroidPackageId"), "Package Id (empty = Player Settings)"));
                body.Add(Hint(() =>
                {
                    var player = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
                    return string.IsNullOrEmpty(Cfg.AndroidPackageId)
                        ? $"Uses Player Settings: {player}"
                        : $"Player Settings: {player}";
                }));
            }));

            c.Add(PlatformCard(so, StorePlatform.iOS, "iOS", kSilver, body =>
                body.Add(new PropertyField(so.FindProperty("iOSAppId"), "App Store Id (Apple ID)"))));

            c.Add(PlatformCard(so, StorePlatform.MacOS, "macOS", kSilver, body =>
            {
                body.Add(new PropertyField(so.FindProperty("MacOs"), "Channel"));
                body.Add(ShowWhen(new PropertyField(so.FindProperty("MacAppStoreId"), "Mac App Store Id"), () => Cfg.MacOs == MacOsChannel.MacAppStore));
                body.Add(ShowWhen(new PropertyField(so.FindProperty("SteamAppId"), "Steam App Id"), () => Cfg.MacOs == MacOsChannel.Steam));
                body.Add(ShowWhen(new PropertyField(so.FindProperty("MacGameStoreUrl"), "MacGameStore URL"), () => Cfg.MacOs == MacOsChannel.MacGameStore));
            }));

            c.Add(PlatformCard(so, StorePlatform.Windows, "Windows", kBlue, body =>
            {
                body.Add(new PropertyField(so.FindProperty("Windows"), "Channel"));
                body.Add(ShowWhen(new PropertyField(so.FindProperty("SteamAppId"), "Steam App Id"), () => Cfg.Windows == StandaloneChannel.Steam));
            }));

            c.Add(PlatformCard(so, StorePlatform.Linux, "Linux", kSteam, body =>
            {
                body.Add(new PropertyField(so.FindProperty("Linux"), "Channel"));
                body.Add(ShowWhen(new PropertyField(so.FindProperty("SteamAppId"), "Steam App Id"), () => Cfg.Linux == StandaloneChannel.Steam));
            }));

            var note = new Label("Steam App Id is shared by macOS, Windows and Linux. Windows Store (UWP) and Amazon need no setup.");
            note.style.fontSize = 9;
            note.style.color = kDim;
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.marginTop = 2;
            c.Add(note);
            return c;
        }

        private VisualElement SyncBar(SerializedObject so)
        {
            var bar = new VisualElement();
            bar.style.marginBottom = 6;

            var gameConfig = RateBuildPreprocessor.FindGameConfig();
            var status = new Label(gameConfig != null
                ? $"Linked to GameConfig '{gameConfig.name}': store ids and channels are synced on every build" +
                  (Cfg.AutoSyncOnBuild ? "." : " (Auto-Sync On Build is off).")
                : "No BuildPipeline GameConfig found: ids are read from Player Settings.");
            status.style.fontSize = 10;
            status.style.color = gameConfig != null ? kGreen : kDim;
            status.style.whiteSpace = WhiteSpace.Normal;
            status.style.marginBottom = 4;
            bar.Add(status);

            var row = RateHealthPanel.Row();
            row.style.flexWrap = Wrap.Wrap;
            row.Add(RateHealthPanel.ToolButton("Sync Now", () =>
            {
                bool changed = RateBuildPreprocessor.SyncConfig(Cfg, EditorUserBuildSettings.activeBuildTarget);
                so.Update();
                _health.Refresh();
                EditorUtility.DisplayDialog("Rate Control", changed
                    ? "Store ids and channels were updated from GameConfig / Player Settings."
                    : "Already up to date with GameConfig / Player Settings.", "OK");
            }, kCyan));

            var presets = new Label("Desktop presets:");
            presets.style.fontSize = 10;
            presets.style.color = kDim;
            presets.style.marginRight = 4;
            presets.style.marginLeft = 4;
            row.Add(presets);
            row.Add(Preset("All Steam", so, MacOsChannel.Steam, StandaloneChannel.Steam));
            row.Add(Preset("Mac App Store", so, MacOsChannel.MacAppStore, StandaloneChannel.None));
            row.Add(Preset("MacGameStore", so, MacOsChannel.MacGameStore, StandaloneChannel.None));
            row.Add(Preset("Desktop Off", so, MacOsChannel.None, StandaloneChannel.None));
            bar.Add(row);
            return bar;
        }

        private Button Preset(string label, SerializedObject so, MacOsChannel mac, StandaloneChannel pc)
        {
            var b = new Button(() =>
            {
                so.Update();
                so.FindProperty("MacOs").enumValueIndex = (int)mac;
                so.FindProperty("Windows").enumValueIndex = (int)pc;
                so.FindProperty("Linux").enumValueIndex = (int)pc;
                so.ApplyModifiedProperties();
                _health.Refresh();
            }) { text = label };
            b.tooltip = $"macOS: {mac}, Windows: {pc}, Linux: {pc}";
            RateHealthPanel.StyleSmall(b, kSilver, filled: false);
            return b;
        }

        private VisualElement PlatformCard(SerializedObject so, StorePlatform platform, string name, Color accent, Action<VisualElement> fillBody)
        {
            var card = new VisualElement();
            card.style.marginBottom = 4;
            card.style.paddingLeft = 8;
            card.style.paddingRight = 6;
            card.style.paddingTop = 5;
            card.style.paddingBottom = 5;
            card.style.backgroundColor = new Color(0.21f, 0.21f, 0.21f);
            card.style.borderLeftWidth = 3;
            RateHealthPanel.Round(card, 3);

            var head = RateHealthPanel.Row();
            var title = new Label(name);
            title.style.fontSize = 11;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = accent;
            title.style.marginRight = 6;
            head.Add(title);
            var active = RateHealthPanel.Chip("ACTIVE TARGET", kYellow);
            head.Add(active);
            var spacer = new VisualElement { style = { flexGrow = 1 } };
            head.Add(spacer);
            var state = RateHealthPanel.Chip("", kGreen);
            head.Add(state);
            card.Add(head);

            var summary = new Label();
            summary.style.fontSize = 10;
            summary.style.color = kDim;
            summary.style.whiteSpace = WhiteSpace.Normal;
            summary.style.marginTop = 1;
            summary.style.marginBottom = 3;
            card.Add(summary);

            var body = new VisualElement();
            fillBody(body);
            card.Add(body);

            var urlRow = RateHealthPanel.Row();
            urlRow.style.marginTop = 2;
            var url = new Label();
            url.style.fontSize = 9;
            url.style.color = new Color(0.45f, 0.78f, 0.98f);
            url.style.whiteSpace = WhiteSpace.Normal;
            url.style.flexGrow = 1;
            url.style.flexShrink = 1;
            urlRow.Add(url);
            string currentUrl = null;
            var test = new Button(() => { if (!string.IsNullOrEmpty(currentUrl)) Application.OpenURL(currentUrl); }) { text = "Test" };
            test.tooltip = "Opens the review page in your browser.";
            RateHealthPanel.StyleSmall(test, kGreen, filled: false);
            urlRow.Add(test);
            card.Add(urlRow);

            void Render()
            {
                var s = RateConfigHealth.Describe(Cfg, platform);
                bool isActive = RateConfigHealth.IsActive(platform, EditorUserBuildSettings.activeBuildTarget);
                active.style.display = isActive ? DisplayStyle.Flex : DisplayStyle.None;

                Color color;
                if (!s.Enabled) { state.text = "OFF"; color = isActive ? kOrange : kGray; }
                else if (s.Ready) { state.text = "READY"; color = kGreen; }
                else { state.text = "NEEDS ID"; color = isActive ? kRed : kOrange; }
                state.style.backgroundColor = color;
                card.style.borderLeftColor = color;

                summary.text = s.Summary;
                currentUrl = s.ReviewUrl;
                url.text = string.IsNullOrEmpty(s.ReviewUrl) ? "" : "Opens: " + s.ReviewUrl;
                urlRow.style.display = string.IsNullOrEmpty(s.ReviewUrl) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            Render();
            card.schedule.Execute(Render).Every(400);
            return card;
        }

        private static VisualElement ShowWhen(VisualElement element, Func<bool> visible)
        {
            void Update() => element.style.display = visible() ? DisplayStyle.Flex : DisplayStyle.None;
            Update();
            element.schedule.Execute(Update).Every(300);
            return element;
        }

        private static Label Hint(Func<string> text)
        {
            var label = new Label(text());
            label.style.fontSize = 9;
            label.style.color = kDim;
            label.style.marginLeft = 3;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.schedule.Execute(() => label.text = text()).Every(1000);
            return label;
        }
    }
}
