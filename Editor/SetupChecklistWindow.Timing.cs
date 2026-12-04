using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;

namespace Wagenheimer.RateControl.Editor
{
    // Section "Prompt Timing & Scenes": where and when the prompt may appear (startup screens, scene lists,
    // LogEvent / LogSetback, crash guard) plus analytics and cloud-save hooks.
    public sealed partial class SetupChecklistWindow
    {
        private readonly List<string> _setbackLocations = new();
        private readonly List<string> _analyticsLocations = new();
        private readonly List<string> _cloudSaveLocations = new();

        private void ScanTimingHooks()
        {
            _setbackLocations.Clear();
            _analyticsLocations.Clear();
            _cloudSaveLocations.Clear();

            foreach (var guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;

                string text;
                try { text = File.ReadAllText(path); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }

                if (Regex.IsMatch(text, @"RateControl\s*\.\s*LogSetback\b")) _setbackLocations.Add(path);
                if (Regex.IsMatch(text, @"RateControl\s*\.\s*OnAnalyticsEvent\b|\bIRateAnalytics\b")) _analyticsLocations.Add(path);
                if (Regex.IsMatch(text, @"RateControl\s*\.\s*(OnStateChanged|ImportState|ExportState)\b")) _cloudSaveLocations.Add(path);
            }
        }

        private Section BuildSectionTiming()
        {
            ScanTimingHooks();
            var sec = new Section
            {
                Title = "5. Prompt Timing & Scenes",
                Subtitle = "The prompt should appear after a good moment, back in the game's hub, never on a startup screen."
            };

            var cfg = _activeConfig;
            if (cfg == null)
            {
                sec.Items.Add(new CheckResult
                {
                    Title = "No RateConfig to check",
                    Status = CheckStatus.Fail,
                    Detail = "Create a RateConfig first (section 1)."
                });
                return sec;
            }

            AddToggleCheck(sec, cfg.NeverPromptOnStartupScreens,
                "Never on startup screens",
                "Build index 0, the scene the game starts in and splash / loading / main menu / title scenes are blocked.",
                "Turn on Never Prompt On Startup Screens: right now the prompt may appear on the first screen of the game.",
                c => c.NeverPromptOnStartupScreens = true);

            AddToggleCheck(sec, cfg.RequireEventBeforePrompt,
                "Waits for a LogEvent() before prompting",
                "Reaching the start count only makes the player eligible; the prompt follows a completed level.",
                "Turn on Require Event Before Prompt: the start count alone can show the prompt right after launch.",
                c => c.RequireEventBeforePrompt = true);

            AddSceneChecks(sec, cfg);
            AddMomentChecks(sec, cfg);
            AddAnalyticsAndCloudChecks(sec);
            return sec;
        }

        private void AddToggleCheck(Section sec, bool on, string title, string passDetail, string warnDetail, Action<RateConfig> fix)
        {
            var check = new CheckResult
            {
                Title = title,
                Status = on ? CheckStatus.Pass : CheckStatus.Warning,
                Detail = on ? passDetail : warnDetail
            };
            if (!on)
            {
                check.ActionLabel = "Turn On";
                check.Action = () => EditConfig(fix);
            }
            sec.Items.Add(check);
        }

        private void AddSceneChecks(Section sec, RateConfig cfg)
        {
            var scenes = RateSceneAdvisor.Analyze(cfg).Where(s => s.EnabledInBuild).ToList();
            var canPrompt = scenes.Where(s => s.Allowed).Select(s => s.Name).ToList();
            var warnings = RateSceneAdvisor.Warnings(cfg);
            var suggestIgnored = RateSceneAdvisor.SuggestIgnored(cfg);
            var suggestAllowed = RateSceneAdvisor.SuggestAllowed(cfg);

            var check = new CheckResult
            {
                Title = warnings.Count == 0 ? "Scene filter looks right" : "Scene filter needs attention",
                Status = warnings.Count == 0 ? CheckStatus.Pass : CheckStatus.Warning,
                Detail = warnings.Count == 0
                    ? $"The prompt can appear in: {(canPrompt.Count > 0 ? string.Join(", ", canPrompt) : "(none)")}."
                    : string.Join("\n", warnings)
            };
            check.WithFacts($"Can prompt: {(canPrompt.Count > 0 ? string.Join(", ", canPrompt) : "(none)")}");
            check.WithFacts($"Blocked: {string.Join(", ", scenes.Where(s => !s.Allowed).Select(s => s.Name))}");
            if (suggestIgnored.Count > 0) check.WithFacts($"Suggested to ignore: {string.Join(", ", suggestIgnored)}");
            if (suggestAllowed.Count > 0) check.WithFacts($"Suggested hub (allowed): {string.Join(", ", suggestAllowed)}");

            if (suggestIgnored.Count > 0)
            {
                check.ActionLabel = "Suggest Ignored Scenes";
                check.Action = () => { RateConfigEditor.ApplySuggestion(new SerializedObject(cfg), ignored: true); RunChecks(); };
            }
            else if (suggestAllowed.Count > 0 && (cfg.AllowedScenes == null || cfg.AllowedScenes.Count == 0))
            {
                check.ActionLabel = "Suggest Allowed (Hub) Scenes";
                check.Action = () => { RateConfigEditor.ApplySuggestion(new SerializedObject(cfg), ignored: false); RunChecks(); };
            }
            else
            {
                check.ActionLabel = "Open RateConfig";
                check.Action = () => { Selection.activeObject = cfg; EditorGUIUtility.PingObject(cfg); };
            }
            sec.Items.Add(check);
        }

        private void AddMomentChecks(Section sec, RateConfig cfg)
        {
            var setback = new CheckResult
            {
                Title = _setbackLocations.Count > 0 ? "LogSetback() is called after defeats" : "LogSetback() not used (optional)",
                Status = _setbackLocations.Count > 0 ? CheckStatus.Pass : CheckStatus.Info,
                Detail = _setbackLocations.Count > 0
                    ? "A queued prompt waits for the next LogEvent() after the player loses."
                    : "Call RateControl.LogSetback() where the player loses a level, runs out of lives or fails a puzzle, " +
                      "so the prompt is never shown right after a defeat."
            };
            foreach (var loc in _setbackLocations) setback.WithFacts(loc);
            if (_setbackLocations.Count > 0)
            {
                setback.ActionLabel = "Open Script";
                setback.Action = () => OpenFirstScript(_setbackLocations);
            }
            else
            {
                setback.Prompt = "In this Unity project, find where the player loses a level / runs out of lives / fails, " +
                                 "and call RateControl.LogSetback() there (using Wagenheimer.RateControl;).";
            }
            sec.Items.Add(setback);

            AddToggleCheck(sec, cfg.SkipSessionAfterCrash,
                "No prompt in the session after a crash",
                "When the previous session ended unexpectedly, the next one skips the prompt.",
                "Turn on Skip Session After Crash: a player who just crashed may be asked for a rating.",
                c => c.SkipSessionAfterCrash = true);
        }

        private void AddAnalyticsAndCloudChecks(Section sec)
        {
            bool sentry = Type.GetType("Wagenheimer.RateControl.SentryRateAnalytics, Wagenheimer.RateControl") != null;
            var receivers = new List<string>();
            if (sentry) receivers.Add("Sentry breadcrumbs (automatic)");
            receivers.AddRange(_analyticsLocations);

            var analytics = new CheckResult
            {
                Title = receivers.Count > 0 ? "Rate funnel is tracked" : "Rate funnel not tracked (optional)",
                Status = receivers.Count > 0 ? CheckStatus.Pass : CheckStatus.Info,
                Detail = receivers.Count > 0
                    ? "Queued, shown, rated, later, declined and session-skipped steps are reported."
                    : "Subscribe to RateControl.OnAnalyticsEvent or implement IRateAnalytics to measure how many players rate. " +
                      "Installing Sentry for Unity 4.10+ adds breadcrumbs automatically."
            };
            foreach (var r in receivers) analytics.WithFacts(r);
            sec.Items.Add(analytics);

            var cloud = new CheckResult
            {
                Title = _cloudSaveLocations.Count > 0 ? "Rate state is synced with cloud save" : "Rate state not in cloud save (optional)",
                Status = _cloudSaveLocations.Count > 0 ? CheckStatus.Pass : CheckStatus.Info,
                Detail = _cloudSaveLocations.Count > 0
                    ? "A reinstall or a second device keeps the player's rating decision."
                    : "Upload RateControl.OnStateChanged JSON with your cloud save and call RateControl.ImportState(json) " +
                      "after download, so a player who rated is not asked again on a new device."
            };
            foreach (var loc in _cloudSaveLocations) cloud.WithFacts(loc);
            sec.Items.Add(cloud);
        }

        private void EditConfig(Action<RateConfig> change)
        {
            if (_activeConfig == null) return;
            Undo.RecordObject(_activeConfig, "Rate Control checklist fix");
            change(_activeConfig);
            EditorUtility.SetDirty(_activeConfig);
            AssetDatabase.SaveAssetIfDirty(_activeConfig);
            RunChecks();
        }
    }
}
