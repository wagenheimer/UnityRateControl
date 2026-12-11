using UnityEngine;
#if WAGENHEIMER_DEBUGKIT
using System.Collections.Generic;
using Wagenheimer.DebugKit;
#endif

namespace Wagenheimer.RateControl.UI
{
#if WAGENHEIMER_DEBUGKIT
    /// <summary>
    /// RateControl page of the shared Wagenheimer debug overlay (<c>com.wagenheimer.debugkit</c>).
    /// Provides real-time threshold counters, visual progress bars, blocker diagnostics,
    /// cooldown timers, and simulation triggers in Unity Editor and Development Builds.
    /// </summary>
    [AddComponentMenu("Tools/Wagenheimer/Rate Control/Rate Debug Overlay")]
    [DisallowMultipleComponent]
    public partial class RateDebugOverlay : DebugModule
    {
        private const int MaxHistoryCount = 12;

        private readonly List<string> _eventHistory = new List<string>();

        public RateDebugOverlay()
        {
            toggleKey = KeyCode.F9;
        }

        public override string Title => "Rate Control";
        public override string Hint => "Rate prompt gates, counters and QA actions";
        public override int Order => 70;
        public override float PreferredWidth => 460f;
        public override float RefreshInterval => 0.35f;

        public override string Badge
        {
            get
            {
                var rc = RateControl.Instance;
                return rc != null && rc.IsPendingPrompt ? "PENDING" : null;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            RateControl.OnPromptRequested += HandlePromptRequested;
            RateControl.OnUserRated += HandleUserRated;
            RateControl.OnUserRemindedLater += HandleUserRemindedLater;
            RateControl.OnUserDeclined += HandleUserDeclined;
        }

        protected override void OnDisable()
        {
            RateControl.OnPromptRequested -= HandlePromptRequested;
            RateControl.OnUserRated -= HandleUserRated;
            RateControl.OnUserRemindedLater -= HandleUserRemindedLater;
            RateControl.OnUserDeclined -= HandleUserDeclined;
            base.OnDisable();
        }

        /// <summary>
        /// Spawns or finds the RateDebugOverlay GameObject in the active scene.
        /// </summary>
        public static RateDebugOverlay CreateOverlay()
        {
            var existing = FindObjectOfType<RateDebugOverlay>();
            if (existing != null) return existing;

            var go = new GameObject("RateDebugOverlay", typeof(RateDebugOverlay));
            return go.GetComponent<RateDebugOverlay>();
        }
    }
#else
    /// <summary>
    /// No-op stand-in: the debug overlay needs <c>com.wagenheimer.debugkit</c>.
    /// </summary>
    [AddComponentMenu("Tools/Wagenheimer/Rate Control/Rate Debug Overlay")]
    [DisallowMultipleComponent]
    public class RateDebugOverlay : MonoBehaviour
    {
        public KeyCode toggleKey = KeyCode.F9;
        public bool enableInReleaseBuilds;

        public void SetOpen(bool open) { }

        public static RateDebugOverlay CreateOverlay()
        {
            var existing = FindObjectOfType<RateDebugOverlay>();
            if (existing != null) return existing;

            var go = new GameObject("RateDebugOverlay", typeof(RateDebugOverlay));
            return go.GetComponent<RateDebugOverlay>();
        }
    }
#endif
}

/// <summary>
/// Global alias for convenience in inspector or scripts without namespace import.
/// </summary>
public class RateDebugOverlay : Wagenheimer.RateControl.UI.RateDebugOverlay
{
}
