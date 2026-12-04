using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Wagenheimer.PackageHub.Editor;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>Turns a scan <see cref="RateLegacyScanner.Context"/> into the ordered list of checks.</summary>
    internal static class RateMigrationChecks
    {
        private const string Cfg = MigrationCategory.Config;

        public static void Build(MigrationReport report, RateLegacyScanner.Context ctx)
        {
            ConfigChecks(report, ctx);
            DialogChecks(report, ctx);
            SceneChecks(report, ctx);
            CodeChecks(report, ctx);
            RuntimeChecks(report, ctx);
            CleanupChecks(report, ctx);
            DependencyChecks(report);
        }

        private static MigrationIssue Issue(string id, string category, string title, MigrationState state, string detail = null) =>
            new() { Id = id, Category = category, Title = title, State = state, Detail = detail };

        // ── RateConfig ─────────────────────────────────────────────────────────

        private static void ConfigChecks(MigrationReport report, RateLegacyScanner.Context ctx)
        {
            var cfg = ctx.Config;
            var path = ctx.ConfigPath;

            if (cfg == null)
            {
                report.Add(Issue("cfg.exists", Cfg, "Create RateConfig in a Resources folder", MigrationState.AutoFix,
                        "No RateConfig asset exists. One is created in Resources/ (store IDs synced from GameConfig/PlayerSettings).")
                    ).Fix = () => RateMigrationFixes.EnsureConfigInResources(null);
            }
            else if (!path.EndsWith("/Resources/RateConfig.asset"))
            {
                var i = report.Add(Issue("cfg.resources", Cfg, "Move RateConfig into a Resources folder", MigrationState.AutoFix,
                    $"'{path}' cannot be found by Resources.Load(\"RateConfig\"), so AutoInitialize would never start."));
                i.AssetPath = path;
                i.Fix = () => RateMigrationFixes.EnsureConfigInResources(path);
            }
            else
            {
                report.Add(Issue("cfg.resources", Cfg, "RateConfig is in Resources", MigrationState.Done, path)).AssetPath = path;
            }
            foreach (var i in report.Issues) i.FixOrder = 10;

            // Legacy thresholds / ignored scenes still sitting on the old component.
            var legacySettings = ctx.LegacyComponents.FirstOrDefault(c => !c.FromNestedInstance);
            if (legacySettings != null)
            {
                var ignored = legacySettings.ListField("LevelsToIgnore");
                var shown = legacySettings.ListField("LevelsToShow");
                var i = report.Add(Issue("cfg.legacySettings", Cfg, "Carry the legacy thresholds over to RateConfig", MigrationState.AutoFix,
                    $"Read from the legacy component on '{legacySettings.GameObjectName}' in {legacySettings.AssetPath}."));
                i.WithFacts(
                    $"EventsToShow {Field(legacySettings, "EventsToShow")} → EventsPerPrompt",
                    $"StartsToShowFirstTime {Field(legacySettings, "StartsToShowFirstTime")} → StartsBeforeFirstPrompt",
                    $"StartsToShowSecondTimeTime {Field(legacySettings, "StartsToShowSecondTimeTime", "StartsToShowSubsequentTimes")} → StartsBeforeSubsequentPrompts",
                    ignored.Count > 0 ? $"LevelsToIgnore [{string.Join(", ", ignored)}] → BlacklistedScenes" : null,
                    shown.Count > 0 ? $"LevelsToShow [{string.Join(", ", shown)}] → AllowedScenes" : null);
                i.FixOrder = 12;
                i.Fix = () => RateMigrationFixes.ImportLegacySettings(legacySettings);
            }

            if (cfg == null && !report.HasLegacyEvidence) return;

            Toggle(report, "cfg.autoinit", ctx.CodeCallsInitialize
                    ? MigrationState.Info
                    : cfg != null && cfg.AutoInitialize ? MigrationState.Done : MigrationState.AutoFix,
                ctx.CodeCallsInitialize ? "Initialize() is called from code" : cfg != null && cfg.AutoInitialize ? "AutoInitialize is on" : "Turn on AutoInitialize",
                ctx.CodeCallsInitialize
                    ? "Your code calls RateControl.Initialize(); AutoInitialize is optional (a second Initialize is ignored)."
                    : "RateControl starts by itself after the first scene loads; no component in Main or bootstrap code needed.",
                c => c.AutoInitialize = true, "AutoInitialize = true");

            bool prefixOk = cfg != null && !string.IsNullOrEmpty(cfg.StorageKeyPrefix) && cfg.StorageKeyPrefix != "RateControl";
            Toggle(report, "cfg.prefix", prefixOk ? MigrationState.Done : MigrationState.AutoFix,
                prefixOk ? $"Unique PlayerPrefs prefix '{cfg.StorageKeyPrefix}'" : "Set a unique PlayerPrefs prefix",
                "Keys are namespaced per game so two games on one device never share state.",
                c => c.StorageKeyPrefix = RateMigrationFixes.SuggestedPrefix(), $"StorageKeyPrefix = {RateMigrationFixes.SuggestedPrefix()}");

            if (report.HasLegacyEvidence)
            {
                bool on = cfg != null && cfg.ImportLegacyPlayerPrefs;
                Toggle(report, "cfg.legacyPrefs", on ? MigrationState.Done : MigrationState.AutoFix,
                    on ? "Legacy player progress is imported" : "Import the legacy player progress",
                    "Players who already rated or tapped No Thanks keep that choice (legacy keys DontAsk, EventCount, StartCount, " +
                    "ShowCount, LastVersionRated are read once per device).",
                    c => c.ImportLegacyPlayerPrefs = true, "ImportLegacyPlayerPrefs = true");

                if (cfg != null && (cfg.BlacklistedScenes == null || cfg.BlacklistedScenes.Count == 0) && legacySettings == null)
                {
                    var suggested = EditorBuildSettings.scenes
                        .Select(s => Path.GetFileNameWithoutExtension(s.path))
                        .Where(n => Regex.IsMatch(n, "splash|preload|loading|intro|boot", RegexOptions.IgnoreCase))
                        .ToList();
                    if (suggested.Count > 0)
                    {
                        Toggle(report, "cfg.blacklist", MigrationState.AutoFix, "Never prompt on splash / loading scenes",
                            "The legacy component ignored splash and loading scenes; BlacklistedScenes is empty now.",
                            c => c.BlacklistedScenes = new List<string>(suggested),
                            $"BlacklistedScenes = [{string.Join(", ", suggested)}]")
                            .WithFacts($"Suggested from Build Settings: {string.Join(", ", suggested)}");
                    }
                }
            }

            if (cfg?.BlacklistedScenes != null && cfg.BlacklistedScenes.Count > 0)
            {
                var known = new HashSet<string>(EditorBuildSettings.scenes.Select(s => Path.GetFileNameWithoutExtension(s.path)));
                var unknown = cfg.BlacklistedScenes.Where(s => !known.Contains(s)).ToList();
                if (unknown.Count > 0)
                    report.Add(Issue("cfg.blacklistUnknown", Cfg, "Blacklisted scenes not in Build Settings", MigrationState.Info,
                        $"{string.Join(", ", unknown)}: harmless, but probably typos or removed scenes."));
            }
        }

        private static MigrationIssue Toggle(MigrationReport report, string id, MigrationState state, string title, string detail,
            System.Action<RateConfig> edit, string what)
        {
            var i = report.Add(Issue(id, Cfg, title, state, detail));
            i.FixOrder = 15;
            if (state == MigrationState.AutoFix) i.Fix = () => RateMigrationFixes.EditConfig(what, edit);
            return i;
        }

        private static string Field(RateYamlAssets.ComponentHit h, string key, string altKey = null) =>
            h.Fields.TryGetValue(key, out var v) ? v : altKey != null && h.Fields.TryGetValue(altKey, out v) ? v : "?";

        // ── Dialog ─────────────────────────────────────────────────────────────

        private static void DialogChecks(MigrationReport report, RateLegacyScanner.Context ctx)
        {
            const string cat = MigrationCategory.Dialog;

            if (ctx.DialogScriptPath != null)
            {
                var className = ctx.DialogClassName;
                var scriptPath = ctx.DialogScriptPath;
                if (ctx.DialogInheritsRateDialog)
                {
                    report.Add(Issue("dlg.script", cat, $"{className} inherits RateDialog", MigrationState.Done, scriptPath)).AssetPath = scriptPath;
                }
                else
                {
                    var preview = RateDialogScriptUpgrader.Upgrade(File.ReadAllText(scriptPath), className);
                    var i = report.Add(Issue("dlg.script", cat, $"Upgrade {className}.cs to a RateDialog",
                        preview.Problems.Count == 0 ? MigrationState.AutoFix : MigrationState.Manual,
                        "Edited in place: your sounds, tweens, localization and dialog system calls are kept."));
                    i.AssetPath = scriptPath;
                    i.FixOrder = 40;
                    i.Facts.AddRange(preview.Notes);
                    if (preview.Problems.Count == 0)
                    {
                        i.Fix = () => { RateMigrationRunner.MarkScriptsChanged(); return RateDialogScriptUpgrader.UpgradeFile(scriptPath, className); };
                    }
                    else
                    {
                        i.Facts.AddRange(preview.Problems);
                        i.AiInstruction =
                            $"Make `{className}` in `{scriptPath}` inherit `Wagenheimer.RateControl.RateDialog` (add `using Wagenheimer.RateControl;`). " +
                            "Implement `public override void Show()` and `public override void Hide()` using the game's own dialog system if it has one. " +
                            "In the Rate Now / Remind Later / No Thanks button handlers delete every `RateControl.instance.*` line and the explicit close call, " +
                            "and call `OnRateNow()`, `OnRemindLater()` or `OnNoThanks()` instead (RateControl saves the choice, opens the store and calls Hide()).";
                    }
                }
            }

            // Prefab wiring
            var cfg = ctx.Config;
            var prefabPath = ctx.DialogPrefabPath;
            bool broken = cfg != null && cfg.DialogPrefab == null && HasBrokenReference(cfg, "DialogPrefab");
            if (cfg != null && cfg.DialogPrefab != null)
            {
                report.Add(Issue("dlg.prefab", cat, "RateConfig.DialogPrefab is wired", MigrationState.Done,
                    AssetDatabase.GetAssetPath(cfg.DialogPrefab))).AssetPath = AssetDatabase.GetAssetPath(cfg.DialogPrefab);
            }
            else
            {
                var i = report.Add(Issue("dlg.prefab", cat,
                    prefabPath != null ? $"Assign {Path.GetFileName(prefabPath)} to RateConfig.DialogPrefab" : "Create a default dialog prefab",
                    MigrationState.AutoFix,
                    broken ? "The current reference is broken (Missing): it points at an object that is not a RateDialog component."
                           : prefabPath != null ? "The prefab exists but RateConfig does not point at it."
                                                : "No rate dialog prefab was found; the package's default one is generated."));
                i.AssetPath = prefabPath;
                i.FixOrder = 60;
                i.Fix = () => RateMigrationFixes.AssignDialogPrefab(prefabPath);
            }

            // Button wiring
            if (prefabPath != null && ctx.DialogScriptGuid != null && ctx.DialogScriptPath != null)
            {
                var methods = RateDialogScriptUpgrader.ButtonMethods(prefabPath, ctx.DialogScriptGuid);
                var script = File.ReadAllText(ctx.DialogScriptPath);
                var missing = methods.Where(m => !Regex.IsMatch(script, $@"\bvoid\s+{m}\s*\(") &&
                                                 m != "OnRateNow" && m != "OnRemindLater" && m != "OnNoThanks").ToList();
                bool reports = ctx.DialogInheritsRateDialog
                    ? new[] { "OnRateNow", "OnRemindLater", "OnNoThanks" }.All(c => script.Contains(c + "(") || methods.Contains(c))
                    : true; // re-checked after the upgrade above

                if (methods.Count == 0)
                {
                    report.Add(Issue("dlg.buttons", cat, "No button in the prefab calls the dialog", MigrationState.Manual,
                            $"'{prefabPath}' has no Button.onClick targeting {ctx.DialogClassName}."))
                        .AiInstruction = $"Open `{prefabPath}` and wire the Rate Now, Remind Later and No Thanks buttons' OnClick to the " +
                                         $"`{ctx.DialogClassName}` component methods (`RateNow`, `RemindLater`, `NoThanks`, or directly `OnRateNow`/`OnRemindLater`/`OnNoThanks`).";
                }
                else if (missing.Count > 0 || !reports)
                {
                    var i = report.Add(Issue("dlg.buttons", cat, "Dialog buttons do not report the player's choice", MigrationState.Manual,
                        missing.Count > 0 ? $"Buttons call methods that no longer exist: {string.Join(", ", missing)}."
                                          : "One of OnRateNow / OnRemindLater / OnNoThanks is never called."));
                    i.AssetPath = ctx.DialogScriptPath;
                    i.WithFacts($"Button methods in prefab: {string.Join(", ", methods)}");
                    i.AiInstruction = $"In `{ctx.DialogScriptPath}`, make sure the methods called by the buttons of `{prefabPath}` " +
                                      $"({string.Join(", ", methods)}) exist and that the rate / later / no-thanks handlers call " +
                                      "`OnRateNow()`, `OnRemindLater()` and `OnNoThanks()` respectively (no explicit close; RateControl calls Hide()).";
                }
                else
                {
                    report.Add(Issue("dlg.buttons", cat, "Dialog buttons are wired", MigrationState.Done, string.Join(", ", methods)));
                }
            }
        }

        private static bool HasBrokenReference(Object target, string property)
        {
            // Read the YAML: works on every Unity version (the instance-ID property was renamed in Unity 6).
            var path = AssetDatabase.GetAssetPath(target);
            if (!RateYamlAssets.TryReadText(path, out var text)) return false;
            var m = Regex.Match(text, $@"^  {property}: \{{fileID: (-?\d+)", RegexOptions.Multiline);
            return m.Success && m.Groups[1].Value != "0";
        }

        // ── Scenes & prefabs ───────────────────────────────────────────────────

        private static void SceneChecks(MigrationReport report, RateLegacyScanner.Context ctx)
        {
            const string cat = MigrationCategory.Scenes;

            AddRemovals(report, ctx.LegacyComponents, "scn.legacy", "legacy RateControl", 20,
                "The new RateControl creates itself; this old component (or its Missing Script) must go.");
            AddRemovals(report, ctx.BootstrapComponents, "scn.bootstrap", "RateControlBootstrap", 22,
                "Bootstrap components are obsolete with AutoInitialize.");

            var files = ctx.DialogComponentsOutsidePrefab.Select(h => h.AssetPath)
                .Concat(ctx.DialogPrefabInstances.Select(h => h.AssetPath)).Distinct().ToList();
            foreach (var file in files)
            {
                var path = file;
                var i = report.Add(Issue("scn.dialog:" + path, cat, $"Remove the {ctx.DialogClassName ?? "rate dialog"} copy from {Path.GetFileName(path)}",
                    MigrationState.AutoFix,
                    "RateControl instantiates the dialog from RateConfig.DialogPrefab; a copy here would never be used (or show twice)."));
                i.AssetPath = path;
                i.FixOrder = 30;
                i.Fix = () => RateMigrationFixes.RemoveDialogInstances(path, ctx.DialogScriptGuid, ctx.DialogPrefabGuid);
            }

            if (ctx.LegacyComponents.Count == 0 && ctx.BootstrapComponents.Count == 0 && files.Count == 0)
                report.Add(Issue("scn.clean", cat, "No legacy components or dialog copies in scenes/prefabs", MigrationState.Done,
                    "Checked every .unity and .prefab under Assets (including Main)."));
        }

        private static void AddRemovals(MigrationReport report, List<RateYamlAssets.ComponentHit> hits, string id, string label, int order, string detail)
        {
            foreach (var group in hits.Where(h => !h.FromNestedInstance).GroupBy(h => h.AssetPath))
            {
                var path = group.Key;
                var ids = group.Select(h => h.FileId).ToList();
                var i = report.Add(Issue($"{id}:{path}", MigrationCategory.Scenes,
                    $"Remove {ids.Count} {label} component(s) from {Path.GetFileName(path)}", MigrationState.AutoFix, detail));
                i.AssetPath = path;
                i.FixOrder = order;
                i.WithFacts(group.Select(h => $"on GameObject '{h.GameObjectName}'").ToArray());
                i.Fix = () => RateMigrationFixes.RemoveComponentsFromFile(path, ids, label);
            }
        }

        // ── Code ───────────────────────────────────────────────────────────────

        private static void CodeChecks(MigrationReport report, RateLegacyScanner.Context ctx)
        {
            const string cat = MigrationCategory.Code;
            foreach (var file in ctx.CodeHits)
            {
                var path = file.Path;
                if (file.AutoChanges > 0 || file.NeedsUsing)
                {
                    var parts = new List<string>();
                    if (file.AutoChanges > 0) parts.Add($"{file.AutoChanges} legacy call(s)");
                    if (file.NeedsUsing) parts.Add("missing `using Wagenheimer.RateControl;`");
                    var i = report.Add(Issue("code.auto:" + path, cat, $"Update {Path.GetFileName(path)}", MigrationState.AutoFix, string.Join(" + ", parts)));
                    i.AssetPath = path;
                    i.FixOrder = 50;
                    i.Fix = () => { RateMigrationRunner.MarkScriptsChanged(); return RateCodeRewriter.RewriteFile(path); };
                }

                foreach (var hit in file.Manual)
                {
                    var i = report.Add(Issue($"code.manual:{path}:{hit.Line}", cat, $"{Path.GetFileName(path)}:{hit.Line}", MigrationState.Manual, hit.Code));
                    i.AssetPath = path;
                    i.Line = hit.Line;
                    i.Snippet = hit.Snippet;
                    i.AiInstruction = hit.Instruction;
                }
            }

            if (ctx.CodeHits.Count == 0)
                report.Add(Issue("code.clean", cat, "Game code uses only the new API", MigrationState.Done, "Every .cs under Assets was checked."));
        }

        // ── Runtime integration ────────────────────────────────────────────────

        private static void RuntimeChecks(MigrationReport report, RateLegacyScanner.Context ctx)
        {
            const string cat = MigrationCategory.Runtime;
            var prefab = ctx.DialogPrefabPath != null ? AssetDatabase.LoadAssetAtPath<GameObject>(ctx.DialogPrefabPath) : null;
            bool prefabHasCanvas = prefab != null && prefab.GetComponent<Canvas>() != null;

            if (prefabHasCanvas || ctx.ProjectImplementsCanvasProvider)
            {
                report.Add(Issue("rt.canvas", cat, "Dialog has a canvas to live in", MigrationState.Done,
                    prefabHasCanvas ? "The prefab root has its own Canvas." : "An IRateCanvasProvider is implemented (auto-discovered at runtime)."));
            }
            else if (prefab != null)
            {
                var parent = ctx.LegacyParentExpression;
                var i = report.Add(Issue("rt.canvas", cat, "Tell RateControl which canvas hosts the dialog",
                    report.HasLegacyEvidence ? MigrationState.Manual : MigrationState.Info,
                    "The prefab has no Canvas. Without an IRateCanvasProvider it gets its own overlay canvas (scaler copied from the game's), " +
                    "outside the game's dialog stack."));
                i.WithFacts(parent != null ? $"The legacy code parented it to `{parent}`." : null);
                i.AiInstruction =
                    "Implement `Wagenheimer.RateControl.IRateCanvasProvider` on the game's persistent main manager MonoBehaviour " +
                    "(the one that owns the main UI canvas, e.g. `Main`/`GameManager`): `public Transform GetDialogParent() => " +
                    (parent != null ? $"{parent};" : "<main UI canvas>.transform;") +
                    "` RateControl auto-discovers it (RateConfig.AutoDiscoverServices) and instantiates the dialog under that transform. " +
                    "Do not call RateControl.Initialize().";
            }

            if (!ctx.ProjectImplementsVersionProvider && ctx.LegacyUsedCustomVersion)
            {
                report.Add(Issue("rt.version", cat, "Use the game's own version number", MigrationState.Manual,
                        "The legacy code compared a custom version (not Application.version) to re-ask after updates."))
                    .AiInstruction = "Implement `Wagenheimer.RateControl.IRateVersionProvider` on the same main manager: " +
                                     "`public string GetCurrentVersion() => <the version string the legacy code used, e.g. GameConfig version text>;`. " +
                                     "It is auto-discovered; this keeps 'ask again after an update' consistent with the legacy behaviour.";
            }

            if (!ctx.ProjectImplementsBlocker)
            {
                report.Add(Issue("rt.blocker", cat, "No IRateBlocker: the prompt may open over other dialogs or gameplay", MigrationState.Info,
                        "Optional. Implement IRateBlocker.CanShowRate() on your main manager (e.g. `=> !Dialogs.IsThereAnyVisible && !inGameplay`)."))
                    .AiInstruction = "Optionally implement `Wagenheimer.RateControl.IRateBlocker` on the main manager so the prompt waits for a calm moment: " +
                                     "`public bool CanShowRate() => <no modal dialog open && not mid-gameplay && platform supports rating>;`";
            }
        }

        // ── Legacy files ───────────────────────────────────────────────────────

        private static void CleanupChecks(MigrationReport report, RateLegacyScanner.Context ctx)
        {
            const string cat = MigrationCategory.Cleanup;
            bool codeStillNeedsLegacy = ctx.CodeHits.Any(f => f.Manual.Any(h => h.Code.Contains("RateControl.instance")));

            foreach (var path in ctx.LegacyScriptPaths)
            {
                var p = path;
                var i = report.Add(Issue("cln.legacy:" + p, cat, $"Delete legacy {Path.GetFileName(p)}",
                    codeStillNeedsLegacy ? MigrationState.Manual : MigrationState.AutoFix,
                    codeStillNeedsLegacy ? "Waits for the manual code call sites above (deleting it now would break compilation)."
                                         : "Replaced by the com.wagenheimer.ratecontrol package. A backup is kept."));
                i.AssetPath = p;
                i.FixOrder = 80;
                if (codeStillNeedsLegacy)
                    i.AiInstruction = $"After fixing every `RateControl.instance` call site listed above, delete `{p}` (and its .meta).";
                else
                    i.Fix = () => RateMigrationFixes.DeleteAsset(p, "legacy RateControl");
            }

            foreach (var path in ctx.BootstrapPaths)
            {
                var p = path;
                var text = File.ReadAllText(p);
                bool hasServices = Regex.IsMatch(text, @"IRate(Blocker|CanvasProvider|VersionProvider)");
                var i = report.Add(Issue("cln.bootstrap:" + p, cat, $"Delete {Path.GetFileName(p)}",
                    hasServices ? MigrationState.Manual : MigrationState.AutoFix,
                    hasServices ? "It implements IRate* services; move them to your main manager first." : "AutoInitialize replaces it."));
                i.AssetPath = p;
                i.FixOrder = 82;
                if (hasServices)
                    i.AiInstruction = $"Move the IRateBlocker / IRateCanvasProvider / IRateVersionProvider implementations from `{p}` to the game's " +
                                      "persistent main manager MonoBehaviour (auto-discovered at runtime), remove its `RateControl.Initialize(...)` call, " +
                                      "enable RateConfig.AutoInitialize, then delete the file and its component from scenes/prefabs.";
                else
                    i.Fix = () => RateMigrationFixes.DeleteAsset(p, "RateControlBootstrap");
            }

            if (ctx.LegacyScriptPaths.Count == 0 && ctx.BootstrapPaths.Count == 0)
                report.Add(Issue("cln.clean", cat, "No legacy RateControl scripts left", MigrationState.Done));
        }

        private static void DependencyChecks(MigrationReport report)
        {
            try
            {
                var diag = GoogleDependencyManager.Detect();
                if (diag.NeedsMigration)
                {
                    var i = report.Add(Issue("dep.google", MigrationCategory.Deps, "Move Google Play / EDM4U packages to the recommended Git setup",
                        MigrationState.AutoFix, "Removes the scoped-registry warnings (managed by Package Hub)."));
                    i.FixOrder = 90;
                    i.Fix = () => { GoogleDependencyManager.MigrateToRecommended(true); return "Google dependencies migrated to the recommended setup."; };
                }
            }
            catch (System.Exception ex)
            {
                report.Add(Issue("dep.google", MigrationCategory.Deps, "Could not check Google dependencies", MigrationState.Info, ex.Message));
            }
        }
    }
}
