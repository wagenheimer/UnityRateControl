using System.Text.RegularExpressions;

namespace Wagenheimer.RateControl
{
    /// <summary>Scene-name heuristics shared by the runtime gate and the editor scene checker.</summary>
    public static class RateSceneNames
    {
        private static readonly Regex Startup = new Regex(
            @"splash|preload|loading|loader|boot|^init|intro|logo|publisher|main ?menu|^menu|title|start ?screen|launcher|frontend",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>True for names like splash, preloading, loading, mainmenu, title: screens seen before the game itself.</summary>
        public static bool IsStartupScreen(string sceneName) =>
            !string.IsNullOrEmpty(sceneName) && Startup.IsMatch(sceneName);
    }
}
