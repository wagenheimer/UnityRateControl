using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>The automatic fixes. Every method returns a log line and throws when it cannot finish.</summary>
    internal static class RateMigrationFixes
    {
        /// <summary>Returned (as a prefix) by fixes that need a script recompile before they can finish.</summary>
        public const string DeferMarker = "[after recompile] ";

        // ── RateConfig ─────────────────────────────────────────────────────────

        public static RateConfig LoadOrFindConfig()
        {
            var cfg = Resources.Load<RateConfig>("RateConfig");
            if (cfg != null) return cfg;
            var guid = AssetDatabase.FindAssets("t:RateConfig", new[] { "Assets" }).FirstOrDefault();
            return guid != null ? AssetDatabase.LoadAssetAtPath<RateConfig>(AssetDatabase.GUIDToAssetPath(guid)) : null;
        }

        public static string EnsureConfigInResources(string existingPath)
        {
            if (!string.IsNullOrEmpty(existingPath) && File.Exists(existingPath))
            {
                if (existingPath.EndsWith("/Resources/RateConfig.asset")) return $"RateConfig already at '{existingPath}'.";

                var dir = Path.GetDirectoryName(existingPath)!.Replace('\\', '/');
                var resources = EnsureFolder(dir, "Resources");
                var target = $"{resources}/RateConfig.asset";
                var err = AssetDatabase.MoveAsset(existingPath, target);
                if (!string.IsNullOrEmpty(err)) throw new InvalidOperationException($"Could not move RateConfig: {err}");
                return $"Moved RateConfig '{existingPath}' → '{target}'.";
            }

            var folder = AssetDatabase.IsValidFolder("Assets/_Game") ? EnsureFolder("Assets/_Game", "Resources") : EnsureFolder("Assets", "Resources");
            var path = $"{folder}/RateConfig.asset";
            var created = ScriptableObject.CreateInstance<RateConfig>();
            created.StorageKeyPrefix = SuggestedPrefix();
            created.AutoInitialize = true;
            AssetDatabase.CreateAsset(created, path);
            AssetDatabase.SaveAssets();
            RateBuildPreprocessor.SyncConfig(created, EditorUserBuildSettings.activeBuildTarget);
            return $"Created RateConfig at '{path}' (store IDs synced from GameConfig / PlayerSettings).";
        }

        public static string EditConfig(string what, Action<RateConfig> edit)
        {
            var cfg = LoadOrFindConfig() ?? throw new InvalidOperationException("No RateConfig asset exists yet.");
            Undo.RecordObject(cfg, "RateControl migration");
            edit(cfg);
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssetIfDirty(cfg);
            return $"RateConfig: {what}.";
        }

        public static string SuggestedPrefix()
        {
            var clean = Regex.Replace(Application.productName ?? "", @"[^a-zA-Z0-9]", "");
            return string.IsNullOrEmpty(clean) ? "MyGame.Rate" : $"{clean}.Rate";
        }

        public static string AssignDialogPrefab(string prefabPath)
        {
            var cfg = LoadOrFindConfig() ?? throw new InvalidOperationException("No RateConfig asset exists yet.");

            RateDialog dialog = null;
            if (!string.IsNullOrEmpty(prefabPath))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (go == null) throw new InvalidOperationException($"Prefab '{prefabPath}' could not be loaded.");
                dialog = go.GetComponent<RateDialog>();
                if (dialog == null)
                {
                    if (EditorApplication.isCompiling || RateMigrationRunner.ScriptsChangedThisPass)
                        return DeferMarker + $"'{prefabPath}' will be assigned once the upgraded dialog script compiles.";
                    throw new InvalidOperationException(
                        $"'{prefabPath}' has no component inheriting RateDialog on its root. Upgrade its script first.");
                }
            }
            else
            {
                var folder = AssetDatabase.IsValidFolder("Assets/_Game") ? EnsureFolder("Assets/_Game", "Resources") : EnsureFolder("Assets", "Resources");
                prefabPath = AssetDatabase.GenerateUniqueAssetPath($"{folder}/RateDialog.prefab");
                dialog = RateEditorMenuItems.CreateDefaultPrefabAt(prefabPath)
                         ?? throw new InvalidOperationException("Could not create the default dialog prefab.");
            }

            Undo.RecordObject(cfg, "Assign RateDialog prefab");
            cfg.DialogPrefab = dialog;
            var resIdx = prefabPath.LastIndexOf("/Resources/", StringComparison.Ordinal);
            if (resIdx >= 0)
                cfg.DialogResourcePath = Path.ChangeExtension(prefabPath.Substring(resIdx + "/Resources/".Length), null);
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssetIfDirty(cfg);
            return $"RateConfig.DialogPrefab → '{prefabPath}' ({dialog.GetType().Name}).";
        }

        /// <summary>Copies thresholds and ignored scenes from a legacy RateControl component.</summary>
        public static string ImportLegacySettings(RateYamlAssets.ComponentHit legacy)
        {
            return EditConfig($"imported legacy settings from '{legacy.AssetPath}'", cfg =>
            {
                if (TryInt(legacy, "EventsToShow", out var events)) cfg.EventsPerPrompt = Math.Max(1, events);
                if (TryInt(legacy, "StartsToShowFirstTime", out var first)) cfg.StartsBeforeFirstPrompt = first;
                if (TryInt(legacy, "StartsToShowSecondTimeTime", out var next) ||
                    TryInt(legacy, "StartsToShowSubsequentTimes", out next)) cfg.StartsBeforeSubsequentPrompts = next;

                bool useIgnore = !legacy.Fields.TryGetValue("UseIgnoreLevelsList", out var u) || u != "0";
                if (useIgnore)
                {
                    cfg.BlacklistedScenes ??= new List<string>();
                    foreach (var scene in legacy.ListField("LevelsToIgnore"))
                        if (!cfg.BlacklistedScenes.Contains(scene)) cfg.BlacklistedScenes.Add(scene);
                }

                // Legacy "levels to show" whitelist: without it the prompt could appear on the main menu.
                cfg.AllowedScenes ??= new List<string>();
                foreach (var scene in legacy.ListField("LevelsToShow"))
                    if (!cfg.AllowedScenes.Contains(scene)) cfg.AllowedScenes.Add(scene);
            });
        }

        private static bool TryInt(RateYamlAssets.ComponentHit hit, string key, out int value)
        {
            value = 0;
            return hit.Fields.TryGetValue(key, out var raw) && int.TryParse(raw, out value);
        }

        // ── Scenes & prefabs ───────────────────────────────────────────────────

        /// <summary>Removes MonoBehaviours (by file ID) from one scene/prefab via YAML, safely for open scenes.</summary>
        public static string RemoveComponentsFromFile(string path, ICollection<long> ids, string label)
        {
            int removed = 0;
            List<long> skipped = null;
            WithSceneClosed(path, () =>
            {
                RateMigrationBackup.Save(path);
                removed = RateYamlAssets.RemoveComponents(path, ids, out skipped);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            });

            if (skipped != null && skipped.Count > 0)
                throw new InvalidOperationException(
                    $"{skipped.Count} {label} component(s) in '{path}' are prefab-instance overrides; open the asset and remove them by hand " +
                    "(right-click the component → Remove Component, or Prefab Overrides → Revert).");
            return $"Removed {removed} {label} component(s) from '{path}'.";
        }

        /// <summary>Deletes scene/prefab copies of the rate dialog: RateControl now instantiates it from RateConfig.</summary>
        public static string RemoveDialogInstances(string path, string scriptGuid, string prefabGuid)
        {
            int removed = 0;
            if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                RateMigrationBackup.Save(path);
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    removed = DestroyDialogObjects(root.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject), root, scriptGuid, prefabGuid);
                    if (removed > 0) PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            else
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    throw new InvalidOperationException("Cancelled: open scenes have unsaved changes.");

                RateMigrationBackup.Save(path);
                var scene = EditorSceneManager.GetSceneByPath(path);
                bool wasLoaded = scene.IsValid() && scene.isLoaded;
                if (!wasLoaded) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);

                var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Select(t => t.gameObject);
                removed = DestroyDialogObjects(all, null, scriptGuid, prefabGuid);
                if (removed > 0) EditorSceneManager.SaveScene(scene);
                if (!wasLoaded) EditorSceneManager.CloseScene(scene, true);
            }

            if (removed == 0)
                throw new InvalidOperationException($"Found a dialog reference in '{path}' but could not locate the GameObject (missing script?). Remove it by hand.");
            return $"Removed {removed} rate dialog instance(s) from '{path}'.";
        }

        private static int DestroyDialogObjects(IEnumerable<GameObject> candidates, GameObject root, string scriptGuid, string prefabGuid)
        {
            var targets = new List<GameObject>();
            foreach (var go in candidates.ToList())
            {
                if (go == null || go == root) continue;

                bool isPrefabCopy = prefabGuid != null && PrefabUtility.IsOutermostPrefabInstanceRoot(go) &&
                                    AssetDatabase.AssetPathToGUID(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go)) == prefabGuid;
                bool hasScript = scriptGuid != null && go.GetComponents<MonoBehaviour>().Any(mb =>
                {
                    if (mb == null) return false;
                    var script = MonoScript.FromMonoBehaviour(mb);
                    return script != null && AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script)) == scriptGuid;
                });

                if (isPrefabCopy || hasScript) targets.Add(go);
            }

            // Drop children of objects already scheduled, then destroy.
            var roots = targets.Where(t => !targets.Any(o => o != t && t.transform.IsChildOf(o.transform))).ToList();
            foreach (var go in roots)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(go) && !PrefabUtility.IsOutermostPrefabInstanceRoot(go))
                    continue; // lives inside another nested prefab; it is fixed in that prefab's own file
                Object.DestroyImmediate(go, true);
            }
            return roots.Count;
        }

        public static string DeleteAsset(string path, string label)
        {
            if (!File.Exists(path)) return $"'{path}' already gone.";
            RateMigrationBackup.Save(path);
            if (!AssetDatabase.DeleteAsset(path)) throw new InvalidOperationException($"Could not delete '{path}'.");
            RateMigrationRunner.MarkScriptsChanged();
            return $"Deleted {label} '{path}'.";
        }

        // ── Helpers ────────────────────────────────────────────────────────────

        public static string EnsureFolder(string parent, string name)
        {
            var path = $"{parent}/{name}";
            if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, name);
            return path;
        }

        /// <summary>Runs a text edit on a scene file without fighting the copy Unity holds in memory.</summary>
        private static void WithSceneClosed(string path, Action edit)
        {
            if (!path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)) { edit(); return; }

            var scene = EditorSceneManager.GetSceneByPath(path);
            if (!scene.IsValid() || !scene.isLoaded) { edit(); return; }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new InvalidOperationException("Cancelled: open scenes have unsaved changes.");

            var setup = EditorSceneManager.GetSceneManagerSetup();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try { edit(); }
            finally
            {
                if (setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
        }
    }
}
