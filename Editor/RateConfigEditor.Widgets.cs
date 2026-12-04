using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wagenheimer.RateControl.Editor
{
    // Reusable inspector widgets: collapsible platform rows, the Amazon row and section foldouts.
    internal sealed partial class RateConfigEditor
    {
        // ── Collapsible platform row ──────────────────────────────────────────────

        private VisualElement CollapsiblePlatform(
            string title, Color accent,
            string description,
            string howToFind, string consoleUrl,
            SerializedProperty prop,
            System.Func<string, string> buildPreview,
            System.Func<string, string> buildTestUrl)
        {
            var outer = new VisualElement();
            outer.style.marginBottom = 3;

            // ── Header row (always visible, clickable) ────────────────────────────
            var header = new VisualElement();
            header.style.flexDirection    = FlexDirection.Row;
            header.style.alignItems       = Align.Center;
            header.style.backgroundColor  = new Color(0.21f, 0.21f, 0.21f);
            header.style.borderLeftColor  = accent;
            header.style.borderLeftWidth  = 3;
            header.style.borderTopColor         = new Color(0.27f, 0.27f, 0.27f);
            header.style.borderTopWidth         = 1;
            header.style.borderBottomColor      = new Color(0.27f, 0.27f, 0.27f);
            header.style.borderBottomWidth      = 1;
            header.style.borderRightColor       = new Color(0.27f, 0.27f, 0.27f);
            header.style.borderRightWidth       = 1;
            header.style.borderTopLeftRadius    = 3;
            header.style.borderTopRightRadius   = 3;
            header.style.borderBottomLeftRadius = 3;
            header.style.borderBottomRightRadius = 3;
            header.style.paddingLeft    = 10;
            header.style.paddingRight   = 8;
            header.style.paddingTop     = 6;
            header.style.paddingBottom  = 6;

            var arrow = new Label("▶");
            arrow.style.color       = new Color(0.55f, 0.55f, 0.55f);
            arrow.style.fontSize    = 9;
            arrow.style.marginRight = 6;
            arrow.style.width       = 10;
            header.Add(arrow);

            var titleLabel = new Label(title);
            titleLabel.style.fontSize                = 11;
            titleLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            titleLabel.style.color                   = accent;
            titleLabel.style.flexGrow                = 1;
            header.Add(titleLabel);

            var statusLabel = new Label("not configured");
            statusLabel.style.fontSize   = 10;
            statusLabel.style.color      = new Color(0.38f, 0.38f, 0.38f);
            statusLabel.style.marginLeft = 6;
            statusLabel.style.alignSelf  = Align.Center;
            header.Add(statusLabel);

            // ── Expanded content (hidden by default) ──────────────────────────────
            var content = new VisualElement();
            content.style.display           = DisplayStyle.None;
            content.style.backgroundColor   = new Color(0.17f, 0.17f, 0.17f);
            content.style.borderLeftColor   = accent;
            content.style.borderLeftWidth   = 3;
            content.style.borderBottomColor      = new Color(0.27f, 0.27f, 0.27f);
            content.style.borderBottomWidth      = 1;
            content.style.borderRightColor       = new Color(0.27f, 0.27f, 0.27f);
            content.style.borderRightWidth       = 1;
            content.style.borderBottomLeftRadius = 3;
            content.style.borderBottomRightRadius = 3;
            content.style.paddingLeft   = 12;
            content.style.paddingRight  = 10;
            content.style.paddingTop    = 8;
            content.style.paddingBottom = 8;

            // Description
            var desc = new Label(description);
            desc.style.whiteSpace   = WhiteSpace.Normal;
            desc.style.fontSize     = 10;
            desc.style.color        = new Color(0.58f, 0.58f, 0.58f);
            desc.style.marginBottom = 7;
            content.Add(desc);

            // How-to row (optional)
            if (!string.IsNullOrEmpty(howToFind))
            {
                var howRow = new VisualElement();
                howRow.style.flexDirection = FlexDirection.Row;
                howRow.style.alignItems    = Align.FlexStart;
                howRow.style.marginBottom  = 8;

                var howLabel = new Label(howToFind);
                howLabel.style.whiteSpace = WhiteSpace.Normal;
                howLabel.style.fontSize   = 10;
                howLabel.style.color      = new Color(0.38f, 0.72f, 0.98f);
                howLabel.style.flexGrow   = 1;
                howLabel.style.flexShrink = 1;
                howRow.Add(howLabel);

                if (!string.IsNullOrEmpty(consoleUrl))
                {
                    var btn = new Button(() => Application.OpenURL(consoleUrl));
                    RateControlUIStyle.ApplyIconText(btn, "Open ↗");
                    SmallBtn(btn, accent);
                    howRow.Add(btn);
                }
                content.Add(howRow);
            }

            // Field
            content.Add(new PropertyField(prop, prop.displayName));

            // Divider
            var divider = new VisualElement();
            divider.style.height          = 1;
            divider.style.backgroundColor = new Color(0.28f, 0.28f, 0.28f);
            divider.style.marginTop       = 7;
            divider.style.marginBottom    = 6;
            content.Add(divider);

            // URL preview row
            var previewRow = new VisualElement();
            previewRow.style.flexDirection = FlexDirection.Row;
            previewRow.style.alignItems    = Align.FlexStart;
            content.Add(previewRow);

            var urlLabel = new Label("URL: (fill in field above)");
            urlLabel.style.fontSize                = 9;
            urlLabel.style.unityFontStyleAndWeight = FontStyle.Italic;
            urlLabel.style.color                   = new Color(0.40f, 0.40f, 0.40f);
            urlLabel.style.whiteSpace              = WhiteSpace.Normal;
            urlLabel.style.flexGrow                = 1;
            urlLabel.style.flexShrink              = 1;
            previewRow.Add(urlLabel);

            var openBtn = new Button();
            RateControlUIStyle.ApplyIconText(openBtn, "Open ↗");
            SmallBtn(openBtn, new Color(0.35f, 0.75f, 0.42f));
            openBtn.style.display = DisplayStyle.None;
            previewRow.Add(openBtn);

            // ── Toggle logic ──────────────────────────────────────────────────────
            bool expanded = false;
            void SetExpanded(bool v)
            {
                expanded = v;
                arrow.text                   = v ? "▼" : "▶";
                content.style.display        = v ? DisplayStyle.Flex : DisplayStyle.None;
                // round only bottom corners when expanded, all when collapsed
                header.style.borderBottomLeftRadius  = v ? 0 : 3;
                header.style.borderBottomRightRadius = v ? 0 : 3;
            }

            header.RegisterCallback<ClickEvent>(_ => SetExpanded(!expanded));

            // ── Poll: update status label + URL preview ───────────────────────────
            var currentTestUrl = new string[1];
            openBtn.clicked += () => { if (!string.IsNullOrEmpty(currentTestUrl[0])) Application.OpenURL(currentTestUrl[0]); };

            string lastValue = null;
            outer.schedule.Execute(() =>
            {
                prop.serializedObject.Update();
                var v = prop.stringValue;
                if (v == lastValue) return;
                lastValue = v;

                bool hasVal = !string.IsNullOrEmpty(v);

                // Header status
                statusLabel.text         = hasVal ? v : "not configured";
                statusLabel.style.color  = hasVal
                    ? new Color(0.45f, 0.80f, 0.50f)
                    : new Color(0.38f, 0.38f, 0.38f);

                // URL preview
                var preview = hasVal ? buildPreview?.Invoke(v) : null;
                currentTestUrl[0] = hasVal ? buildTestUrl?.Invoke(v) : null;
                bool hasUrl = !string.IsNullOrEmpty(preview);
                urlLabel.text       = hasUrl ? "URL: " + preview : "URL: (fill in field above)";
                urlLabel.style.color = hasUrl
                    ? new Color(0.42f, 0.82f, 0.48f)
                    : new Color(0.40f, 0.40f, 0.40f);
                openBtn.style.display = !string.IsNullOrEmpty(currentTestUrl[0])
                    ? DisplayStyle.Flex : DisplayStyle.None;
            }).Every(300);

            outer.Add(header);
            outer.Add(content);
            return outer;
        }

        // ── Amazon compact row (nothing to configure) ─────────────────────────────

        private static VisualElement AmazonRow()
        {
            var row = new VisualElement();
            row.style.flexDirection       = FlexDirection.Row;
            row.style.alignItems          = Align.Center;
            row.style.backgroundColor     = new Color(0.21f, 0.21f, 0.21f);
            row.style.borderLeftColor     = kOrange;
            row.style.borderLeftWidth     = 3;
            row.style.borderTopColor      = new Color(0.27f, 0.27f, 0.27f);
            row.style.borderTopWidth      = 1;
            row.style.borderBottomColor   = new Color(0.27f, 0.27f, 0.27f);
            row.style.borderBottomWidth   = 1;
            row.style.borderRightColor    = new Color(0.27f, 0.27f, 0.27f);
            row.style.borderRightWidth    = 1;
            row.style.borderTopLeftRadius = row.style.borderTopRightRadius =
            row.style.borderBottomLeftRadius = row.style.borderBottomRightRadius = 3;
            row.style.paddingLeft   = 10;
            row.style.paddingRight  = 10;
            row.style.paddingTop    = 6;
            row.style.paddingBottom = 6;
            row.style.marginBottom  = 3;

            var title = new Label("Amazon Appstore");
            title.style.fontSize                = 11;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color                   = kOrange;
            title.style.flexGrow                = 1;
            row.Add(title);

            var badge = new Label("auto  ✓");
            badge.style.fontSize   = 10;
            badge.style.color      = new Color(0.95f, 0.58f, 0.10f);
            badge.style.marginLeft = 6;
            row.Add(badge);

            return row;
        }

        // ── Outer section foldout ─────────────────────────────────────────────────

        private static VisualElement Section(string title, Color accent, VisualElement content)
        {
            var wrapper = new VisualElement();
            wrapper.style.marginBottom    = 6;
            wrapper.style.borderLeftWidth = 2;
            wrapper.style.borderLeftColor = accent;

            var foldout = new Foldout { text = string.Empty, value = true };

            var toggle = foldout.Q<Toggle>();
            toggle.style.backgroundColor = new Color(0.20f, 0.20f, 0.20f);
            toggle.style.paddingTop      = 4;
            toggle.style.paddingBottom   = 4;
            toggle.style.paddingLeft     = 8;
            toggle.style.marginBottom    = 0;

            var check = toggle.Q<VisualElement>(className: "unity-toggle__checkmark");
            if (check != null) check.style.display = DisplayStyle.None;

            var lbl = new Label(title.ToUpper());
            lbl.style.fontSize                = 10;
            lbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            lbl.style.color                   = accent;
            lbl.style.flexGrow                = 1;
            lbl.style.alignSelf               = Align.Center;
            toggle.Add(lbl);

            var inner = foldout.Q<VisualElement>(className: "unity-foldout__content");
            if (inner != null) { inner.style.marginLeft = 0; inner.style.paddingTop = 4; }

            foldout.Add(content);
            wrapper.Add(foldout);
            return wrapper;
        }
    }
}
