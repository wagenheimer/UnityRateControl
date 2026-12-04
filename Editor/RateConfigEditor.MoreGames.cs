using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using MoreGamesStore = Wagenheimer.RateControl.Editor.RateConfigHealth.MoreGamesStore;

namespace Wagenheimer.RateControl.Editor
{
    // "More Games": the auto-finder on top, then one row per store marked SET / MISSING / NOT USED, with where-to-find links.
    internal sealed partial class RateConfigEditor
    {
        private static string ProductQuery => Uri.EscapeDataString(PlayerSettings.productName ?? "");

        private VisualElement MoreGamesContent(SerializedObject so)
        {
            var c = new VisualElement();
            c.Add(LookupCard(so, "Finds your developer pages (and the iOS / Steam App Ids) from the game you already published."));
            c.Add(ActiveMoreGamesLine());

            c.Add(MoreGamesRow(so, MoreGamesStore.GooglePlay, kGreen, "MoreGamesGoogleDeveloperName",
                "The developer name exactly as Google Play shows it under the game's title (e.g. Green Sauce Games).",
                v => $"https://play.google.com/store/apps/developer?id={Uri.EscapeDataString(v)}",
                ("Your game on Google Play", () => $"https://play.google.com/store/apps/details?id={Cfg.ResolvedAndroidId}"),
                ("Play Console", () => "https://play.google.com/console")));

            c.Add(MoreGamesRow(so, MoreGamesStore.AppStore, kSilver, "MoreGamesAppleDeveloperId",
                "The number in your App Store developer page URL: apps.apple.com/developer/your-name/id964191738 → 964191738. Not the bundle id.",
                v => $"https://apps.apple.com/developer/id{v}",
                ("Your game on the App Store", () => RateConfigHealth.IsNumeric(Cfg.iOSAppId)
                    ? $"https://apps.apple.com/app/id{Cfg.iOSAppId.Trim()}"
                    : $"https://www.apple.com/us/search/{ProductQuery}?src=serp"),
                ("App Store Connect", () => "https://appstoreconnect.apple.com/apps")));

            c.Add(MoreGamesRow(so, MoreGamesStore.Steam, kSteam, "MoreGamesSteamDeveloperSlug",
                "The part after /developer/ in your Steam developer page: store.steampowered.com/developer/GreenSauceGames → GreenSauceGames.",
                v => $"https://store.steampowered.com/developer/{v}",
                ("Your game on Steam", () => RateConfigHealth.IsNumeric(Cfg.SteamAppId)
                    ? $"https://store.steampowered.com/app/{Cfg.SteamAppId.Trim()}"
                    : $"https://store.steampowered.com/search/?term={ProductQuery}"),
                ("Steamworks", () => "https://partner.steamgames.com/dashboard")));

            c.Add(MoreGamesRow(so, MoreGamesStore.MacGameStore, kOrange, "MoreGamesMacGameStoreUrl",
                "The full address of your publisher page on MacGameStore (https://www.macgamestore.com/...).",
                v => v,
                ("Search MacGameStore", () => $"https://www.google.com/search?q=site%3Amacgamestore.com+{ProductQuery}")));

            c.Add(MoreGamesRow(so, MoreGamesStore.WindowsStore, kBlue, "MoreGamesWindowsPublisherName",
                "The publisher display name from Microsoft Partner Center (Product identity).",
                v => $"https://apps.microsoft.com/search?query={Uri.EscapeDataString(v)}",
                ("Search Microsoft Store", () => $"https://apps.microsoft.com/search?query={ProductQuery}"),
                ("Partner Center", () => "https://partner.microsoft.com/dashboard/apps-and-games/overview")));

            var fallback = new VisualElement();
            fallback.style.marginTop = 4;
            fallback.Add(new PropertyField(so.FindProperty("MoreGamesUrl"), "Fallback Website"));
            fallback.Add(Note("Opened when the store above has no page set, and on itch.io / direct-download builds. Amazon needs nothing: it is automatic."));
            c.Add(fallback);
            return c;
        }

        private VisualElement ActiveMoreGamesLine()
        {
            var row = RateHealthPanel.Row();
            row.style.marginBottom = 6;
            var lbl = new Label();
            lbl.style.fontSize = 10;
            lbl.style.whiteSpace = WhiteSpace.Normal;
            lbl.style.flexGrow = 1;
            lbl.style.flexShrink = 1;
            row.Add(lbl);
            string url = null;
            var test = new Button(() => { if (!string.IsNullOrEmpty(url)) Application.OpenURL(url); }) { text = "Test" };
            RateHealthPanel.StyleSmall(test, kGreen, filled: false);
            row.Add(test);

            void Render()
            {
                var bt = EditorUserBuildSettings.activeBuildTarget;
                url = null;
                foreach (StorePlatform p in Enum.GetValues(typeof(StorePlatform)))
                    if (RateConfigHealth.IsActive(p, bt)) url = RateConfigHealth.MoreGamesUrlFor(Cfg, p);
                bool ok = !string.IsNullOrWhiteSpace(url);
                lbl.text = ok ? $"On {bt}, the More Games button opens: {url}" : $"On {bt}, the More Games button opens nothing yet.";
                lbl.style.color = ok ? kGreen : kOrange;
                test.style.display = ok ? DisplayStyle.Flex : DisplayStyle.None;
            }
            Render();
            row.schedule.Execute(Render).Every(600);
            return row;
        }

        private VisualElement MoreGamesRow(SerializedObject so, MoreGamesStore store, Color accent, string propName, string what,
                                           Func<string, string> pageUrl, params (string label, Func<string> url)[] links)
        {
            var prop = so.FindProperty(propName);
            var outer = new VisualElement();
            outer.style.marginBottom = 4;
            outer.style.borderLeftWidth = 3;
            outer.style.backgroundColor = new Color(0.20f, 0.20f, 0.20f);
            RateHealthPanel.Round(outer, 3);

            var header = RateHealthPanel.Row();
            header.style.paddingLeft = 8;
            header.style.paddingRight = 6;
            header.style.paddingTop = header.style.paddingBottom = 5;
            var arrow = new Label("▶") { style = { fontSize = 9, width = 12, color = kDim } };
            header.Add(arrow);
            var titleCol = new VisualElement { style = { flexGrow = 1, flexShrink = 1 } };
            var title = new Label(RateConfigHealth.MoreGamesStoreName(store)) { style = { fontSize = 11, unityFontStyleAndWeight = FontStyle.Bold, color = accent } };
            titleCol.Add(title);
            var sub = new Label { style = { fontSize = 9, color = kDim, whiteSpace = WhiteSpace.Normal } };
            titleCol.Add(sub);
            header.Add(titleCol);
            var chip = RateHealthPanel.Chip("", kGray);
            chip.style.marginLeft = 6;
            header.Add(chip);
            outer.Add(header);

            var body = new VisualElement();
            body.style.paddingLeft = 20;
            body.style.paddingRight = 8;
            body.style.paddingBottom = 6;

            var whatLbl = new Label(what) { style = { fontSize = 10, whiteSpace = WhiteSpace.Normal, marginBottom = 4 } };
            body.Add(whatLbl);

            var linkRow = RateHealthPanel.Row();
            linkRow.style.flexWrap = Wrap.Wrap;
            linkRow.style.marginBottom = 4;
            var whereLbl = new Label("Where to find it:") { style = { fontSize = 10, color = kDim, marginRight = 2 } };
            linkRow.Add(whereLbl);
            foreach (var (label, url) in links)
            {
                var b = new Button(() => Application.OpenURL(url())) { text = label + " ↗", tooltip = "Opens in your browser." };
                RateHealthPanel.StyleSmall(b, kCyan, filled: false);
                linkRow.Add(b);
            }
            body.Add(linkRow);

            var field = new PropertyField(prop, "Value");
            body.Add(field);

            var previewRow = RateHealthPanel.Row();
            previewRow.style.marginTop = 3;
            var preview = new Label { style = { fontSize = 9, color = new Color(0.45f, 0.80f, 0.50f), whiteSpace = WhiteSpace.Normal, flexGrow = 1, flexShrink = 1 } };
            previewRow.Add(preview);
            string currentUrl = null;
            var test = new Button(() => { if (!string.IsNullOrEmpty(currentUrl)) Application.OpenURL(currentUrl); }) { text = "Test" };
            RateHealthPanel.StyleSmall(test, kGreen, filled: false);
            previewRow.Add(test);
            body.Add(previewRow);
            outer.Add(body);

            bool expanded = false, userToggled = false;
            void SetExpanded(bool v)
            {
                expanded = v;
                arrow.text = v ? "▼" : "▶";
                body.style.display = v ? DisplayStyle.Flex : DisplayStyle.None;
            }
            header.RegisterCallback<ClickEvent>(_ => { userToggled = true; SetExpanded(!expanded); });

            void Render()
            {
                so.Update();
                var value = prop.stringValue?.Trim();
                var usedOn = RateConfigHealth.MoreGamesUsedOn(Cfg, store, EditorUserBuildSettings.activeBuildTarget);
                Color color;
                if (!string.IsNullOrEmpty(value))
                {
                    chip.text = "SET";
                    color = kGreen;
                    sub.text = usedOn != null ? $"{value}  ·  used on {usedOn}" : $"{value}  ·  not used by your current channels";
                }
                else if (usedOn != null)
                {
                    bool covered = RateConfigHealth.IsUrl(Cfg.MoreGamesUrl);
                    chip.text = covered ? "USES FALLBACK" : "MISSING";
                    color = covered ? kYellow : kOrange;
                    sub.text = covered ? $"Used on {usedOn}: opens the fallback website instead of your store page."
                                       : $"Needed on {usedOn}: the More Games button opens nothing there.";
                }
                else
                {
                    chip.text = "NOT USED";
                    color = kGray;
                    sub.text = "Optional: no build of yours ships through this store.";
                }
                chip.style.backgroundColor = color;
                outer.style.borderLeftColor = color;
                header.style.backgroundColor = chip.text == "MISSING"
                    ? new StyleColor(new Color(kOrange.r, kOrange.g, kOrange.b, 0.10f))
                    : new StyleColor(StyleKeyword.Null);
                if (!userToggled && !expanded && chip.text == "MISSING") SetExpanded(true);

                currentUrl = string.IsNullOrEmpty(value) ? null : pageUrl(value);
                preview.text = currentUrl != null ? "Players will see: " + currentUrl : "Players will see: nothing (fill in the value).";
                test.style.display = currentUrl != null ? DisplayStyle.Flex : DisplayStyle.None;
            }

            SetExpanded(false);
            Render();
            outer.schedule.Execute(Render).Every(500);
            return outer;
        }

        // ── Auto-find card ────────────────────────────────────────────────────────

        private VisualElement LookupCard(SerializedObject so, string intro)
        {
            var card = new VisualElement();
            card.style.backgroundColor = new Color(0.13f, 0.20f, 0.28f);
            card.style.borderLeftWidth = 3;
            card.style.borderLeftColor = kCyan;
            card.style.paddingLeft = card.style.paddingRight = 10;
            card.style.paddingTop = card.style.paddingBottom = 8;
            card.style.marginBottom = 8;
            RateHealthPanel.Round(card, 4);

            var title = new Label("FIND MY STORE IDS AUTOMATICALLY") { style = { fontSize = 11, unityFontStyleAndWeight = FontStyle.Bold, color = kCyan } };
            card.Add(title);
            var text = new Label { style = { fontSize = 10, whiteSpace = WhiteSpace.Normal, marginTop = 2, marginBottom = 6 } };
            card.Add(text);

            var row = RateHealthPanel.Row();
            var status = new Label { style = { fontSize = 10, color = kDim, marginLeft = 6, flexShrink = 1, whiteSpace = WhiteSpace.Normal } };
            var results = new VisualElement();

            Button find = null;
            find = RateHealthPanel.ToolButton("Find My Store Ids", () =>
            {
                results.Clear();
                status.text = "Searching the App Store, Google Play and Steam...";
                find.SetEnabled(false);
                RateStoreLookup.Run(Cfg, report =>
                {
                    find.SetEnabled(true);
                    status.text = report.Findings.Count == 0 ? "Nothing found." : $"Found {report.Findings.Count} value(s). Review and apply:";
                    RenderFindings(so, results, report);
                });
            }, kCyan);
            find.style.unityFontStyleAndWeight = FontStyle.Bold;
            find.style.fontSize = 11;
            row.Add(find);
            row.Add(status);
            card.Add(row);
            card.Add(results);

            void RenderIntro()
            {
                var ios = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.iOS);
                var steam = RateConfigHealth.IsNumeric(Cfg.SteamAppId) ? $"App Id {Cfg.SteamAppId.Trim()}" : $"the name '{PlayerSettings.productName}'";
                text.text = $"{intro}\nSearches: App Store by bundle id '{ios}', Google Play by package '{Cfg.ResolvedAndroidId}', Steam by {steam}. " +
                            "Nothing changes until you click Apply.";
            }
            RenderIntro();
            card.schedule.Execute(RenderIntro).Every(2000);
            return card;
        }

        private void RenderFindings(SerializedObject so, VisualElement host, RateStoreLookup.Report report)
        {
            host.Clear();
            host.style.marginTop = 6;
            var changes = report.Findings.Where(f => f.Differs).ToList();

            foreach (var f in report.Findings)
            {
                var row = RateHealthPanel.Row();
                row.style.alignItems = Align.FlexStart;
                row.style.marginBottom = 3;
                row.style.paddingLeft = 6;
                row.style.paddingTop = row.style.paddingBottom = 3;
                row.style.backgroundColor = new Color(1f, 1f, 1f, 0.04f);
                RateHealthPanel.Round(row, 3);

                var col = new VisualElement { style = { flexGrow = 1, flexShrink = 1 } };
                col.Add(new Label($"{f.Label}: {f.Value}") { style = { unityFontStyleAndWeight = FontStyle.Bold, whiteSpace = WhiteSpace.Normal } });
                var state = !f.Differs ? "already set" : f.IsNew ? "new" : $"replaces '{f.Current}'";
                col.Add(new Label($"{state}  ·  {f.Source}") { style = { fontSize = 9, color = f.Differs && !f.IsNew ? kOrange : kDim, whiteSpace = WhiteSpace.Normal } });
                row.Add(col);

                if (f.Differs)
                {
                    Button apply = null;
                    apply = new Button(() =>
                    {
                        RateStoreLookup.Apply(Cfg, new[] { f });
                        so.Update();
                        _health.Refresh();
                        apply.text = "Applied";
                        apply.SetEnabled(false);
                    }) { text = "Apply" };
                    RateHealthPanel.StyleSmall(apply, kGreen, filled: true);
                    row.Add(apply);
                }
                else
                {
                    row.Add(RateHealthPanel.Chip("OK", kGreen));
                }
                host.Add(row);
            }

            if (changes.Count > 1)
            {
                var all = RateHealthPanel.ToolButton($"Apply All ({changes.Count})", () =>
                {
                    RateStoreLookup.Apply(Cfg, changes);
                    so.Update();
                    _health.Refresh();
                    RenderFindings(so, host, report);
                }, kGreen);
                all.style.alignSelf = Align.FlexStart;
                all.style.marginTop = 2;
                host.Add(all);
            }

            foreach (var note in report.Notes)
                host.Add(new Label("• " + note) { style = { fontSize = 9, color = kDim, whiteSpace = WhiteSpace.Normal, marginTop = 2 } });
        }
    }
}
