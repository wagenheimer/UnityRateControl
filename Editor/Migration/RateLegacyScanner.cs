using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>
    /// Scans the project for every trace of the legacy in-house RateControl and for every piece the
    /// modern package needs, producing one <see cref="MigrationIssue"/> per check (passed checks included,
    /// so the assistant shows what was verified, not only what is wrong).
    /// </summary>
    internal static class RateLegacyScanner
    {
        /// <summary>GUID of the Green Sauce Games legacy <c>RateControl.cs</c> shared by every old game.</summary>
        public const string KnownLegacyRateControlGuid = "ec7f92651e6cdf94db56da858f2a4da2";

        internal sealed class Context
        {
            public readonly List<string> LegacyScriptPaths = new();
            public readonly HashSet<string> LegacyGuids = new() { KnownLegacyRateControlGuid };
            public readonly List<string> BootstrapPaths = new();
            public readonly HashSet<string> BootstrapGuids = new();
            public string LegacyParentExpression;
            public bool LegacyUsedCustomVersion;

            public string DialogScriptPath;
            public string DialogScriptGuid;
            public string DialogClassName;
            public bool DialogInheritsRateDialog;

            public string DialogPrefabPath;
            public string DialogPrefabGuid;

            public RateConfig Config;
            public string ConfigPath;

            public List<RateYamlAssets.ComponentHit> LegacyComponents = new();
            public List<RateYamlAssets.ComponentHit> BootstrapComponents = new();
            public List<RateYamlAssets.ComponentHit> DialogComponentsOutsidePrefab = new();
            public List<RateYamlAssets.PrefabInstanceHit> DialogPrefabInstances = new();

            public List<RateCodeRewriter.FileHits> CodeHits = new();
            public bool CodeCallsInitialize;
            public bool ProjectImplementsCanvasProvider;
            public bool ProjectImplementsVersionProvider;
            public bool ProjectImplementsBlocker;
        }

        private static MigrationReport _cached;
        private static Context _cachedContext;

        /// <summary>Invalidated by <see cref="InvalidateOnAssetChange"/> whenever assets change.</summary>
        public static MigrationReport GetReport(bool forceRescan = false)
        {
            if (forceRescan || _cached == null) _cached = Scan(out _cachedContext);
            return _cached;
        }

        public static void Invalidate() => _cached = null;

        private sealed class InvalidateOnAssetChange : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
            {
                if (imported.Length + deleted.Length + moved.Length > 0) Invalidate();
            }
        }

        public static MigrationReport Scan(out Context ctx)
        {
            ctx = new Context();
            var report = new MigrationReport();

            ScanScripts(ctx);
            ScanConfig(ctx);
            ScanDialogPrefab(ctx);
            ScanSerializedAssets(ctx);
            ctx.CodeHits = RateCodeRewriter.ScanProject(ctx);
            ScanProjectServices(ctx);

            report.HasLegacyEvidence =
                ctx.LegacyScriptPaths.Count > 0 || ctx.LegacyComponents.Count > 0 || ctx.BootstrapPaths.Count > 0 ||
                (ctx.DialogScriptPath != null) || AssetDatabase.IsValidFolder("Assets/_GreenSauceGames/Rate") ||
                ctx.CodeHits.Any(h => h.HasLegacyApi);

            RateMigrationChecks.Build(report, ctx);
            report.ScannedAt = DateTime.Now;
            return report;
        }

        // ── Scripts ────────────────────────────────────────────────────────────

        private static void ScanScripts(Context ctx)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;

                var fileName = Path.GetFileNameWithoutExtension(path);
                string text;
                try { text = File.ReadAllText(path); } catch { continue; }

                if (fileName.Equals("RateControl", StringComparison.OrdinalIgnoreCase) && IsLegacyRateControl(text))
                {
                    ctx.LegacyScriptPaths.Add(path);
                    ctx.LegacyGuids.Add(guid);

                    var parent = Regex.Match(text, @"Instantiate\(\s*Resources\.Load\(\s*""[^""]+""\s*\)\s*,\s*([^)]+?)\s*\)");
                    if (parent.Success) ctx.LegacyParentExpression = parent.Groups[1].Value.Trim();
                    if (Regex.IsMatch(text, @"LastVersionRated\s*!=\s*(?!Application\.version)")) ctx.LegacyUsedCustomVersion = true;
                }
                else if (fileName.Equals("RateControlBootstrap", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.BootstrapPaths.Add(path);
                    ctx.BootstrapGuids.Add(guid);
                }
                else if (fileName.Equals("formRate", StringComparison.OrdinalIgnoreCase) ||
                         (ctx.DialogScriptPath == null && IsLegacyDialogScript(text)))
                {
                    ctx.DialogScriptPath = path;
                    ctx.DialogScriptGuid = guid;
                    ctx.DialogClassName = Regex.Match(text, @"class\s+(\w+)").Groups[1].Value;
                    ctx.DialogInheritsRateDialog = Regex.IsMatch(text, @"class\s+\w+\s*:\s*(Wagenheimer\.RateControl\.)?RateDialog\b");
                    if (Regex.IsMatch(text, @"LastVersionRated\s*=\s*(?!Application\.version)")) ctx.LegacyUsedCustomVersion = true;
                }
            }
        }

        private static bool IsLegacyRateControl(string text) =>
            !text.Contains("namespace Wagenheimer.RateControl") &&
            (Regex.IsMatch(text, @"class\s+RateControl\s*:\s*MonoBehaviour") || text.Contains("kUniRate") ||
             Regex.IsMatch(text, @"static\s+RateControl\s+instance"));

        private static bool IsLegacyDialogScript(string text) =>
            Regex.IsMatch(text, @"class\s+\w+\s*:\s*MonoBehaviour") &&
            text.Contains("RateControl.instance") &&
            Regex.IsMatch(text, @"void\s+(RateNow|NoThanks|RemindLater)\s*\(");

        // ── Config & prefab ────────────────────────────────────────────────────

        private static void ScanConfig(Context ctx)
        {
            var guids = AssetDatabase.FindAssets("t:RateConfig");
            var paths = guids.Select(AssetDatabase.GUIDToAssetPath).Where(p => p.StartsWith("Assets/")).ToList();
            ctx.ConfigPath = paths.FirstOrDefault(p => p.EndsWith("/Resources/RateConfig.asset")) ?? paths.FirstOrDefault();
            if (ctx.ConfigPath != null) ctx.Config = AssetDatabase.LoadAssetAtPath<RateConfig>(ctx.ConfigPath);
        }

        private static void ScanDialogPrefab(Context ctx)
        {
            // 1. The prefab RateConfig points at, when valid.
            if (ctx.Config != null && ctx.Config.DialogPrefab != null)
            {
                ctx.DialogPrefabPath = AssetDatabase.GetAssetPath(ctx.Config.DialogPrefab);
            }

            // 2. A prefab whose root carries the dialog script.
            if (ctx.DialogPrefabPath == null && ctx.DialogScriptGuid != null)
            {
                foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
                {
                    var p = AssetDatabase.GUIDToAssetPath(g);
                    if (!RateYamlAssets.TryReadText(p, out var text) || !text.Contains(ctx.DialogScriptGuid)) continue;
                    var root = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                    if (root == null) continue;
                    if (ctx.DialogPrefabPath == null || Path.GetFileNameWithoutExtension(p).Equals(ctx.DialogClassName, StringComparison.OrdinalIgnoreCase))
                        ctx.DialogPrefabPath = p;
                }
            }

            // 3. Name convention.
            if (ctx.DialogPrefabPath == null)
            {
                ctx.DialogPrefabPath = AssetDatabase.FindAssets("formRate t:Prefab", new[] { "Assets" })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).Equals("formRate", StringComparison.OrdinalIgnoreCase));
            }

            if (ctx.DialogPrefabPath != null) ctx.DialogPrefabGuid = AssetDatabase.AssetPathToGUID(ctx.DialogPrefabPath);
        }

        private static void ScanSerializedAssets(Context ctx)
        {
            var scriptGuids = new HashSet<string>(ctx.LegacyGuids);
            scriptGuids.UnionWith(ctx.BootstrapGuids);
            if (ctx.DialogScriptGuid != null) scriptGuids.Add(ctx.DialogScriptGuid);
            var prefabGuids = ctx.DialogPrefabGuid != null ? new[] { ctx.DialogPrefabGuid } : null;

            var hits = RateYamlAssets.FindComponents(scriptGuids, out var instances, prefabGuids);
            ctx.LegacyComponents = hits.Where(h => ctx.LegacyGuids.Contains(h.ScriptGuid)).ToList();
            ctx.BootstrapComponents = hits.Where(h => ctx.BootstrapGuids.Contains(h.ScriptGuid)).ToList();
            ctx.DialogComponentsOutsidePrefab = hits
                .Where(h => h.ScriptGuid == ctx.DialogScriptGuid && h.AssetPath != ctx.DialogPrefabPath && !h.FromNestedInstance)
                .ToList();
            ctx.DialogPrefabInstances = instances.Where(i => i.AssetPath != ctx.DialogPrefabPath).ToList();
        }

        private static void ScanProjectServices(Context ctx)
        {
            foreach (var file in RateCodeRewriter.EnumerateProjectScripts(ctx))
            {
                string text;
                try { text = File.ReadAllText(file); } catch { continue; }
                if (text.Contains("RateControl.Initialize(")) ctx.CodeCallsInitialize = true;
                if (Regex.IsMatch(text, @"[:,]\s*(Wagenheimer\.RateControl\.)?IRateCanvasProvider\b")) ctx.ProjectImplementsCanvasProvider = true;
                if (Regex.IsMatch(text, @"[:,]\s*(Wagenheimer\.RateControl\.)?IRateVersionProvider\b")) ctx.ProjectImplementsVersionProvider = true;
                if (Regex.IsMatch(text, @"[:,]\s*(Wagenheimer\.RateControl\.)?IRateBlocker\b")) ctx.ProjectImplementsBlocker = true;
            }
        }
    }
}
