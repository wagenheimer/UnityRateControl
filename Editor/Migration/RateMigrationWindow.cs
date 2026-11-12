using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>
    /// Migration Assistant: every check (passed ones too), one-click automatic fixes, and precise
    /// AI instructions for whatever must be done by hand.
    /// </summary>
    public sealed class RateMigrationWindow : EditorWindow
    {
        private MigrationReport _report;
        private ScrollView _scroll;
        private bool _showDone = true;

        [MenuItem("Tools/Wagenheimer/Rate Control/Legacy Migration Assistant...", priority = 51)]
        public static void Open()
        {
            var w = GetWindow<RateMigrationWindow>();
            w.titleContent = new GUIContent("Rate Migration");
            w.minSize = new Vector2(560, 480);
            w.Show();
            w.Rescan();
        }

        private void OnEnable()
        {
            RateMigrationRunner.Completed += OnRunnerCompleted;
        }

        private void OnDisable()
        {
            RateMigrationRunner.Completed -= OnRunnerCompleted;
        }

        private void OnRunnerCompleted() => Rescan();

        private void CreateGUI()
        {
            rootVisualElement.Clear();
            RateControlUIStyle.Apply(rootVisualElement);
            rootVisualElement.AddToClassList("rc-root");

            _scroll = new ScrollView();
            _scroll.style.flexGrow = 1;
            rootVisualElement.Add(_scroll);
            Rescan();
        }

        private void Rescan()
        {
            _report = RateLegacyScanner.GetReport(forceRescan: true);
            Render();
        }

        private void Render()
        {
            if (_scroll == null || _report == null) return;
            _scroll.Clear();

            _scroll.Add(RateControlUIStyle.CreateHeader("Legacy Migration Assistant",
                "Finds every trace of the old in-house RateControl, fixes what is safe automatically and writes precise instructions for the rest.",
                PackageVersion()));

            _scroll.Add(SummaryRow());
            _scroll.Add(Toolbar());

            if (RateMigrationRunner.IsResumePending || EditorApplication.isCompiling)
                _scroll.Add(RateControlUIStyle.CreateCallout("Scripts changed: Unity is recompiling. The migration continues on its own afterwards.", "info"));

            foreach (var category in MigrationCategory.Order)
            {
                var items = _report.Issues.Where(i => i.Category == category && (_showDone || i.State != MigrationState.Done)).ToList();
                if (items.Count == 0) continue;

                int pending = items.Count(i => i.IsPending);
                var card = RateControlUIStyle.CreateCard(category, pending > 0 ? $"{pending} to do" : "All good");
                card.style.marginBottom = 8;
                foreach (var issue in items.OrderBy(i => StateRank(i.State)))
                    card.Add(Row(issue));
                _scroll.Add(card);
            }

            _scroll.Add(LogCard());
        }

        private static int StateRank(MigrationState s) => s switch
        {
            MigrationState.Manual => 0,
            MigrationState.AutoFix => 1,
            MigrationState.Info => 2,
            _ => 3
        };

        private VisualElement SummaryRow()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.marginBottom = 8;

            row.Add(RateControlUIStyle.CreateMetricCard("Automatic", _report.AutoFixCount.ToString(), out var auto));
            if (_report.AutoFixCount > 0) auto.style.color = new Color(0.95f, 0.65f, 0.15f);
            row.Add(RateControlUIStyle.CreateMetricCard("Manual / AI", _report.ManualCount.ToString(), out var manual));
            if (_report.ManualCount > 0) manual.style.color = new Color(0.95f, 0.30f, 0.30f);
            row.Add(RateControlUIStyle.CreateMetricCard("Verified", _report.DoneCount.ToString(), out var done));
            done.style.color = new Color(0.24f, 0.78f, 0.44f);
            return row;
        }

        private VisualElement Toolbar()
        {
            var card = RateControlUIStyle.CreateCard("Actions", $"Scanned {_report.ScannedAt:HH:mm:ss}");
            card.style.marginBottom = 8;

            if (!_report.HasPending)
            {
                card.Add(RateControlUIStyle.CreateCallout("Nothing left to migrate. This project uses the modern RateControl.", "pass"));
            }

            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.flexWrap = Wrap.Wrap;

            var fixAll = RateControlUIStyle.CreateButton("⚡ Fix Everything Automatically", "rc-btn-primary", () =>
            {
                if (!EditorUtility.DisplayDialog("RateControl Migration",
                        $"Apply {_report.AutoFixCount} automatic fix(es)?\n\nEvery changed or deleted file is backed up to\n" +
                        "Library/RateControlMigration/Backup/ first.", "Fix Everything", "Cancel")) return;
                RateMigrationRunner.RunAll();
                Rescan();
            });
            fixAll.SetEnabled(_report.AutoFixCount > 0);
            bar.Add(fixAll);

            bar.Add(RateControlUIStyle.CreateButton("🔄 Re-scan", "rc-btn-secondary", Rescan));

            var copy = RateControlUIStyle.CreateButton("📋 Copy AI Instructions", "rc-btn-secondary", () =>
            {
                EditorGUIUtility.systemCopyBuffer = RateMigrationAiPrompt.Build(_report);
                ShowNotification(new GUIContent("AI instructions copied"));
            });
            copy.SetEnabled(_report.HasPending);
            bar.Add(copy);

            var save = RateControlUIStyle.CreateButton($"💾 Save {RateMigrationAiPrompt.FileName}", "rc-btn-secondary", () =>
            {
                var path = RateMigrationAiPrompt.SaveToProjectRoot(_report);
                EditorUtility.RevealInFinder(path);
            });
            save.SetEnabled(_report.HasPending);
            bar.Add(save);

            bar.Add(RateControlUIStyle.CreateButton("📂 Backups", "rc-btn-secondary", () =>
            {
                Directory.CreateDirectory(RateMigrationBackup.Root);
                EditorUtility.RevealInFinder(RateMigrationBackup.Root);
            }));

            var toggle = new Toggle("Show verified items") { value = _showDone };
            toggle.style.marginLeft = 8;
            toggle.RegisterValueChangedCallback(e => { _showDone = e.newValue; Render(); });
            bar.Add(toggle);

            card.Add(bar);
            return card;
        }

        private VisualElement Row(MigrationIssue issue)
        {
            var row = new VisualElement();
            row.AddToClassList("rc-check-row");

            var info = new VisualElement();
            info.AddToClassList("rc-check-info");
            info.style.flexShrink = 1;
            info.style.flexGrow = 1;

            var title = new Label(issue.Title);
            title.AddToClassList("rc-check-title");
            title.style.whiteSpace = WhiteSpace.Normal;
            info.Add(title);

            if (!string.IsNullOrEmpty(issue.Detail))
            {
                var d = new Label(issue.Detail);
                d.AddToClassList("rc-check-desc");
                d.style.whiteSpace = WhiteSpace.Normal;
                info.Add(d);
            }

            foreach (var fact in issue.Facts)
            {
                var f = new Label("• " + fact);
                f.style.fontSize = 10;
                f.style.whiteSpace = WhiteSpace.Normal;
                f.style.color = new Color(0.62f, 0.62f, 0.67f);
                f.style.marginLeft = 6;
                info.Add(f);
            }

            if (!string.IsNullOrEmpty(issue.Snippet))
            {
                var code = new Label(issue.Snippet);
                code.style.unityFont = EditorGUIUtility.Load("Fonts/RobotoMono/RobotoMono-Regular.ttf") as Font;
                code.style.fontSize = 10;
                code.style.whiteSpace = WhiteSpace.Normal;
                code.style.backgroundColor = new Color(0, 0, 0, 0.25f);
                code.style.paddingLeft = code.style.paddingRight = 6;
                code.style.paddingTop = code.style.paddingBottom = 3;
                code.style.marginTop = 3;
                info.Add(code);
            }

            if (issue.State == MigrationState.Manual && !string.IsNullOrEmpty(issue.AiInstruction))
            {
                var how = new Label("How: " + issue.AiInstruction);
                how.style.fontSize = 10;
                how.style.whiteSpace = WhiteSpace.Normal;
                how.style.color = new Color(0.95f, 0.80f, 0.50f);
                how.style.marginTop = 3;
                info.Add(how);
            }

            var actions = new VisualElement();
            actions.AddToClassList("rc-check-actions");
            actions.style.flexShrink = 0;

            var (badgeText, severity) = issue.State switch
            {
                MigrationState.Done => ("DONE", "pass"),
                MigrationState.AutoFix => ("AUTO", "warn"),
                MigrationState.Manual => ("MANUAL", "fail"),
                _ => ("INFO", "info")
            };
            actions.Add(RateControlUIStyle.CreateBadge(badgeText, severity));

            if (issue.State == MigrationState.AutoFix && issue.Fix != null)
            {
                actions.Add(RateControlUIStyle.CreateButton("Fix", "rc-btn-primary", () =>
                {
                    RateMigrationRunner.RunSingle(issue);
                    Rescan();
                }));
            }

            if (!string.IsNullOrEmpty(issue.AssetPath))
            {
                actions.Add(RateControlUIStyle.CreateButton(issue.AssetPath.EndsWith(".cs") ? "Open" : "Ping", "rc-btn-secondary", () =>
                {
                    var obj = AssetDatabase.LoadMainAssetAtPath(issue.AssetPath);
                    if (obj == null) return;
                    if (issue.AssetPath.EndsWith(".cs")) AssetDatabase.OpenAsset(obj, Mathf.Max(1, issue.Line));
                    else { Selection.activeObject = obj; EditorGUIUtility.PingObject(obj); }
                }));
            }

            if (issue.State == MigrationState.Manual || issue.State == MigrationState.Info && issue.AiInstruction != null)
            {
                actions.Add(RateControlUIStyle.CreateButton("Copy for AI", "rc-btn-secondary", () =>
                {
                    EditorGUIUtility.systemCopyBuffer = RateMigrationAiPrompt.Build(_report, issue);
                    ShowNotification(new GUIContent("Instruction copied"));
                }));
            }

            row.Add(info);
            row.Add(actions);
            return row;
        }

        private VisualElement LogCard()
        {
            var log = RateMigrationRunner.Log;
            var card = RateControlUIStyle.CreateCard("Migration log", log.Count == 0 ? "Nothing run yet in this session" : $"{log.Count} entries");
            foreach (var line in log.TakeLast(60))
            {
                var l = new Label(line);
                l.style.fontSize = 10;
                l.style.whiteSpace = WhiteSpace.Normal;
                l.style.color = line.Contains("✖") ? new Color(0.95f, 0.45f, 0.45f) : new Color(0.75f, 0.75f, 0.78f);
                card.Add(l);
            }
            if (log.Count > 0)
            {
                var clear = RateControlUIStyle.CreateButton("Clear log", "rc-btn-secondary", () => { RateMigrationRunner.ClearLog(); Render(); });
                clear.style.alignSelf = Align.FlexStart;
                card.Add(clear);
            }
            return card;
        }

        private static string PackageVersion()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(RateMigrationWindow).Assembly);
            return info != null ? info.version : "dev";
        }
    }
}
