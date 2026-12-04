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

        /// <summary>Section 0: the same checker as the RateConfig inspector, with the same fixes.</summary>
        private Section BuildSectionHealth()
        {
            var sec = new Section
            {
                Title = "0. RateConfig Health",
                Subtitle = "Same checks as the RateConfig inspector: stores, timing, scenes, dialog, saved state and start-up."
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

            var issues = RateConfigHealth.Check(cfg);
            if (issues.All(i => i.Severity == HealthSeverity.Info))
                sec.Items.Add(new CheckResult
                {
                    Title = "RateConfig checks out",
                    Status = CheckStatus.Pass,
                    Detail = RateHealthPanel.ActivePlatformSummary(cfg, EditorUserBuildSettings.activeBuildTarget)
                });

            foreach (var issue in issues)
            {
                var check = new CheckResult
                {
                    Title = issue.Title,
                    Status = issue.Severity == HealthSeverity.Error ? CheckStatus.Fail
                           : issue.Severity == HealthSeverity.Warning ? CheckStatus.Warning
                           : CheckStatus.Info,
                    Detail = issue.Detail
                };
                check.WithFacts($"Inspector section: {RateConfigHealth.AreaTitle(issue.Area)}");
                if (issue.Fix != null)
                {
                    var captured = issue;
                    check.ActionLabel = issue.FixLabel;
                    check.Action = () => { RateConfigHealth.ApplyFix(cfg, captured); RunChecks(); };
                }
                else
                {
                    check.ActionLabel = "Open RateConfig";
                    check.Action = () => { Selection.activeObject = cfg; EditorGUIUtility.PingObject(cfg); };
                }
                sec.Items.Add(check);
            }
            return sec;
        }

        private Section BuildSectionTiming()
        {
            ScanTimingHooks();
            var sec = new Section
            {
                Title = "5. Good Moments, Analytics & Cloud Save",
                Subtitle = "Code hooks that make the prompt smarter. Scene and timing settings are checked in section 0."
            };

            if (_activeConfig == null)
            {
                sec.Items.Add(new CheckResult
                {
                    Title = "No RateConfig to check",
                    Status = CheckStatus.Fail,
                    Detail = "Create a RateConfig first (section 1)."
                });
                return sec;
            }

            AddMomentChecks(sec);
            AddAnalyticsAndCloudChecks(sec);
            return sec;
        }

        private void AddMomentChecks(Section sec)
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
    }
}
