using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>
    /// Converts the game's own legacy dialog script (e.g. <c>formRate.cs</c>) into a <see cref="RateDialog"/>
    /// in place: keeps every custom line (sounds, tweens, localization, the game's dialog system) and only
    /// changes what the new package needs: base class, <c>Show</c>/<c>Hide</c> overrides and button handlers
    /// that report the choice through <c>OnRateNow</c>/<c>OnRemindLater</c>/<c>OnNoThanks</c>.
    /// </summary>
    internal static class RateDialogScriptUpgrader
    {
        private static readonly (string[] names, string call)[] Handlers =
        {
            (new[] { "RateNow", "RateGame", "Rate", "OnRateClicked", "BtRate", "btRateNow_Click" }, "OnRateNow"),
            (new[] { "RemindLater", "RemindMeLater", "Later", "Remind", "OnLaterClicked" }, "OnRemindLater"),
            (new[] { "NoThanks", "Never", "Decline", "DontAsk", "OnNoThanksClicked" }, "OnNoThanks"),
        };

        private static readonly Regex LegacyStatement = new(
            @"[ \t]*(RateControl\.instance\.[^;]*|RateControl\.RateNow\w*\(\s*\)|StartCoroutine\(\s*RateControl\.[^;]*|RateControl\.Instance\??\.(Save|DontAsk|LastVersionRated)[^;]*)\s*;[ \t]*\r?\n?");

        private static readonly Regex CloseStatement = new(@"\b(Close|Hide)\s*\(\s*\)\s*;");

        public sealed class Result
        {
            public bool Changed;
            public string Text;
            public readonly List<string> Notes = new();
            public readonly List<string> Problems = new();
        }

        public static Result Upgrade(string original, string className)
        {
            var r = new Result { Text = original };
            var text = original;

            var decl = new Regex($@"class\s+{Regex.Escape(className)}\s*:\s*(UnityEngine\.)?MonoBehaviour\b");
            if (decl.IsMatch(text))
            {
                text = decl.Replace(text, $"class {className} : RateDialog", 1);
                r.Notes.Add("base class MonoBehaviour → RateDialog");
            }
            else if (!Regex.IsMatch(text, $@"class\s+{Regex.Escape(className)}\s*:\s*(Wagenheimer\.RateControl\.)?RateDialog\b"))
            {
                r.Problems.Add($"Could not find `class {className} : MonoBehaviour` to change its base class.");
                return r;
            }

            foreach (var (names, call) in Handlers)
                text = UpgradeHandler(text, names, call, r);

            text = EnsureOverride(text, "Show", "gameObject.SetActive(true);", r, null);
            text = EnsureOverride(text, "Hide", "gameObject.SetActive(false);", r,
                HasMethod(text, "Close") ? "Close();" : null);
            text = GuardParentAccessInShow(text, r);

            text = RateCodeRewriter.ApplyRules(text, out _);
            text = RateCodeRewriter.AddUsing(text);

            r.Changed = text != original;
            r.Text = text;
            return r;
        }

        private static bool HasMethod(string text, string name) =>
            Regex.IsMatch(text, $@"\bvoid\s+{name}\s*\(\s*\)");

        private static string UpgradeHandler(string text, string[] names, string call, Result r)
        {
            foreach (var name in names)
            {
                var m = Regex.Match(text, $@"\bvoid\s+{Regex.Escape(name)}\s*\(\s*\)\s*\{{");
                if (!m.Success) continue;

                int open = m.Index + m.Length - 1;
                int close = MatchBrace(text, open);
                if (close < 0) { r.Problems.Add($"Unbalanced braces in {name}()."); return text; }

                var body = text.Substring(open + 1, close - open - 1);
                if (body.Contains(call + "(")) return text;

                var newBody = LegacyStatement.Replace(body, "");
                var closeMatch = CloseStatement.Match(newBody);
                if (closeMatch.Success)
                {
                    // RateControl hides the dialog itself after the action, so the explicit close goes.
                    newBody = newBody.Substring(0, closeMatch.Index) + call + "();" + newBody.Substring(closeMatch.Index + closeMatch.Length);
                }
                else
                {
                    var indent = DetectIndent(text, m.Index) + "    ";
                    newBody = newBody.TrimEnd() + "\n" + indent + call + "();\n" + DetectIndent(text, m.Index);
                }

                r.Notes.Add($"{name}() now reports through {call}()");
                return text.Substring(0, open + 1) + newBody + text.Substring(close);
            }
            return text;
        }

        private static string EnsureOverride(string text, string method, string defaultBody, Result r, string preferredBody)
        {
            var existing = new Regex($@"(?m)^([ \t]*)(?:(?:public|private|protected|internal)\s+)?(?:virtual\s+|new\s+)?void\s+{method}\s*\(\s*\)");
            var m = existing.Match(text);
            if (m.Success)
            {
                if (Regex.IsMatch(m.Value, @"\boverride\b")) return text;
                r.Notes.Add($"{method}() marked `public override`");
                return text.Substring(0, m.Index) + m.Groups[1].Value + $"public override void {method}()" + text.Substring(m.Index + m.Length);
            }
            if (Regex.IsMatch(text, $@"\boverride\s+void\s+{method}\s*\(")) return text;

            var body = preferredBody ?? defaultBody;
            r.Notes.Add($"added `public override void {method}() {{ {body} }}`");
            return InsertMember(text, $"    public override void {method}()\n    {{\n        {body}\n    }}\n");
        }

        /// <summary>Legacy dialogs lived under the game canvas; the new one may be a root object.</summary>
        private static string GuardParentAccessInShow(string text, Result r)
        {
            var m = Regex.Match(text, @"\bvoid\s+Show\s*\(\s*\)\s*\{");
            if (!m.Success) return text;
            int open = m.Index + m.Length - 1;
            int close = MatchBrace(text, open);
            if (close < 0) return text;

            var body = text.Substring(open + 1, close - open - 1);
            var guarded = Regex.Replace(body, @"(?m)^([ \t]*)(?!if\b)([^\r\n]*\.parent\.[^\r\n]*;)",
                mm => mm.Groups[2].Value.Contains("!= null") ? mm.Value
                    : $"{mm.Groups[1].Value}if (transform.parent != null) {mm.Groups[2].Value}");
            if (guarded == body) return text;
            r.Notes.Add("guarded `transform.parent` access in Show() (the dialog may now be a root object)");
            return text.Substring(0, open + 1) + guarded + text.Substring(close);
        }

        private static string InsertMember(string text, string member)
        {
            int last = text.LastIndexOf('}');
            if (last < 0) return text + "\n" + member;
            // When the class sits in a namespace, the last brace closes the namespace; step back one.
            if (Regex.IsMatch(text, @"(?m)^\s*namespace\s+[\w.]+\s*(\{|$)") && !Regex.IsMatch(text, @"(?m)^\s*namespace\s+[\w.]+\s*;"))
            {
                int prev = text.LastIndexOf('}', last - 1);
                if (prev >= 0) last = prev;
            }
            return text.Substring(0, last).TrimEnd() + "\n\n" + member + text.Substring(last);
        }

        private static int MatchBrace(string text, int open)
        {
            int depth = 0;
            for (int i = open; i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}' && --depth == 0) return i;
            }
            return -1;
        }

        private static string DetectIndent(string text, int index)
        {
            int lineStart = text.LastIndexOf('\n', Math.Max(0, index - 1)) + 1;
            return new string(text.Skip(lineStart).TakeWhile(c => c == ' ' || c == '\t').ToArray());
        }

        /// <summary>Upgrades the file on disk (with backup). Returns a log line; throws when it cannot.</summary>
        public static string UpgradeFile(string path, string className)
        {
            var original = File.ReadAllText(path);
            var result = Upgrade(original, className);
            if (result.Problems.Count > 0)
                throw new InvalidOperationException(string.Join(" ", result.Problems));
            if (!result.Changed) return $"{path}: already a RateDialog.";

            RateMigrationBackup.Save(path);
            File.WriteAllText(path, result.Text);
            return $"{path}: {string.Join("; ", result.Notes)}.";
        }

        /// <summary>Methods the prefab's buttons call on the dialog component (from m_PersistentCalls).</summary>
        public static List<string> ButtonMethods(string prefabPath, string dialogScriptGuid)
        {
            var methods = new List<string>();
            if (!RateYamlAssets.TryReadText(prefabPath, out var text)) return methods;

            var docs = RateYamlAssets.ParseDocs(text);
            var dialogIds = new HashSet<string>(docs
                .Where(d => d.ClassId == 114 && d.Text.Contains(dialogScriptGuid))
                .Select(d => d.FileId.ToString()));

            foreach (Match m in Regex.Matches(text, @"m_Target: \{fileID: (-?\d+)\}[\s\S]*?m_MethodName: (\w+)"))
            {
                if (dialogIds.Contains(m.Groups[1].Value) && !methods.Contains(m.Groups[2].Value))
                    methods.Add(m.Groups[2].Value);
            }
            return methods;
        }
    }
}
