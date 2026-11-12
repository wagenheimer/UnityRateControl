using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>
    /// Finds and rewrites game code that still talks to the legacy RateControl API
    /// (<c>RateControl.instance.*</c>, <c>RateNowNativeAndroid</c>, …) and adds the missing
    /// <c>using Wagenheimer.RateControl;</c>. Anything without a safe mapping is reported with a
    /// precise instruction instead of being guessed.
    /// </summary>
    internal static class RateCodeRewriter
    {
        public const string UsingLine = "using Wagenheimer.RateControl;";

        internal sealed class Hit
        {
            public int Line;
            public string Code;
            public string Snippet;
            public string Instruction;
        }

        internal sealed class FileHits
        {
            public string Path;
            public int AutoChanges;
            public bool NeedsUsing;
            public bool HasLegacyApi;
            public readonly List<Hit> Manual = new();
            public bool HasWork => AutoChanges > 0 || NeedsUsing || Manual.Count > 0;
        }

        private sealed class Rule
        {
            public Regex Pattern;
            public string Replacement;
        }

        // Order matters: specific statement forms first, generic expression forms last.
        private static readonly Rule[] AutoRules =
        {
            R(@"StartCoroutine\(\s*RateControl\.RateNowNativeAndroid\(\)\s*\)", "RateControl.RateNow()"),
            R(@"RateControl\.(?:RateNowNonNative|RateNowNativeIOS|RateNowNativeAndroid)\(\)", "RateControl.RateNow()"),
            R(@"RateControl\.instance\.(LogEvent|LogStart|ShowMoreGames)\(\)", "RateControl.$1()"),
            R(@"(?m)^(\s*)RateControl\.instance\.formRate\.Show\(\)\s*;", "$1RateControl.Instance?.ForceShowPrompt();"),
            R(@"(?m)^(\s*)RateControl\.instance\.NeedShowRateScreen\s*=\s*([^;]+);", "$1RateControl.Instance?.SetPendingPrompt($2);"),
            R(@"(?m)^(\s*)RateControl\.instance\.(DontAsk|LastVersionRated)\s*=\s*([^;]+);",
              "$1if (RateControl.Instance != null) RateControl.Instance.$2 = $3;"),
            R(@"(?m)^(\s*)RateControl\.instance\.Save\(\)\s*;", "$1RateControl.Instance?.Save();"),
            R(@"RateControl\.instance\.(DontAsk|LastVersionRated|EventCount|StartCount|ShowCount)\b(?!\s*=[^=])", "RateControl.Instance.$1"),
            R(@"RateControl\.instance(?=\s*(?:\)|!=|==|&&|\|\||\?|;))", "RateControl.Instance"),
        };

        private static readonly Regex NeedsNamespace = new(
            @"\bRateControl\.(RateNow|ShowMoreGames|LogEvent|LogStart|Instance|Initialize|UserActed|ResetAll|On[A-Z]\w*)\b|" +
            @"(?<![\w.])(RateDialog|RateUserAction|IRateBlocker|IRateCanvasProvider|IRateVersionProvider|RateConfig)\b");

        private static readonly Regex LegacyApi = new(@"RateControl\.instance\b|RateNowNative|RateNowNonNative");

        private static Rule R(string pattern, string replacement) => new() { Pattern = new Regex(pattern), Replacement = replacement };

        public static IEnumerable<string> EnumerateProjectScripts(RateLegacyScanner.Context ctx = null)
        {
            if (!Directory.Exists("Assets")) yield break;
            var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (ctx != null)
            {
                excluded.UnionWith(ctx.LegacyScriptPaths);
                excluded.UnionWith(ctx.BootstrapPaths);
            }

            foreach (var raw in Directory.EnumerateFiles("Assets", "*.cs", SearchOption.AllDirectories))
            {
                var path = raw.Replace('\\', '/');
                if (excluded.Contains(path)) continue;
                yield return path;
            }
        }

        public static List<FileHits> ScanProject(RateLegacyScanner.Context ctx)
        {
            var result = new List<FileHits>();
            foreach (var path in EnumerateProjectScripts(ctx))
            {
                string text;
                try { text = File.ReadAllText(path); } catch { continue; }
                if (text.Contains("namespace Wagenheimer.RateControl")) continue;
                if (!text.Contains("RateControl") && !NeedsNamespace.IsMatch(text) &&
                    (ctx.DialogClassName == null || !text.Contains(ctx.DialogClassName))) continue;

                var hits = Analyze(path, text, ctx);
                if (hits.HasWork) result.Add(hits);
            }
            return result;
        }

        private static FileHits Analyze(string path, string original, RateLegacyScanner.Context ctx)
        {
            var hits = new FileHits { Path = path, HasLegacyApi = LegacyApi.IsMatch(original) };
            var rewritten = ApplyRules(original, out hits.AutoChanges);
            hits.NeedsUsing = NeedsUsing(rewritten);

            var lines = rewritten.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                var trimmed = line.Trim();
                if (trimmed.StartsWith("//")) continue;

                string instruction = null;
                if (Regex.IsMatch(line, @"RateControl\.instance\b"))
                {
                    instruction = "Legacy singleton access with no automatic mapping. The legacy `RateControl.instance` is gone; " +
                                  "use the static API (`RateControl.LogEvent()`, `RateControl.RateNow()`, `RateControl.ShowMoreGames()`) " +
                                  "or `RateControl.Instance` (null until initialized; read-only counters, `DontAsk`, `LastVersionRated`, `Save()`, " +
                                  "`ForceShowPrompt()`, `SetPendingPrompt(bool)`, `Dialog`). Thresholds now live in RateConfig " +
                                  "(EventsPerPrompt, StartsBeforeFirstPrompt, StartsBeforeSubsequentPrompts, BlacklistedScenes).";
                }
                else if (Regex.IsMatch(line, @"(FindObjectOfType|FindFirstObjectByType|FindAnyObjectByType|GetComponent|GetComponentInChildren|AddComponent)\s*<\s*RateControl\s*>"))
                {
                    instruction = "Do not look up or add the RateControl component. It creates itself (RateConfig.AutoInitialize) and is reachable " +
                                  "through the static `RateControl.Instance`. Replace the lookup with `RateControl.Instance` (may be null) or the static API.";
                }
                else if (ctx.DialogClassName != null && path != ctx.DialogScriptPath &&
                         Regex.IsMatch(line, $@"\b{Regex.Escape(ctx.DialogClassName)}\b") &&
                         !Regex.IsMatch(line, $@"""[^""]*\b{Regex.Escape(ctx.DialogClassName)}\b[^""]*"""))
                {
                    instruction = $"`{ctx.DialogClassName}` is now owned by RateControl, which instantiates it from RateConfig.DialogPrefab. " +
                                  $"Remove fields/lookups of `{ctx.DialogClassName}` here. To open the prompt on demand call " +
                                  "`RateControl.Instance?.ForceShowPrompt();`; to access the live dialog use `RateControl.Instance?.Dialog`.";
                }

                if (instruction == null) continue;
                hits.Manual.Add(new Hit
                {
                    Line = i + 1,
                    Code = trimmed,
                    Snippet = Excerpt(lines, i, 2),
                    Instruction = instruction
                });
            }
            return hits;
        }

        public static string ApplyRules(string text, out int changes)
        {
            changes = 0;
            foreach (var rule in AutoRules)
            {
                int count = rule.Pattern.Matches(text).Count;
                if (count == 0) continue;
                text = rule.Pattern.Replace(text, rule.Replacement);
                changes += count;
            }
            return text;
        }

        public static bool NeedsUsing(string text)
        {
            if (text.Contains(UsingLine) || text.Contains("namespace Wagenheimer.RateControl")) return false;
            var withoutComments = Regex.Replace(text, @"//.*", "");
            return NeedsNamespace.IsMatch(withoutComments);
        }

        public static string AddUsing(string text)
        {
            if (text.Contains(UsingLine)) return text;
            var nl = text.Contains("\r\n") ? "\r\n" : "\n";
            var usings = Regex.Matches(text, @"(?m)^using\s+[\w.]+\s*;[^\n]*\n");
            if (usings.Count == 0) return UsingLine + nl + text;
            var last = usings[usings.Count - 1];
            return text.Insert(last.Index + last.Length, UsingLine + nl);
        }

        /// <summary>Applies every automatic rule and the namespace import to one file. Returns a log line.</summary>
        public static string RewriteFile(string path)
        {
            var original = File.ReadAllText(path);
            var text = ApplyRules(original, out var changes);
            bool addUsing = NeedsUsing(text);
            if (addUsing) text = AddUsing(text);
            if (text == original) return $"{path}: already up to date.";

            RateMigrationBackup.Save(path);
            File.WriteAllText(path, text);
            var parts = new List<string>();
            if (changes > 0) parts.Add($"{changes} legacy call(s) rewritten");
            if (addUsing) parts.Add("added `using Wagenheimer.RateControl;`");
            return $"{path}: {string.Join(", ", parts)}.";
        }

        public static string Excerpt(string[] lines, int index, int radius)
        {
            var sb = new StringBuilder();
            for (int i = Math.Max(0, index - radius); i <= Math.Min(lines.Length - 1, index + radius); i++)
                sb.Append(i + 1).Append(i == index ? " > " : "   ").Append(lines[i].TrimEnd('\r')).Append('\n');
            return sb.ToString().TrimEnd('\n');
        }
    }
}
