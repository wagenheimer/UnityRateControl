namespace Wagenheimer.RateControl
{
    public enum RateAnalyticsKind
    {
        /// <summary>Thresholds met; the prompt waits for an allowed scene.</summary>
        Queued,
        /// <summary>The prompt appeared (automatically or forced).</summary>
        Shown,
        Rated,
        RemindLater,
        Declined,
        /// <summary>This session will not prompt (see <see cref="RateAnalyticsEvent.Detail"/>, e.g. previous session crashed).</summary>
        SessionSkipped,
    }

    /// <summary>One step of the rate funnel, for analytics: queued → shown → rated / later / declined.</summary>
    public readonly struct RateAnalyticsEvent
    {
        public readonly RateAnalyticsKind Kind;
        public readonly string Scene;
        public readonly int ShowCount;
        public readonly int EventCount;
        public readonly int StartCount;
        public readonly string AppVersion;
        public readonly bool Forced;
        public readonly string Detail;

        public RateAnalyticsEvent(RateAnalyticsKind kind, string scene, int showCount, int eventCount, int startCount,
            string appVersion, bool forced = false, string detail = null)
        {
            Kind = kind;
            Scene = scene;
            ShowCount = showCount;
            EventCount = eventCount;
            StartCount = startCount;
            AppVersion = appVersion;
            Forced = forced;
            Detail = detail;
        }

        /// <summary>snake_case name for analytics back ends, e.g. <c>rate_prompt_shown</c>.</summary>
        public string EventName => Kind switch
        {
            RateAnalyticsKind.Queued => "rate_prompt_queued",
            RateAnalyticsKind.Shown => "rate_prompt_shown",
            RateAnalyticsKind.Rated => "rate_prompt_rated",
            RateAnalyticsKind.RemindLater => "rate_prompt_later",
            RateAnalyticsKind.Declined => "rate_prompt_declined",
            _ => "rate_prompt_session_skipped",
        };

        public override string ToString() =>
            $"{EventName} scene={Scene} shows={ShowCount} events={EventCount} starts={StartCount} version={AppVersion}" +
            (Forced ? " forced" : "") + (Detail != null ? $" ({Detail})" : "");
    }

    /// <summary>
    /// Receives every <see cref="RateAnalyticsEvent"/>. Implement it on a MonoBehaviour (auto-discovered like
    /// <see cref="IRateBlocker"/>) or pass it to <see cref="RateControl.Initialize"/> to forward the funnel to
    /// Unity Analytics, Firebase, GameAnalytics… Sentry breadcrumbs are built in when the Sentry package is installed.
    /// </summary>
    public interface IRateAnalytics
    {
        void Track(RateAnalyticsEvent e);
    }
}
