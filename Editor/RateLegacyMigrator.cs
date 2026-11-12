using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using Wagenheimer.RateControl.Editor.Migration;

namespace Wagenheimer.RateControl.Editor
{
    /// <summary>
    /// Entry point for migrating the legacy Green Sauce Games in-house RateControl to
    /// <c>com.wagenheimer.ratecontrol</c>. The work lives in <c>Editor/Migration/</c>:
    /// <list type="bullet">
    ///   <item><see cref="RateLegacyScanner"/>: every check (RateConfig, dialog script and prefab, components in every
    ///     scene/prefab including Main, game code call sites, runtime integration, legacy files, dependencies).</item>
    ///   <item><see cref="RateMigrationRunner"/>: ordered automatic fixes with backups, resuming after recompiles.</item>
    ///   <item><see cref="RateMigrationAiPrompt"/>: exact instructions for whatever cannot be automated.</item>
    ///   <item><see cref="RateMigrationWindow"/>: the Migration Assistant UI.</item>
    /// </list>
    /// </summary>
    public static class RateLegacyMigrator
    {
        public const string LegacyRateControlGuid = RateLegacyScanner.KnownLegacyRateControlGuid;

        /// <summary>Compact summary kept for the Dashboard / Setup windows.</summary>
        public sealed class DetectionResult
        {
            public MigrationReport Report;
            public bool IsLegacyDetected => Report != null && Report.HasPending;
            public int AutoFixCount => Report?.AutoFixCount ?? 0;
            public int ManualCount => Report?.ManualCount ?? 0;
            public List<string> Details = new();
        }

        [MenuItem("Tools/Wagenheimer/Rate Control/Quick Actions/Migrate Legacy RateControl...", priority = 69)]
        public static void MenuMigrate() => RateMigrationWindow.Open();

        /// <summary>Cached scan (refreshed automatically when assets change).</summary>
        public static DetectionResult Detect()
        {
            var report = RateLegacyScanner.GetReport();
            return new DetectionResult
            {
                Report = report,
                Details = report.Pending.Select(i => $"[{(i.State == MigrationState.AutoFix ? "auto" : "manual")}] {i.Title}").ToList()
            };
        }

        /// <summary>
        /// Applies every automatic fix (after a confirmation when <paramref name="interactive"/>) and opens the
        /// Migration Assistant with whatever is left. Returns false when cancelled.
        /// </summary>
        public static bool Migrate(bool interactive = true)
        {
            var report = RateLegacyScanner.GetReport(forceRescan: true);
            if (interactive)
            {
                if (report.AutoFixCount == 0)
                {
                    RateMigrationWindow.Open();
                    return true;
                }

                var list = string.Join("\n", report.Pending.Where(i => i.State == MigrationState.AutoFix).Take(12).Select(i => "• " + i.Title));
                if (!EditorUtility.DisplayDialog("Migrate to Modern RateControl",
                        $"{report.AutoFixCount} automatic fix(es):\n\n{list}\n\n" +
                        (report.ManualCount > 0 ? $"{report.ManualCount} item(s) need manual work; the assistant generates AI instructions for them.\n\n" : "") +
                        "Every changed or deleted file is backed up to Library/RateControlMigration/Backup/.",
                        "Migrate Now", "Cancel"))
                    return false;
            }

            RateMigrationRunner.RunAll();
            if (interactive) RateMigrationWindow.Open();
            return true;
        }
    }
}
