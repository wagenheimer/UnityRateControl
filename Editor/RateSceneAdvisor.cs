using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;

namespace Wagenheimer.RateControl.Editor
{
    /// <summary>
    /// Looks at the scenes in Build Settings and says, for a <see cref="RateConfig"/>, where the rate prompt can appear,
    /// and which scenes should be ignored (menus, loading, gameplay) or allowed (the hub the player returns to).
    /// The verdict uses <see cref="RateConfig.IsSceneAllowed(string, out string)"/>, the same check the runtime runs.
    /// </summary>
    internal static class RateSceneAdvisor
    {
        internal enum SceneRole { Neutral, NeverPrompt, Gameplay, Hub }

        internal sealed class SceneInfo
        {
            public string Name;
            public string Path;
            public bool EnabledInBuild;
            public bool Allowed;
            public string Reason;
            public SceneRole Role;
            public string RoleWhy;
        }

        // Scenes where an interruption is never wanted.
        private static readonly Regex NeverPrompt = new Regex(
            @"splash|preload|loading|loader|boot|init|intro|logo|publisher|main ?menu|^menu|title|credits|cutscene|" +
            @"tutorial|editor|test|debug|sandbox|musicsfx|audio|empty|options|settings|pause|ending|outro|promo|ads?$|store|iap",
            RegexOptions.IgnoreCase);

        // Gameplay: queue there (LogEvent), show later in the hub, never mid-level.
        private static readonly Regex Gameplay = new Regex(
            @"level|game(play)?|play|battle|match|stage|puzzle|board|arena|fight|race|round|minigame|hidden|" +
            @"jigsaw|hoscene|^ho[0-9_]|mahjong|solitaire|cards?|quest|mission|scene ?[0-9]+$",
            RegexOptions.IgnoreCase);

        // Where the player lands after finishing a level: the natural place to ask for a rating.
        private static readonly Regex Hub = new Regex(
            @"hub|map|school|lobby|world|home|village|town|camp|base|select|overworld|garden|shop|house|room",
            RegexOptions.IgnoreCase);

        public static List<SceneInfo> Analyze(RateConfig cfg)
        {
            var result = new List<SceneInfo>();
            int buildIndex = 0; // runtime build indices count enabled scenes only
            foreach (var s in EditorBuildSettings.scenes)
            {
                if (string.IsNullOrEmpty(s.path)) continue;
                var name = Path.GetFileNameWithoutExtension(s.path);
                var info = new SceneInfo { Name = name, Path = s.path, EnabledInBuild = s.enabled };
                info.Allowed = cfg == null || cfg.IsSceneAllowed(name, s.enabled ? buildIndex : -1, out info.Reason);
                if (s.enabled) buildIndex++;
                (info.Role, info.RoleWhy) = Classify(name);
                result.Add(info);
            }
            return result;
        }

        public static (SceneRole role, string why) Classify(string sceneName)
        {
            // Hub wins over gameplay ("levelselect", "worldmap"); never-prompt wins over everything.
            if (NeverPrompt.IsMatch(sceneName)) return (SceneRole.NeverPrompt, "menu / loading / non-game scene");
            if (Hub.IsMatch(sceneName))         return (SceneRole.Hub, "hub the player returns to after a level");
            if (Gameplay.IsMatch(sceneName))    return (SceneRole.Gameplay, "gameplay: queue here, show back in the hub");
            return (SceneRole.Neutral, null);
        }

        /// <summary>Scenes that should be in Blacklisted Scenes but are not.</summary>
        public static List<string> SuggestIgnored(RateConfig cfg) =>
            Analyze(cfg)
                .Where(i => i.EnabledInBuild && (i.Role == SceneRole.NeverPrompt || i.Role == SceneRole.Gameplay))
                .Where(i => !Contains(cfg.BlacklistedScenes, i.Name))
                .Select(i => i.Name)
                .ToList();

        /// <summary>Hub scenes that should be in Allowed Scenes but are not.</summary>
        public static List<string> SuggestAllowed(RateConfig cfg) =>
            Analyze(cfg)
                .Where(i => i.EnabledInBuild && i.Role == SceneRole.Hub)
                .Where(i => !Contains(cfg.AllowedScenes, i.Name) && !Contains(cfg.BlacklistedScenes, i.Name))
                .Select(i => i.Name)
                .ToList();

        /// <summary>
        /// Problems worth a warning in the inspector, e.g. the prompt can still appear on the main menu.
        /// Empty when the scene setup looks right.
        /// </summary>
        public static List<string> Warnings(RateConfig cfg)
        {
            var warnings = new List<string>();
            if (cfg == null) return warnings;
            var scenes = Analyze(cfg).Where(i => i.EnabledInBuild).ToList();
            if (scenes.Count == 0) return warnings;

            var badAllowed = scenes.Where(i => i.Allowed && i.Role == SceneRole.NeverPrompt).Select(i => i.Name).ToList();
            if (badAllowed.Count > 0)
                warnings.Add($"The prompt can appear in {string.Join(", ", badAllowed)} (menu / loading). Add them to Blacklisted Scenes, " +
                             "or list your hub scene in Allowed Scenes.");

            var gameplayAllowed = scenes.Where(i => i.Allowed && i.Role == SceneRole.Gameplay).Select(i => i.Name).ToList();
            if (gameplayAllowed.Count > 0)
                warnings.Add($"The prompt can appear mid-gameplay in {string.Join(", ", gameplayAllowed)}. Ignore them so it waits for the hub.");

            if (scenes.All(i => !i.Allowed))
                warnings.Add("No scene in Build Settings allows the prompt, so it will never appear.");

            var known = new HashSet<string>(scenes.Select(i => i.Name), System.StringComparer.OrdinalIgnoreCase);
            var unknown = (cfg.AllowedScenes ?? new List<string>()).Concat(cfg.BlacklistedScenes ?? new List<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s) && !known.Contains(s.Trim())).Distinct().ToList();
            if (unknown.Count > 0)
                warnings.Add($"Not in Build Settings (typo or removed scene?): {string.Join(", ", unknown)}.");

            if (!cfg.RequireEventBeforePrompt)
                warnings.Add("Require Event Before Prompt is off: reaching the start count alone can show the prompt right after launch.");
            if (!cfg.NeverPromptOnStartupScreens)
                warnings.Add("Never Prompt On Startup Screens is off: the prompt may appear on the first screen of the game.");

            return warnings;
        }

        private static bool Contains(List<string> list, string name) =>
            list != null && list.Any(s => string.Equals(s?.Trim(), name, System.StringComparison.OrdinalIgnoreCase));
    }
}
