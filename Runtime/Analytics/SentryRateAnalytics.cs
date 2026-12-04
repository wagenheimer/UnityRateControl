#if RATECONTROL_SENTRY
using System.Collections.Generic;
using Sentry.Unity; // the Unity SDK exposes Sentry.Unity.SentrySdk (Sentry.SentrySdk is internal there)

namespace Wagenheimer.RateControl
{
    /// <summary>
    /// Adds a Sentry breadcrumb for each rate-funnel step, so an error report shows whether the rate prompt was
    /// on screen. Active automatically when the io.sentry.unity package is installed (define RATECONTROL_SENTRY).
    /// </summary>
    internal sealed class SentryRateAnalytics : IRateAnalytics
    {
        public void Track(RateAnalyticsEvent e)
        {
            if (!SentrySdk.IsEnabled) return;
            SentrySdk.AddBreadcrumb(e.EventName, "rate", "user", new Dictionary<string, string>
            {
                ["scene"] = e.Scene ?? "",
                ["shows"] = e.ShowCount.ToString(),
                ["events"] = e.EventCount.ToString(),
                ["starts"] = e.StartCount.ToString(),
                ["version"] = e.AppVersion ?? "",
                ["forced"] = e.Forced ? "true" : "false",
                ["detail"] = e.Detail ?? "",
            });
        }
    }
}
#endif
