using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Wagenheimer.RateControl;

namespace Wagenheimer.RateControl.UI
{
    /// <summary>
    /// In-game runtime UI Toolkit debug overlay for inspecting and testing RateControl.
    /// Provides real-time threshold counters, visual progress bars, blocker diagnostics,
    /// cooldown timers, and simulation triggers in Unity Editor and Development Builds.
    /// </summary>
    [AddComponentMenu("Tools/Wagenheimer/Rate Control/Rate Debug Overlay")]
    [DisallowMultipleComponent]
    public partial class RateDebugOverlay : MonoBehaviour
    {
        #region Settings

        [Header("Runtime Access")]
        [Tooltip("Hot key to toggle debug panel visibility in game.")]
        public KeyCode toggleKey = KeyCode.F9;

        [Tooltip("Whether to draw a small floating 'RATE DBG' button on screen.")]
        public bool showFloatingButton = true;

        [Tooltip("Allow overlay to run even in non-development / release builds. Strongly recommended FALSE for production.")]
        public bool enableInReleaseBuilds = false;

        [Tooltip("Optional custom PanelSettings. If null, a high-priority runtime PanelSettings is created automatically.")]
        public PanelSettings customPanelSettings;

        [Header("Scale (mobile-friendly)")]
        [Tooltip("Initial UI zoom on touch platforms. Adjustable in-game with the A-/A+ header buttons (saved per device).")]
        [Range(1f, 3f)]
        public float mobileDefaultScale = 1.75f;

        [Tooltip("Initial UI zoom on desktop/Editor.")]
        [Range(0.75f, 3f)]
        public float desktopDefaultScale = 1f;

        #endregion

        #region Private Fields

        private UIDocument _uiDocument;
        private VisualElement _root;

        private const float ZoomMin = 0.75f;
        private const float ZoomMax = 3f;
        private const float ZoomStep = 0.25f;
        private const string ZoomPrefsKey = "RateDebugOverlay.Zoom";
        private static readonly Vector2Int BaseReferenceResolution = new Vector2Int(1920, 1080);
        private float _zoom = 1f;
        private bool _isMaximized;
        private Label _zoomLabel;
        private StyleLength _restoreLeft, _restoreRight, _restoreTop, _restoreWidth, _restoreHeight, _restoreMaxHeight;
        private VisualElement _floatingBtn;
        private VisualElement _window;
        private ScrollView _scrollView;

        private Label _statusBanner;
        private Label _statusSubtext;
        private Label _activeSceneLabel;
        private Label _blockerLabel;
        private Label _cooldownLabel;
        private Label _dontAskLabel;
        private Label _sessionLabel;
        private Label _gatesLabel;
        private Label _analyticsLabel;

        private Label _startsCountLabel;
        private VisualElement _startsProgressFill;
        private Label _eventsCountLabel;
        private VisualElement _eventsProgressFill;
        private Label _shownCountLabel;
        private Label _pendingLabel;

        private VisualElement _eventLogContainer;
        private readonly List<string> _eventHistory = new List<string>();
        private const int MaxHistoryCount = 12;

        private bool _isOpen;
        private float _lastRefreshTime;
        private const float RefreshInterval = 0.35f;

        // Drag state
        private bool _isDragging;
        private Vector2 _dragStartPointer;
        private Vector2 _dragStartWindowPos;

        // Floating button drag state
        private bool _isFloatingDragging;
        private Vector2 _floatingDragStartPointer;
        private Vector2 _floatingDragStartPos;
        private bool _hasDraggedFloating;

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            if (DebugOverlayGate.IsStripped)
            {
                Destroy(this);
                return;
            }

            if (!Debug.isDebugBuild && !Application.isEditor && !enableInReleaseBuilds)
            {
                Destroy(gameObject);
                return;
            }

            DontDestroyOnLoad(gameObject);
            InitializeUI();
        }

        private void OnEnable()
        {
            RateControl.OnPromptRequested += HandlePromptRequested;
            RateControl.OnUserRated += HandleUserRated;
            RateControl.OnUserRemindedLater += HandleUserRemindedLater;
            RateControl.OnUserDeclined += HandleUserDeclined;
        }

        private void OnDisable()
        {
            RateControl.OnPromptRequested -= HandlePromptRequested;
            RateControl.OnUserRated -= HandleUserRated;
            RateControl.OnUserRemindedLater -= HandleUserRemindedLater;
            RateControl.OnUserDeclined -= HandleUserDeclined;
        }

        // Set by the shared Wagenheimer switch (DebugOverlayGate), on top of this overlay's own settings.
        private bool _hiddenByGate;

        /// <summary>
        /// Applies the shared "hide every Wagenheimer debug overlay" switch. Returns true while hidden.
        /// </summary>
        private bool ApplyGlobalVisibility()
        {
            bool hidden = DebugOverlayGate.IsHidden;
            if (_root != null && hidden != _hiddenByGate)
            {
                _hiddenByGate = hidden;
                _root.style.display = hidden ? DisplayStyle.None : DisplayStyle.Flex;
            }

            return hidden;
        }

        private void Update()
        {
            if (ApplyGlobalVisibility())
                return;

#if ENABLE_LEGACY_INPUT_MANAGER // legacy Input throws when only the new Input System is on
            if (Input.GetKeyDown(toggleKey))
            {
                SetOpen(!_isOpen);
            }
#endif

            if (_isOpen && Time.unscaledTime - _lastRefreshTime >= RefreshInterval)
            {
                _lastRefreshTime = Time.unscaledTime;
                RefreshData();
            }
        }

        #endregion

        #region UI Toolkit Initialization

        private void InitializeUI()
        {
            _uiDocument = gameObject.GetComponent<UIDocument>();
            if (_uiDocument == null)
            {
                _uiDocument = gameObject.AddComponent<UIDocument>();
            }

            EnsurePanelSettings();

            // Runtime clone: zoom must never modify the shared PanelSettings asset.
            _uiDocument.panelSettings = Instantiate(_uiDocument.panelSettings);
            _zoom = LoadZoom();
            ApplyZoom();

            _root = _uiDocument.rootVisualElement;
            _root.Clear();
            _root.pickingMode = PickingMode.Ignore;

            BuildFloatingButton();
            BuildWindow();

            SetOpen(false);
            RefreshData();
        }

        private float LoadZoom()
        {
            var fallback = Application.isMobilePlatform ? mobileDefaultScale : desktopDefaultScale;
            return Mathf.Clamp(PlayerPrefs.GetFloat(ZoomPrefsKey, fallback), ZoomMin, ZoomMax);
        }

        private void SetZoom(float value)
        {
            _zoom = Mathf.Clamp(Mathf.Round(value / ZoomStep) * ZoomStep, ZoomMin, ZoomMax);
            PlayerPrefs.SetFloat(ZoomPrefsKey, _zoom);
            PlayerPrefs.Save();
            ApplyZoom();
        }

        /// <summary>Zoom works by shrinking the panel reference resolution (ScaleWithScreenSize).</summary>
        private void ApplyZoom()
        {
            _uiDocument.panelSettings.referenceResolution = new Vector2Int(
                Mathf.RoundToInt(BaseReferenceResolution.x / _zoom),
                Mathf.RoundToInt(BaseReferenceResolution.y / _zoom));

            if (_zoomLabel != null) _zoomLabel.text = $"{_zoom:0.##}x";
        }

        private void ToggleMaximize()
        {
            _isMaximized = !_isMaximized;
            var st = _window.style;

            if (_isMaximized)
            {
                _restoreLeft = st.left; _restoreRight = st.right; _restoreTop = st.top;
                _restoreWidth = st.width; _restoreHeight = st.height; _restoreMaxHeight = st.maxHeight;

                st.left = 0; st.right = 0; st.top = 0;
                st.width = new StyleLength(new Length(100, LengthUnit.Percent));
                st.height = new StyleLength(new Length(100, LengthUnit.Percent));
                st.maxHeight = new StyleLength(new Length(100, LengthUnit.Percent));
                return;
            }

            st.left = _restoreLeft; st.right = _restoreRight; st.top = _restoreTop;
            st.width = _restoreWidth; st.height = _restoreHeight; st.maxHeight = _restoreMaxHeight;
        }

        private void EnsurePanelSettings()
        {
            if (_uiDocument.panelSettings != null) return;

            if (customPanelSettings != null)
            {
                _uiDocument.panelSettings = customPanelSettings;
                return;
            }

            // Project-wide override first, then the PanelSettings+theme shipped with this package.
            // The shipped asset is required: in player builds no ThemeStyleSheet is loaded, so a
            // runtime-created PanelSettings would render nothing.
            var loaded = Resources.Load<PanelSettings>("Wagenheimer/DebugPanelSettings")
                         ?? Resources.Load<PanelSettings>("Wagenheimer/RateDebugPanelSettings");
            if (loaded != null)
            {
                _uiDocument.panelSettings = loaded;
                return;
            }

            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.name = "RateDebugPanelSettings";
            ps.sortingOrder = 9998;
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.match = 0.5f;

            var themes = Resources.FindObjectsOfTypeAll<ThemeStyleSheet>();
            if (themes != null && themes.Length > 0)
            {
                ps.themeStyleSheet = themes[0];
            }

            _uiDocument.panelSettings = ps;
        }

        #endregion

        #region Floating Button

        private void BuildFloatingButton()
        {
            _floatingBtn = new VisualElement();
            _floatingBtn.name = "RateDebugFloatingButton";
            _floatingBtn.pickingMode = PickingMode.Position;
            _floatingBtn.style.position = Position.Absolute;
            // Shared debug-button layout (no overlaps): bottom-right column 18/62/106 = Console, Rate, Social;
            // bottom-left column 18/62/106 = IAP, Build, CloudSave; ADS (LevelPlay) sits top-center.
            _floatingBtn.style.bottom = 62;
            _floatingBtn.style.right = 18;
            _floatingBtn.style.height = 34;
            _floatingBtn.style.paddingLeft = 12;
            _floatingBtn.style.paddingRight = 12;
            _floatingBtn.style.backgroundColor = new StyleColor(new Color(0.12f, 0.12f, 0.15f, 0.94f));
            _floatingBtn.style.borderTopWidth = 1;
            _floatingBtn.style.borderBottomWidth = 1;
            _floatingBtn.style.borderLeftWidth = 1;
            _floatingBtn.style.borderRightWidth = 1;
            _floatingBtn.style.borderTopColor = new StyleColor(new Color(0.35f, 0.55f, 0.95f, 0.8f));
            _floatingBtn.style.borderBottomColor = new StyleColor(new Color(0.35f, 0.55f, 0.95f, 0.8f));
            _floatingBtn.style.borderLeftColor = new StyleColor(new Color(0.35f, 0.55f, 0.95f, 0.8f));
            _floatingBtn.style.borderRightColor = new StyleColor(new Color(0.35f, 0.55f, 0.95f, 0.8f));
            _floatingBtn.style.borderTopLeftRadius = 17;
            _floatingBtn.style.borderTopRightRadius = 17;
            _floatingBtn.style.borderBottomLeftRadius = 17;
            _floatingBtn.style.borderBottomRightRadius = 17;
            _floatingBtn.style.flexDirection = FlexDirection.Row;
            _floatingBtn.style.alignItems = Align.Center;
            _floatingBtn.style.justifyContent = Justify.Center;

            var dot = new VisualElement();
            dot.style.width = 8;
            dot.style.height = 8;
            dot.style.borderTopLeftRadius = 4;
            dot.style.borderTopRightRadius = 4;
            dot.style.borderBottomLeftRadius = 4;
            dot.style.borderBottomRightRadius = 4;
            dot.style.backgroundColor = new StyleColor(new Color(0.24f, 0.82f, 0.45f));
            dot.style.marginRight = 6;
            _floatingBtn.Add(dot);

            var label = new Label("RATE DBG");
            label.style.color = new StyleColor(Color.white);
            label.style.fontSize = 11.5f;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            _floatingBtn.Add(label);

            // Drag / Click handling
            _floatingBtn.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || _isMaximized) return;
                _isFloatingDragging = true;
                _hasDraggedFloating = false;
                _floatingDragStartPointer = evt.position;
                _floatingDragStartPos = new Vector2(_floatingBtn.resolvedStyle.left, _floatingBtn.resolvedStyle.top);
                _floatingBtn.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });

            _floatingBtn.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!_isFloatingDragging) return;
                Vector2 delta = (Vector2)evt.position - _floatingDragStartPointer;
                if (delta.sqrMagnitude > 16f) _hasDraggedFloating = true;

                if (_hasDraggedFloating)
                {
                    _floatingBtn.style.bottom = StyleKeyword.Auto;
                    _floatingBtn.style.right = StyleKeyword.Auto;
                    _floatingBtn.style.left = Mathf.Max(0, _floatingDragStartPos.x + delta.x);
                    _floatingBtn.style.top = Mathf.Max(0, _floatingDragStartPos.y + delta.y);
                }
                evt.StopPropagation();
            });

            _floatingBtn.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (!_isFloatingDragging) return;
                _isFloatingDragging = false;
                _floatingBtn.ReleasePointer(evt.pointerId);
                evt.StopPropagation();

                if (!_hasDraggedFloating)
                {
                    SetOpen(true);
                }
            });

            _root.Add(_floatingBtn);
        }

        #endregion

        #region Factory Method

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

        #endregion
    }
}

/// <summary>
/// Global alias for convenience in inspector or scripts without namespace import.
/// </summary>
public class RateDebugOverlay : Wagenheimer.RateControl.UI.RateDebugOverlay
{
}
