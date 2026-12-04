using System;

namespace Wagenheimer.RateControl
{
    /// <summary>What happened in the current app session; not saved.</summary>
    public sealed class RateSession
    {
        /// <summary>A positive moment (<see cref="RateControl.LogEvent"/>) happened in this session.</summary>
        public bool PositiveEventLogged;
        /// <summary>The most recent moment was a setback (<see cref="RateControl.LogSetback"/>): wait for a positive one.</summary>
        public bool LastMomentWasSetback;
        /// <summary>Non-null when this whole session must not prompt (e.g. the previous one crashed).</summary>
        public string SuppressedReason;
    }

    /// <summary>
    /// The trigger rules as pure functions: no Unity objects, no clock, no storage. Every transition returns a
    /// new <see cref="RateState"/>, so the rules are easy to test and to reason about.
    /// </summary>
    public static class RatePromptRules
    {
        public static bool InRemindCooldown(RateState s, DateTime utcNow) =>
            RateState.TryParseUtc(s.RemindLaterUntil, out var until) && utcNow < until.ToUniversalTime();

        /// <summary>
        /// Why the prompt should not be queued now, or null when it should.
        /// Thresholds: every <see cref="RateConfig.EventsPerPrompt"/> events, or once the start count is reached
        /// (start thresholds wait for a positive event in the session when <see cref="RateConfig.RequireEventBeforePrompt"/> is on).
        /// </summary>
        public static string WhyNotQueue(RateState s, RateConfig cfg, RateSession session, DateTime utcNow)
        {
            if (s.DontAsk) return "player already rated or declined";
            if (InRemindCooldown(s, utcNow)) return "Remind Me Later cooldown";
            if (session.SuppressedReason != null) return session.SuppressedReason;

            // Only an event logged in this session can complete an event window; otherwise a count that is
            // already a multiple (e.g. 10) would queue the prompt again at every launch.
            bool eventDue = session.PositiveEventLogged && s.EventCount > 0 &&
                            s.EventCount % Math.Max(1, cfg.EventsPerPrompt) == 0;
            int startsNeeded = s.ShowCount == 0 ? cfg.StartsBeforeFirstPrompt : cfg.StartsBeforeSubsequentPrompts;
            bool startsDue = s.StartCount >= startsNeeded;

            if (eventDue) return null;
            if (!startsDue) return $"thresholds not reached (events {s.EventCount}, starts {s.StartCount}/{startsNeeded})";
            if (cfg.RequireEventBeforePrompt && !session.PositiveEventLogged)
                return "start threshold reached, waiting for a LogEvent() in this session";
            return null;
        }

        /// <summary>Why a queued prompt must keep waiting for reasons that are not about the scene, or null.</summary>
        public static string WhyNotShowQueued(RateState s, RateSession session, DateTime utcNow)
        {
            if (s.DontAsk) return "player already rated or declined";
            if (InRemindCooldown(s, utcNow)) return "Remind Me Later cooldown";
            if (session.SuppressedReason != null) return session.SuppressedReason;
            if (session.LastMomentWasSetback) return "last moment was a setback, waiting for a positive LogEvent()";
            return null;
        }

        public static RateState WithStart(RateState s, DateTime utcNow) =>
            Changed(s, utcNow, n => n.StartCount++);

        public static RateState WithEvent(RateState s, DateTime utcNow) =>
            Changed(s, utcNow, n => n.EventCount++);

        /// <summary>The prompt was shown automatically: start the next start-count window.</summary>
        public static RateState WithShown(RateState s, DateTime utcNow) =>
            Changed(s, utcNow, n =>
            {
                n.StartCount = 0;
                n.ShowCount++;
                n.LastShownUtc = RateState.FormatUtc(utcNow);
            });

        public static RateState WithAction(RateState s, RateUserAction action, string currentVersion, int remindDays, DateTime utcNow) =>
            Changed(s, utcNow, n =>
            {
                switch (action)
                {
                    case RateUserAction.RateNow:
                        n.DontAsk = true;
                        n.LastVersionRated = currentVersion ?? "";
                        break;
                    case RateUserAction.RemindLater:
                        n.RemindLaterUntil = RateState.FormatUtc(utcNow.AddDays(Math.Max(0, remindDays)));
                        break;
                    case RateUserAction.Decline:
                        n.DontAsk = true;
                        break;
                }
            });

        /// <summary>A rating or "no thanks" applies to one version: a new version may ask again.</summary>
        public static RateState WithVersion(RateState s, string currentVersion, DateTime utcNow) =>
            s.DontAsk && !string.IsNullOrEmpty(s.LastVersionRated) && s.LastVersionRated != currentVersion
                ? Changed(s, utcNow, n => n.DontAsk = false)
                : s;

        public static RateState WithSessionOpen(RateState s, bool open, DateTime utcNow) =>
            s.SessionOpen == open ? s : Changed(s, utcNow, n => n.SessionOpen = open);

        public static RateState WithRemindCleared(RateState s, DateTime utcNow) =>
            Changed(s, utcNow, n => n.RemindLaterUntil = "");

        private static RateState Changed(RateState s, DateTime utcNow, Action<RateState> change)
        {
            var next = s.Clone();
            change(next);
            next.UpdatedUtc = RateState.FormatUtc(utcNow);
            return next;
        }
    }
}
