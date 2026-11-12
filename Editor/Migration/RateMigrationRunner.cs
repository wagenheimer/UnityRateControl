using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>
    /// Runs the automatic fixes in a safe order and, when scripts were rewritten, resumes after the
    /// domain reload so steps that need the recompiled types (e.g. wiring the upgraded dialog prefab) finish too.
    /// </summary>
    [InitializeOnLoad]
    internal static class RateMigrationRunner
    {
        private const string ResumeKey = "Wagenheimer.RateControl.Migration.ResumePass";
        private const string LogKey = "Wagenheimer.RateControl.Migration.Log";
        private const int MaxPasses = 3;

        public static bool ScriptsChangedThisPass { get; private set; }
        public static bool IsResumePending => SessionState.GetInt(ResumeKey, 0) > 0;

        /// <summary>Everything done in this editor session (survives domain reloads).</summary>
        public static List<string> Log => SessionState.GetString(LogKey, "").Split('\n').Where(l => l.Length > 0).ToList();

        public static event Action Completed;

        static RateMigrationRunner()
        {
            if (!IsResumePending) return;
            EditorApplication.delayCall += Resume;
        }

        public static void MarkScriptsChanged() => ScriptsChangedThisPass = true;

        public static void ClearLog() => SessionState.EraseString(LogKey);

        private static void Append(string line)
        {
            var current = SessionState.GetString(LogKey, "");
            SessionState.SetString(LogKey, current + $"[{DateTime.Now:HH:mm:ss}] {line}\n");
            Debug.Log($"[RateControl Migration] {line}");
        }

        /// <summary>Runs one fix by itself (the row's "Fix" button).</summary>
        public static void RunSingle(MigrationIssue issue)
        {
            if (issue?.Fix == null) return;
            RateMigrationBackup.BeginSession();
            ScriptsChangedThisPass = false;
            RunFix(issue);
            Finish(pass: 1);
        }

        /// <summary>Runs every automatic fix of a fresh scan.</summary>
        public static void RunAll(int pass = 1)
        {
            if (pass == 1)
            {
                RateMigrationBackup.BeginSession();
                Append("── Automatic migration started ──");
            }
            ScriptsChangedThisPass = false;

            // Re-scan between groups: earlier fixes (config creation, upgraded scripts) change later checks.
            var done = new HashSet<string>();
            for (int guard = 0; guard < 8; guard++)
            {
                var report = RateLegacyScanner.GetReport(forceRescan: true);
                var next = report.Issues
                    .Where(i => i.State == MigrationState.AutoFix && i.Fix != null && !done.Contains(i.Id))
                    .OrderBy(i => i.FixOrder)
                    .ToList();
                if (next.Count == 0) break;

                int order = next[0].FixOrder;
                foreach (var issue in next.Where(i => i.FixOrder == order))
                {
                    done.Add(issue.Id);
                    RunFix(issue);
                }
            }

            Finish(pass);
        }

        private static void RunFix(MigrationIssue issue)
        {
            try
            {
                var msg = issue.Fix();
                Append(string.IsNullOrEmpty(msg) ? $"✔ {issue.Title}" : $"✔ {msg}");
            }
            catch (Exception ex)
            {
                Append($"✖ {issue.Title}: {ex.Message}");
                Debug.LogException(ex);
            }
        }

        private static void Finish(int pass)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            RateLegacyScanner.Invalidate();

            if (ScriptsChangedThisPass && pass < MaxPasses)
            {
                // Resume after the recompile; if nothing recompiles (no real change) the delayCall below picks it up.
                SessionState.SetInt(ResumeKey, pass + 1);
                Append("Scripts changed: waiting for Unity to recompile, then the migration continues automatically…");
                // Fallback when nothing recompiles: resume after a short grace period instead.
                var resumeAt = EditorApplication.timeSinceStartup + 4.0;
                void Wait()
                {
                    if (EditorApplication.isCompiling || EditorApplication.timeSinceStartup < resumeAt) return;
                    EditorApplication.update -= Wait;
                    if (IsResumePending) Resume();
                }
                EditorApplication.update += Wait;
            }
            else
            {
                SessionState.EraseInt(ResumeKey);
                var report = RateLegacyScanner.GetReport(forceRescan: true);
                Append(report.HasPending
                    ? $"── Finished: {report.AutoFixCount} automatic and {report.ManualCount} manual item(s) left. Use “Copy AI Instructions” for the manual ones. ──"
                    : "── Finished: the project is fully migrated. ──");
            }

            Completed?.Invoke();
        }

        private static void Resume()
        {
            if (EditorApplication.isCompiling)
            {
                EditorApplication.delayCall += Resume;
                return;
            }

            int pass = SessionState.GetInt(ResumeKey, 0);
            if (pass <= 0) return;
            SessionState.EraseInt(ResumeKey);
            Append($"Resuming migration (pass {pass})…");
            RunAll(pass);
            RateMigrationWindow.Open();
        }
    }
}
