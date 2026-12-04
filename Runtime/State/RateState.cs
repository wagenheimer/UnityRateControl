using System;
using System.Globalization;
using UnityEngine;

namespace Wagenheimer.RateControl
{
    /// <summary>
    /// Everything Rate Control remembers about one player, saved as a single JSON value
    /// (see <see cref="RateStateStore"/>). Plain data: copy it with <see cref="Clone"/>, combine two devices'
    /// copies with <see cref="Merge"/> (e.g. after a cloud-save download).
    /// </summary>
    [Serializable]
    public sealed class RateState
    {
        /// <summary>Bump when the shape changes; <see cref="FromJson"/> upgrades older values.</summary>
        public const int CurrentSchema = 1;

        public int Schema = CurrentSchema;
        public int EventCount;
        public int StartCount;
        public int ShowCount;
        public bool DontAsk;
        public string LastVersionRated = "";
        /// <summary>ISO 8601 UTC; prompts are suppressed until then after "Remind Me Later".</summary>
        public string RemindLaterUntil = "";
        /// <summary>ISO 8601 UTC of the last time the prompt was shown automatically.</summary>
        public string LastShownUtc = "";
        /// <summary>True while a session is running; still true at the next launch means it did not end cleanly.</summary>
        public bool SessionOpen;
        /// <summary>ISO 8601 UTC of the last change; the newer copy wins <see cref="Merge"/> ties.</summary>
        public string UpdatedUtc = "";

        public RateState Clone() => (RateState)MemberwiseClone();

        public string ToJson() => JsonUtility.ToJson(this);

        /// <summary>Parses a saved value. Returns null for empty or corrupt input, never throws.</summary>
        public static RateState FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                var state = JsonUtility.FromJson<RateState>(json);
                if (state == null) return null;
                state.LastVersionRated ??= "";
                state.RemindLaterUntil ??= "";
                state.LastShownUtc ??= "";
                state.UpdatedUtc ??= "";
                state.Schema = CurrentSchema;
                return state;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// Combines two copies of the same player's state (this device and the cloud) without losing a decision:
        /// counters take the larger value, a "don't ask" on either side wins, cooldowns and dates take the later value.
        /// </summary>
        public static RateState Merge(RateState a, RateState b)
        {
            if (a == null) return b?.Clone();
            if (b == null) return a.Clone();

            var newer = CompareUtc(a.UpdatedUtc, b.UpdatedUtc) >= 0 ? a : b;
            return new RateState
            {
                EventCount = Math.Max(a.EventCount, b.EventCount),
                StartCount = Math.Max(a.StartCount, b.StartCount),
                ShowCount = Math.Max(a.ShowCount, b.ShowCount),
                DontAsk = a.DontAsk || b.DontAsk,
                LastVersionRated = !string.IsNullOrEmpty(newer.LastVersionRated) ? newer.LastVersionRated
                    : FirstNonEmpty(a.LastVersionRated, b.LastVersionRated),
                RemindLaterUntil = LaterUtc(a.RemindLaterUntil, b.RemindLaterUntil),
                LastShownUtc = LaterUtc(a.LastShownUtc, b.LastShownUtc),
                SessionOpen = a.SessionOpen,
                UpdatedUtc = LaterUtc(a.UpdatedUtc, b.UpdatedUtc),
            };
        }

        public static bool TryParseUtc(string iso, out DateTime utc) =>
            DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out utc);

        public static string FormatUtc(DateTime utc) => utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

        private static int CompareUtc(string x, string y)
        {
            bool hasX = TryParseUtc(x, out var dx), hasY = TryParseUtc(y, out var dy);
            if (hasX && hasY) return dx.CompareTo(dy);
            return hasX ? 1 : hasY ? -1 : 0;
        }

        private static string LaterUtc(string x, string y) => CompareUtc(x, y) >= 0 ? x ?? "" : y ?? "";

        private static string FirstNonEmpty(string x, string y) => !string.IsNullOrEmpty(x) ? x : y ?? "";
    }
}
