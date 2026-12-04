using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Networking;

namespace Wagenheimer.RateControl.Editor
{
    /// <summary>
    /// Finds the store ids and developer pages of the published game online, so they do not have to be hunted down by
    /// hand: the App Store through Apple's public iTunes Lookup API (by bundle id), Google Play from the app's public
    /// page (by package name) and Steam through its public store API (by App Id, or by the game's name).
    /// Nothing is written until <see cref="Apply"/> is called.
    /// </summary>
    internal static class RateStoreLookup
    {
        private const int TimeoutSeconds = 15;

        internal sealed class Finding
        {
            public string Field;
            public string Label;
            public string Value;
            public string Current;
            public string Source;
            public bool IsNew => string.IsNullOrWhiteSpace(Current);
            public bool Differs => !string.Equals(Current?.Trim(), Value, StringComparison.OrdinalIgnoreCase);
        }

        internal sealed class Report
        {
            public readonly List<Finding> Findings = new();
            public readonly List<string> Notes = new();
        }

        private const double StaleSeconds = 60;
        private static double _startedAt;
        private static bool _running;

        /// <summary>True while a lookup is in flight (a lookup that never finished stops counting after a minute).</summary>
        public static bool Running => _running && EditorApplication.timeSinceStartup - _startedAt < StaleSeconds;

        public static void Run(RateConfig cfg, Action<Report> done)
        {
            if (Running || cfg == null) return;
            _running = true;
            _startedAt = EditorApplication.timeSinceStartup;
            var report = new Report();
            int pending = 3;
            void Finish()
            {
                if (--pending > 0) return;
                _running = false;
                done?.Invoke(report);
            }

            LookupApple(cfg, report, Finish);
            LookupGoogle(cfg, report, Finish);
            LookupSteam(cfg, report, Finish);
        }

        /// <summary>Writes <paramref name="findings"/> into the config (one undo step).</summary>
        public static void Apply(RateConfig cfg, IEnumerable<Finding> findings)
        {
            Undo.RecordObject(cfg, "Rate Control: apply store ids found online");
            foreach (var f in findings)
            {
                Set(cfg, f.Field, f.Value);
                f.Current = f.Value;
            }
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssetIfDirty(cfg);
        }

        /// <summary>Runs the lookup and fills only the fields that are still empty.</summary>
        public static void FillEmpty(RateConfig cfg)
        {
            Run(cfg, r =>
            {
                if (cfg == null) return;
                var fill = r.Findings.Where(f => f.IsNew).ToList();
                if (fill.Count > 0) Apply(cfg, fill);
                Debug.Log(fill.Count > 0
                    ? "[RateControl] Filled from the stores: " + string.Join(", ", fill.Select(f => $"{f.Label} = {f.Value}"))
                    : "[RateControl] Store lookup found nothing new. " + string.Join(" ", r.Notes));
            });
        }

        // ── App Store ─────────────────────────────────────────────────────────────

        [Serializable] private sealed class ItunesResponse { public int resultCount; public ItunesItem[] results; }
        [Serializable] private sealed class ItunesItem { public long trackId; public long artistId; public string artistName; public string trackName; }

        private static void LookupApple(RateConfig cfg, Report report, Action finish)
        {
            var bundle = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.iOS);
            if (string.IsNullOrEmpty(bundle)) bundle = cfg.ResolvedAndroidId;
            var url = RateConfigHealth.IsNumeric(cfg.iOSAppId)
                ? $"https://itunes.apple.com/lookup?id={cfg.iOSAppId.Trim()}"
                : $"https://itunes.apple.com/lookup?bundleId={Uri.EscapeDataString(bundle ?? "")}";

            Get(url, null, (ok, text) =>
            {
                var item = ok ? JsonUtility.FromJson<ItunesResponse>(text)?.results?.FirstOrDefault() : null;
                if (item == null || item.trackId == 0)
                {
                    report.Notes.Add($"App Store: no app found for bundle id '{bundle}' (not published on iOS, or a different bundle id).");
                    finish();
                    return;
                }
                var source = $"App Store: {item.trackName} by {item.artistName}";
                Add(report, nameof(RateConfig.iOSAppId), "iOS App Id", item.trackId.ToString(), cfg.iOSAppId, source);
                Add(report, nameof(RateConfig.MoreGamesAppleDeveloperId), "Apple Developer Id", item.artistId.ToString(), cfg.MoreGamesAppleDeveloperId, source);
                if (cfg.MacOs == MacOsChannel.MacAppStore)
                    Add(report, nameof(RateConfig.MacAppStoreId), "Mac App Store Id", item.trackId.ToString(), cfg.MacAppStoreId,
                        source + " (same id when the purchase is universal)");
                finish();
            });
        }

        // ── Google Play ───────────────────────────────────────────────────────────

        private static void LookupGoogle(RateConfig cfg, Report report, Action finish)
        {
            var package = cfg.ResolvedAndroidId;
            if (string.IsNullOrEmpty(package))
            {
                report.Notes.Add("Google Play: no Android package id.");
                finish();
                return;
            }

            Get($"https://play.google.com/store/apps/details?id={Uri.EscapeDataString(package)}&hl=en", "Mozilla/5.0", (ok, html) =>
            {
                var m = ok ? Regex.Match(html, @"href=""/store/apps/dev(?:eloper)?\?id=[^""]+""[^>]*>(?:<span[^>]*>)?([^<]+)") : Match.Empty;
                if (!m.Success)
                    report.Notes.Add($"Google Play: '{package}' is not published (or the page could not be read).");
                else
                    Add(report, nameof(RateConfig.MoreGamesGoogleDeveloperName), "Google Play Developer Name",
                        System.Net.WebUtility.HtmlDecode(m.Groups[1].Value.Trim()), cfg.MoreGamesGoogleDeveloperName, $"Google Play page of {package}");
                finish();
            });
        }

        // ── Steam ─────────────────────────────────────────────────────────────────

        [Serializable] private sealed class SteamSearch { public int total; public SteamItem[] items; }
        [Serializable] private sealed class SteamItem { public int id; public string name; }

        private static void LookupSteam(RateConfig cfg, Report report, Action finish)
        {
            if (RateConfigHealth.IsNumeric(cfg.SteamAppId))
            {
                SteamDeveloperSlug(cfg, cfg.SteamAppId.Trim(), report, finish);
                return;
            }

            var name = PlayerSettings.productName;
            Get($"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(name)}&cc=us&l=en", null, (ok, json) =>
            {
                var items = ok ? JsonUtility.FromJson<SteamSearch>(json)?.items : null;
                var match = items?.FirstOrDefault(i => string.Equals(i.name?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
                if (match == null)
                {
                    report.Notes.Add(items != null && items.Length > 0
                        ? $"Steam: no game named exactly '{name}' (closest: {string.Join(", ", items.Take(3).Select(i => $"{i.name} [{i.id}]"))})."
                        : $"Steam: no game named '{name}'.");
                    finish();
                    return;
                }
                Add(report, nameof(RateConfig.SteamAppId), "Steam App Id", match.id.ToString(), cfg.SteamAppId, $"Steam search: {match.name}");
                SteamDeveloperSlug(cfg, match.id.ToString(), report, finish);
            });
        }

        private static void SteamDeveloperSlug(RateConfig cfg, string appId, Report report, Action finish)
        {
            Get($"https://store.steampowered.com/app/{appId}/?l=english", "Mozilla/5.0", (ok, html) =>
            {
                var m = ok ? Regex.Match(html, @"store\.steampowered\.com/developer/([^/?""#]+)") : Match.Empty;
                if (m.Success)
                    Add(report, nameof(RateConfig.MoreGamesSteamDeveloperSlug), "Steam Developer Slug", m.Groups[1].Value,
                        cfg.MoreGamesSteamDeveloperSlug, $"Steam store page of app {appId}");
                else
                    report.Notes.Add($"Steam: app {appId} has no developer page link (age gate or no developer homepage).");
                finish();
            }, "birthtime=0; wants_mature_content=1");
        }

        // ── Plumbing ──────────────────────────────────────────────────────────────

        private static void Add(Report report, string field, string label, string value, string current, string source)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            report.Findings.Add(new Finding { Field = field, Label = label, Value = value.Trim(), Current = current, Source = source });
        }

        private static void Get(string url, string userAgent, Action<bool, string> done, string cookie = null)
        {
            var req = UnityWebRequest.Get(url);
            req.timeout = TimeoutSeconds;
            if (userAgent != null) req.SetRequestHeader("User-Agent", userAgent);
            if (cookie != null) req.SetRequestHeader("Cookie", cookie);
            req.SendWebRequest();

            void Poll()
            {
                if (!req.isDone) return;
                EditorApplication.update -= Poll;
                bool ok = req.result == UnityWebRequest.Result.Success;
                var text = ok ? req.downloadHandler.text : null;
                req.Dispose();
                try { done(ok, text); }
                catch (Exception e) { Debug.LogWarning($"[RateControl] Store lookup failed for {url}: {e.Message}"); }
            }
            EditorApplication.update += Poll;
        }

        private static void Set(RateConfig c, string field, string v)
        {
            switch (field)
            {
                case nameof(RateConfig.iOSAppId): c.iOSAppId = v; break;
                case nameof(RateConfig.MacAppStoreId): c.MacAppStoreId = v; break;
                case nameof(RateConfig.SteamAppId): c.SteamAppId = v; break;
                case nameof(RateConfig.MoreGamesAppleDeveloperId): c.MoreGamesAppleDeveloperId = v; break;
                case nameof(RateConfig.MoreGamesGoogleDeveloperName): c.MoreGamesGoogleDeveloperName = v; break;
                case nameof(RateConfig.MoreGamesSteamDeveloperSlug): c.MoreGamesSteamDeveloperSlug = v; break;
            }
        }
    }
}
