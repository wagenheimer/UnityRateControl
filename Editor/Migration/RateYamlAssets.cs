using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>
    /// Text-level reader/editor for Unity's force-text YAML (scenes and prefabs). Lets the migrator find
    /// and remove legacy components even when their script no longer compiles or was already deleted,
    /// without opening every scene in the Editor.
    /// </summary>
    internal static class RateYamlAssets
    {
        private static readonly Regex DocHeader   = new(@"^--- !u!(\d+) &(-?\d+)( stripped)?\s*$", RegexOptions.Multiline);
        private static readonly Regex ScriptRef   = new(@"m_Script: \{fileID: 11500000, guid: ([0-9a-f]{32}), type: 3\}");
        private static readonly Regex SourcePrefab = new(@"m_SourcePrefab: \{fileID: 100100000, guid: ([0-9a-f]{32}), type: 3\}");
        private static readonly Regex OwnerGo     = new(@"m_GameObject: \{fileID: (-?\d+)\}");
        private static readonly Regex InstanceRef = new(@"m_PrefabInstance: \{fileID: (-?\d+)\}");

        internal sealed class YamlDoc
        {
            public int ClassId;
            public long FileId;
            public bool Stripped;
            public int Start;
            public int Length;
            public string Text;
        }

        internal sealed class ComponentHit
        {
            public string AssetPath;
            public long FileId;
            public long GameObjectId;
            public string ScriptGuid;
            public string GameObjectName;
            public bool FromNestedInstance;
            public Dictionary<string, string> Fields = new();
            public List<string> ListField(string name) =>
                Fields.TryGetValue(name, out var v) ? v.Split('\n').Where(s => s.Length > 0).ToList() : new List<string>();
        }

        internal sealed class PrefabInstanceHit
        {
            public string AssetPath;
            public long FileId;
            public string SourceGuid;
        }

        public static IEnumerable<string> EnumerateSerializedAssets()
        {
            if (!Directory.Exists("Assets")) yield break;
            foreach (var ext in new[] { "*.prefab", "*.unity" })
            {
                foreach (var file in Directory.EnumerateFiles("Assets", ext, SearchOption.AllDirectories))
                    yield return file.Replace('\\', '/');
            }
        }

        public static bool TryReadText(string path, out string text)
        {
            text = null;
            try
            {
                text = File.ReadAllText(path);
                return text.StartsWith("%YAML", StringComparison.Ordinal);
            }
            catch
            {
                return false;
            }
        }

        public static List<YamlDoc> ParseDocs(string text)
        {
            var docs = new List<YamlDoc>();
            var matches = DocHeader.Matches(text);
            for (int i = 0; i < matches.Count; i++)
            {
                var m = matches[i];
                int end = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
                docs.Add(new YamlDoc
                {
                    ClassId  = int.Parse(m.Groups[1].Value),
                    FileId   = long.Parse(m.Groups[2].Value),
                    Stripped = m.Groups[3].Success,
                    Start    = m.Index,
                    Length   = end - m.Index,
                    Text     = text.Substring(m.Index, end - m.Index)
                });
            }
            return docs;
        }

        /// <summary>Finds MonoBehaviours whose script GUID is in <paramref name="guids"/> across all scenes/prefabs.</summary>
        public static List<ComponentHit> FindComponents(ICollection<string> guids, out List<PrefabInstanceHit> instances, ICollection<string> prefabGuids = null)
        {
            var hits = new List<ComponentHit>();
            instances = new List<PrefabInstanceHit>();
            if ((guids == null || guids.Count == 0) && (prefabGuids == null || prefabGuids.Count == 0)) return hits;

            foreach (var path in EnumerateSerializedAssets())
            {
                if (!TryReadText(path, out var text)) continue;
                bool any = (guids != null && guids.Any(g => text.Contains(g))) ||
                           (prefabGuids != null && prefabGuids.Any(g => text.Contains(g)));
                if (!any) continue;

                var docs = ParseDocs(text);
                var goNames = docs.Where(d => d.ClassId == 1)
                                  .ToDictionary(d => d.FileId, d => Regex.Match(d.Text, @"m_Name: (.*)").Groups[1].Value.Trim());

                foreach (var doc in docs)
                {
                    if (doc.ClassId == 114 && !doc.Stripped && guids != null)
                    {
                        var sm = ScriptRef.Match(doc.Text);
                        if (!sm.Success || !guids.Contains(sm.Groups[1].Value)) continue;

                        var go = OwnerGo.Match(doc.Text);
                        var inst = InstanceRef.Match(doc.Text);
                        long goId = go.Success ? long.Parse(go.Groups[1].Value) : 0;
                        hits.Add(new ComponentHit
                        {
                            AssetPath = path,
                            FileId = doc.FileId,
                            GameObjectId = goId,
                            ScriptGuid = sm.Groups[1].Value,
                            GameObjectName = goNames.TryGetValue(goId, out var n) ? n : "?",
                            FromNestedInstance = inst.Success && inst.Groups[1].Value != "0",
                            Fields = ParseFields(doc.Text)
                        });
                    }
                    else if (doc.ClassId == 1001 && prefabGuids != null)
                    {
                        var sp = SourcePrefab.Match(doc.Text);
                        if (sp.Success && prefabGuids.Contains(sp.Groups[1].Value))
                            instances.Add(new PrefabInstanceHit { AssetPath = path, FileId = doc.FileId, SourceGuid = sp.Groups[1].Value });
                    }
                }
            }
            return hits;
        }

        /// <summary>Top-level scalar fields and simple string lists of one MonoBehaviour document.</summary>
        internal static Dictionary<string, string> ParseFields(string docText)
        {
            // Legacy versions serialized both PascalCase (LevelsToIgnore) and camelCase (levelsToIgnore) fields.
            var result = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
            var lines = docText.Split('\n');
            string listKey = null;
            var list = new StringBuilder();

            foreach (var raw in lines)
            {
                var line = raw.TrimEnd('\r');
                if (listKey != null)
                {
                    if (line.StartsWith("  - "))
                    {
                        list.Append(line.Substring(4).Trim()).Append('\n');
                        continue;
                    }
                    result[listKey] = list.ToString();
                    listKey = null;
                    list.Clear();
                }

                var m = Regex.Match(line, @"^  ([A-Za-z_][A-Za-z0-9_]*):\s?(.*)$");
                if (!m.Success) continue;
                var key = m.Groups[1].Value;
                var val = m.Groups[2].Value.Trim();
                if (val.Length == 0) { listKey = key; continue; }
                result[key] = val == "[]" ? "" : val;
            }
            if (listKey != null) result[listKey] = list.ToString();
            return result;
        }

        /// <summary>
        /// Removes the given MonoBehaviour documents and their <c>- component:</c> entries from one file.
        /// Components added as prefab-instance overrides are skipped (returned in <paramref name="skipped"/>).
        /// </summary>
        public static int RemoveComponents(string path, ICollection<long> componentIds, out List<long> skipped)
        {
            skipped = new List<long>();
            if (!TryReadText(path, out var text)) return 0;

            var docs = ParseDocs(text);
            var toRemove = new HashSet<long>();
            foreach (var id in componentIds)
            {
                if (text.Contains($"addedObject: {{fileID: {id}}}")) { skipped.Add(id); continue; }
                toRemove.Add(id);
            }
            if (toRemove.Count == 0) return 0;

            var sb = new StringBuilder(text.Length);
            int cursor = 0;
            int removed = 0;
            foreach (var doc in docs)
            {
                if (doc.ClassId == 114 && toRemove.Contains(doc.FileId))
                {
                    sb.Append(text, cursor, doc.Start - cursor);
                    cursor = doc.Start + doc.Length;
                    removed++;
                }
            }
            sb.Append(text, cursor, text.Length - cursor);

            var result = sb.ToString();
            foreach (var id in toRemove)
            {
                result = Regex.Replace(result, $@"^  - component: \{{fileID: {id}\}}\r?\n", "", RegexOptions.Multiline);
            }

            if (removed > 0) File.WriteAllText(path, result);
            return removed;
        }
    }
}
