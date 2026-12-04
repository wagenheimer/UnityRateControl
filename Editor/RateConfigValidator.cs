#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Wagenheimer.RateControl.Editor
{
    internal sealed class RateConfigValidator : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var guids = AssetDatabase.FindAssets("t:RateConfig");
            if (guids.Length == 0) return;

            foreach (var guid in guids)
            {
                var path   = AssetDatabase.GUIDToAssetPath(guid);
                var config = AssetDatabase.LoadAssetAtPath<RateConfig>(path);
                if (config != null)
                    Validate(config, report.summary.platform, path);
            }
        }

        // Same checker as the inspector and Setup & Checklist: the build log lists what the inspector would flag.
        private static void Validate(RateConfig c, BuildTarget target, string assetPath)
        {
            foreach (var issue in RateConfigHealth.Check(c, target))
            {
                if (issue.Severity == HealthSeverity.Info) continue;
                Debug.LogWarning($"[RateControl] ({assetPath}) {issue.Title}. {issue.Detail} " +
                                 "Open the RateConfig inspector for a one-click fix.", c);
            }
        }
    }
}
#endif
