using System;
using System.IO;
using UnityEngine;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>
    /// Copies every file the migrator touches to <c>Library/RateControlMigration/Backup/&lt;session&gt;/</c>
    /// (outside Assets, so Unity never imports it) before it is changed or deleted.
    /// </summary>
    internal static class RateMigrationBackup
    {
        private static string _session;

        public static string Root => Path.GetFullPath(Path.Combine("Library", "RateControlMigration", "Backup"));

        public static string SessionFolder
        {
            get
            {
                _session ??= DateTime.Now.ToString("yyyyMMdd-HHmmss");
                return Path.Combine(Root, _session);
            }
        }

        public static void BeginSession() => _session = null;

        public static void Save(string assetPath)
        {
            try
            {
                if (!File.Exists(assetPath)) return;
                var target = Path.Combine(SessionFolder, assetPath);
                if (File.Exists(target)) return; // keep the first (original) version of this session
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(assetPath, target);
                if (File.Exists(assetPath + ".meta")) File.Copy(assetPath + ".meta", target + ".meta", true);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RateControl Migration] Could not back up '{assetPath}': {ex.Message}");
            }
        }
    }
}
