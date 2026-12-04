using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>
    /// Builds a self-contained Markdown brief for an AI agent (or a developer) covering only what the
    /// assistant could not do on its own: exact files, lines, current code and the expected result.
    /// </summary>
    internal static class RateMigrationAiPrompt
    {
        public const string FileName = "RATECONTROL_MIGRATION_TODO.md";

        public static string Build(MigrationReport report, MigrationIssue only = null)
        {
            var items = only != null ? new[] { only } : report.Pending.OrderBy(i => System.Array.IndexOf(MigrationCategory.Order, i.Category)).ToArray();
            var sb = new StringBuilder();

            sb.AppendLine("# RateControl migration: remaining steps");
            sb.AppendLine();
            sb.AppendLine($"Unity project **{Application.productName}** is moving from the legacy in-house `RateControl` " +
                          "(global-namespace MonoBehaviour + `formRate` dialog) to the package `com.wagenheimer.ratecontrol` " +
                          "(namespace `Wagenheimer.RateControl`). The editor's Migration Assistant already applied every safe automatic fix; " +
                          "the items below need code judgement. Do them in order, keep the game's own style, and do not touch unrelated code.");
            sb.AppendLine();
            AppendApiCheatSheet(sb);

            int n = 1;
            foreach (var issue in items)
            {
                sb.AppendLine($"## {n++}. {issue.Title}");
                sb.AppendLine();
                sb.AppendLine($"- **Area:** {issue.Category}");
                if (!string.IsNullOrEmpty(issue.AssetPath))
                    sb.AppendLine($"- **File:** `{issue.AssetPath}`{(issue.Line > 0 ? $" (line {issue.Line})" : "")}");
                if (!string.IsNullOrEmpty(issue.Detail)) sb.AppendLine($"- **Found:** {issue.Detail}");
                foreach (var f in issue.Facts) sb.AppendLine($"- {f}");
                sb.AppendLine();

                if (!string.IsNullOrEmpty(issue.Snippet))
                {
                    sb.AppendLine("Current code:");
                    sb.AppendLine("```csharp");
                    sb.AppendLine(issue.Snippet);
                    sb.AppendLine("```");
                    sb.AppendLine();
                }

                sb.AppendLine("**What to do:** " + (issue.AiInstruction ?? (issue.State == MigrationState.AutoFix
                    ? "This one is automatic: open *Tools ▸ Wagenheimer ▸ Rate Control ▸ Migration Assistant* and press **Fix** on it " +
                      "(or **Fix Everything Automatically**). If the fix failed, the reason is in the assistant's log; resolve that cause, then run it again."
                    : "Resolve as described above.")));
                sb.AppendLine();
            }

            sb.AppendLine("## Done when");
            sb.AppendLine();
            sb.AppendLine("1. The project compiles with no errors.");
            sb.AppendLine("2. *Tools ▸ Wagenheimer ▸ Rate Control ▸ Migration Assistant* ▸ **Re-scan** shows 0 automatic and 0 manual items.");
            sb.AppendLine("3. In Play Mode, pressing **F8** shows the rate dialog inside the game's UI, and each button closes it.");
            return sb.ToString();
        }

        private static void AppendApiCheatSheet(StringBuilder sb)
        {
            sb.AppendLine("### Legacy → new API");
            sb.AppendLine();
            sb.AppendLine("| Legacy | New |");
            sb.AppendLine("|---|---|");
            sb.AppendLine("| `RateControl` component in Main / scenes | nothing: `RateConfig.AutoInitialize` creates it at startup |");
            sb.AppendLine("| `RateControl.instance` | `RateControl.Instance` (null until initialized) or the static API |");
            sb.AppendLine("| `RateControl.LogEvent()` / `RateControl.instance.LogEvent()` | `RateControl.LogEvent()` |");
            sb.AppendLine("| `RateControl.RateNow()`, `RateNowNativeAndroid/IOS/NonNative` | `RateControl.RateNow()` |");
            sb.AppendLine("| `RateControl.ShowMoreGames()` | `RateControl.ShowMoreGames()` |");
            sb.AppendLine("| `instance.formRate.Show()` / `NeedShowRateScreen = true` | `RateControl.Instance?.ForceShowPrompt()` / `SetPendingPrompt(true)` |");
            sb.AppendLine("| `DontAsk`, `LastVersionRated`, `Save()` | same names on `RateControl.Instance` |");
            sb.AppendLine("| `EventsToShow`, `StartsToShowFirstTime`, `StartsToShowSecondTimeTime`, `LevelsToIgnore`, `LevelsToShow` | `RateConfig.EventsPerPrompt`, `StartsBeforeFirstPrompt`, `StartsBeforeSubsequentPrompts`, `BlacklistedScenes`, `AllowedScenes` |");
            sb.AppendLine("| `formRate : MonoBehaviour` | `formRate : RateDialog` with `override Show()/Hide()`; buttons call `OnRateNow()/OnRemindLater()/OnNoThanks()` |");
            sb.AppendLine("| dialog parented to `Main.main.Canvas` | implement `IRateCanvasProvider.GetDialogParent()` on the main manager (auto-discovered) |");
            sb.AppendLine("| version check against the game config | implement `IRateVersionProvider.GetCurrentVersion()` (auto-discovered) |");
            sb.AppendLine();
            sb.AppendLine("Every file touched by the assistant has a backup in `Library/RateControlMigration/Backup/`.");
            sb.AppendLine();
        }

        public static string SaveToProjectRoot(MigrationReport report)
        {
            var path = Path.GetFullPath(FileName);
            File.WriteAllText(path, Build(report));
            return path;
        }
    }
}
