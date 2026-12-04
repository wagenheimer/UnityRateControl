using UnityEngine;

namespace Wagenheimer.RateControl
{
    /// <summary>
    /// Reads and writes <see cref="RateState"/> as one PlayerPrefs value, <c>{prefix}.State</c>.
    /// Versions up to 1.26 saved one key per field; those are read once when the JSON value does not exist yet
    /// and left in place, so going back to an older version still finds them.
    /// </summary>
    public static class RateStateStore
    {
        public static string StateKey(string prefix) => $"{prefix}.State";

        public static RateState Load(string prefix)
        {
            var state = RateState.FromJson(PlayerPrefs.GetString(StateKey(prefix), ""));
            return state ?? LoadPerKeyFormat(prefix);
        }

        public static void Save(string prefix, RateState state)
        {
            PlayerPrefs.SetString(StateKey(prefix), state.ToJson());
        }

        /// <summary>Loads, changes and saves the state in one step (editor tools, QA menus).</summary>
        public static RateState Update(string prefix, System.Func<RateState, RateState> change)
        {
            var next = change(Load(prefix)) ?? new RateState();
            next.UpdatedUtc = RateState.FormatUtc(System.DateTime.UtcNow);
            Save(prefix, next);
            PlayerPrefs.Save();
            return next;
        }

        /// <summary>Deletes the saved state in both the current and the pre-1.27 format.</summary>
        public static void Delete(string prefix)
        {
            PlayerPrefs.DeleteKey(StateKey(prefix));
            foreach (var suffix in PerKeySuffixes) PlayerPrefs.DeleteKey($"{prefix}.{suffix}");
        }

        private static readonly string[] PerKeySuffixes =
            { "EventCount", "StartCount", "DontAsk", "ShowCount", "LastVersion", "RemindLaterUntil" };

        private static RateState LoadPerKeyFormat(string prefix) => new RateState
        {
            EventCount = PlayerPrefs.GetInt($"{prefix}.EventCount", 0),
            StartCount = PlayerPrefs.GetInt($"{prefix}.StartCount", 0),
            DontAsk = PlayerPrefs.GetInt($"{prefix}.DontAsk", 0) == 1,
            ShowCount = PlayerPrefs.GetInt($"{prefix}.ShowCount", 0),
            LastVersionRated = PlayerPrefs.GetString($"{prefix}.LastVersion", ""),
            RemindLaterUntil = PlayerPrefs.GetString($"{prefix}.RemindLaterUntil", ""),
        };
    }
}
