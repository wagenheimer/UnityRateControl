# Rate Control

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-FFDD00?style=flat&logo=buymeacoffee&logoColor=000000)](https://buymeacoffee.com/wagenheimer)

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Unity](https://img.shields.io/badge/Unity-2021.3%2B-blue.svg)](https://unity.com)
[![UPM](https://img.shields.io/badge/UPM-com.wagenheimer.ratecontrol-green.svg)](https://github.com/wagenheimer/UnityRateControl)

A lightweight, platform-agnostic Unity package for prompting players to rate your game at the right moment — without getting in their way.

---

## Features

- **Google Play In-App Review** (no browser redirect) when `com.google.play.review` is present
- **Apple App Store** native review request via `SKStoreReviewManager`
- **Amazon, Mac App Store, Windows Store, Steam** fallbacks via deep-link URLs
- **Fully configurable thresholds** — events, sessions, cooldown days, and version resets
- **Custom UI** via abstract `RateDialog` — one default prefab included, override per game
- **Collision-safe PlayerPrefs** — each game sets its own `StorageKeyPrefix`
- **Dependency injection** — plug in `IRateBlocker` to suppress prompts during tutorials, `IRateVersionProvider` for custom versioning
- **UI Toolkit Custom Inspectors & Dashboard** — modern UI Toolkit inspectors for `RateControl` and `RateConfig`, complete with Play Mode test runners, debug overlay state tracking, and a comprehensive 6-category `Setup & Checklist` window (`Tools > Wagenheimer > Rate Control > Setup & Checklist...`)

---

## Requirements

| Dependency | Version |
|---|---|
| Unity | 2021.3 LTS or newer |
| TextMeshPro | Required for the default dialog |
| Google Play Review *(optional)* | `com.google.play.review` any version — auto-detected |

---

## Installation

Add the package via the Unity Package Manager **Add package from git URL**:

```
https://github.com/wagenheimer/UnityRateControl.git
```

Or add it manually to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.wagenheimer.ratecontrol": "https://github.com/wagenheimer/UnityRateControl.git"
  }
}
```

To lock a specific commit or tag:

```
https://github.com/wagenheimer/UnityRateControl.git#vX.Y.Z
```

---

## Quick Start

### 1. Create a config asset

**Tools → Wagenheimer → Rate Control → Create Rate Config Asset**

Adjust thresholds in the Inspector (events, sessions, cooldown days, etc.).

### 2. Create the default dialog prefab

**Tools → Wagenheimer → Rate Control → Create Default Prefab**

Then drag the prefab into the **Dialog Prefab** field of your `RateConfig` asset in the Inspector. No `Resources/` folder required.

### 3. Set your storage prefix

In the config asset, set `StorageKeyPrefix` to something unique for your game (e.g. `"MyPuzzleGame.Rate"`). This prevents key collisions when the player has multiple titles using this package.

### 4. Initialize at runtime

```csharp
using Wagenheimer.RateControl;
using UnityEngine;

public class GameBootstrap : MonoBehaviour
{
    [SerializeField] private RateConfig _rateConfig;

    private void Awake()
    {
        // Dialog is loaded from RateConfig.DialogPrefab automatically.
        RateControl.Initialize(_rateConfig);
    }
}
```

To use a prefab that lives inside your game's canvas (so UI sorting is correct), instantiate and parent it first:

```csharp
private void Awake()
{
    var dialog = Instantiate(_rateConfig.DialogPrefab, myCanvas.transform, false);
    RateControl.Initialize(_rateConfig, dialog: dialog);
}
```

> **Session starts are recorded automatically.** `Initialize()` calls `RecordStart()` internally
> (via `Boot`), so `StartCount` is incremented once on every app launch. **Do not** call
> `RateControl.LogStart()` immediately after `Initialize()` — that would count the same launch
> twice and make `StartsBeforeFirstPrompt` / `StartsBeforeSubsequentPrompts` trigger one launch
> early. `Initialize()` is the only start call you need at boot.

### 5. Log player milestones

```csharp
// Call after completing a level, puzzle, or meaningful game event
RateControl.LogEvent();
```

`RateControl.LogStart()` exists for counting **extra** session starts beyond the one already
recorded by `Initialize()` — for example, if your game keeps a single long-lived process and you
want each level/mode load to advance the start counter. Call it only when you deliberately want
an additional tick; it is **not** needed at boot.

```csharp
// Optional — only to add an extra "start" tick on top of the automatic one at Initialize().
RateControl.LogStart();
```

**Counter cheat-sheet**

| Call | Effect | When |
|---|---|---|
| `Initialize()` | `StartCount +1` (automatic) | Once, in your bootstrap `Awake()` |
| `LogStart()` | `StartCount +1` (manual) | Only for extra session starts — never paired with `Initialize()` |
| `LogEvent()` | `EventCount +1` (manual) | At **positive** milestones: level complete, match won, chapter finished |
| `LogSetback()` | nothing counted | At bad moments: level lost, out of lives. A queued prompt waits for the next `LogEvent()` |

The prompt is queued when a `LogEvent()` completes a window of `EventsPerPrompt` events, or when
`StartCount` reaches `StartsBeforeFirstPrompt` (first prompt) / `StartsBeforeSubsequentPrompts`
(later prompts). With `RequireEventBeforePrompt` (default) the start thresholds wait for a `LogEvent()`
in the session, so the prompt never pops at launch.

**Where and when it shows.** A queued prompt is re-checked every second and appears only when:

- the scene is allowed: not in **Ignored Scenes**, listed in **Allowed Scenes** when that list is used,
  and not a startup screen (`NeverPromptOnStartupScreens`: build index 0, the scene the game booted in,
  splash / loading / main menu / title names);
- the scene has been open for `SceneSettleSeconds`;
- the last moment was not a setback, and the previous session did not crash (`SkipSessionAfterCrash`);
- your `IRateBlocker` allows it.

The RateConfig inspector lists every Build Settings scene as **CAN PROMPT** or **BLOCKED**, and its
**Suggest Ignored Scenes** / **Suggest Allowed (Hub) Scenes** buttons fill the lists from scene names.

**RateConfig health.** The top of the RateConfig inspector checks the whole config for the active build target
and lists each error, warning and tip with the reason and a one-click fix (e.g. a menu scene that can show the
prompt, an iOS App Id pasted as `id1519807666`, a Steam channel without a Steam App Id, a missing dialog prefab,
Auto-Initialize with the asset outside `Resources/`). **Fix All Safe** applies the fixes that only fill in or tidy
a value. The sections below (Where Players Rate, When It Asks, Where It Can Appear, Rate Dialog, More Games,
Saved State, Automation & Debug) each show their own problems and a badge. The same checker feeds section
**0. RateConfig Health** of Setup & Checklist, the Dashboard and the build log.

### 6. Verify with Setup & Checklist Window

Open **Tools → Wagenheimer → Rate Control → Setup & Checklist...** (or **Window → Wagenheimer → Rate Control → Setup & Checklist**).

The checklist automatically audits:
- **RateConfig & Storage**: Verifies asset presence, unique `StorageKeyPrefix`, and threshold balance.
- **Dialog & UI Setup**: Validates prefab assignment, `RateDialog` component, and button wiring.
- **Store IDs & URLs**: Checks active platform review links (Google Play In-App Review, iOS App Store, Steam, Mac App Store) with browser test buttons.
- **Project Code Scanner**: Automatically finds calls to `RateControl.Initialize()`, `RateControl.LogEvent()`, and `IRateBlocker` implementations across your scripts.
- **Live Testing & Simulation**: Real-time PlayerPrefs state inspector, event simulation, force show prompt, and reset buttons.

The package automatically evaluates thresholds and shows the dialog when conditions are met.

---

## Platform Setup

| Platform | Config value | Notes |
|---|---|---|
| Google Play | `RatePlatform.GoogleAndroid` | Uses In-App Review when available |
| Amazon | `RatePlatform.AmazonAndroid` | Opens `amzn://` deep link |
| Apple App Store | `RatePlatform.iOS` | Uses `SKStoreReviewManager` |
| Mac App Store | `RatePlatform.MacAppStore` | Opens `macappstore://` |
| Steam | `RatePlatform.Steam` | Opens review URL in browser |
| Windows Store | `RatePlatform.WindowsStore` | Opens `ms-windows-store://` |
| Custom | `RatePlatform.Custom` | Implement `IRateStoreOpener` |

Set `AppId` in the config to your store-specific identifier (e.g. Play package name, Apple numeric ID, or Steam App ID).

---

## Customizing the Dialog

Subclass `RateDialog` and override the two abstract methods. The three button callbacks (`OnRateNow`, `OnRemindLater`, `OnNoThanks`) are already implemented in the base class — just wire your UI buttons to them:

```csharp
using Wagenheimer.RateControl;
using UnityEngine;

public class MyGameRateDialog : RateDialog
{
    public override void Show() { /* animate in, set active, etc. */ }
    public override void Hide() { /* animate out */ }

    // Wire your "Rate Now" button → OnRateNow()
    // Wire your "Remind Later" button → OnRemindLater()
    // Wire your "No Thanks" button → OnNoThanks()
    // (all three are inherited from RateDialog — no override needed)
}
```

Drag the prefab into the **Dialog Prefab** field of your `RateConfig` asset.

### Text & Localization

`DefaultRateDialog` (and any `RateDialog` subclass) **never sets text on `TextMeshProUGUI` components** — all labels are controlled entirely by the prefab. This means localization systems work without any extra configuration:

- **I2 Localization**: attach a `Localize` component to each label in the prefab as normal.
- **Unity Localization**: use a `LocalizeStringEvent` on each label.
- **Manual**: set the text directly in the prefab; it will not be overwritten at runtime.

> The old `[Header("Default Text")]` Inspector fields were removed in v1.2.21 precisely to avoid overwriting localized strings on `Awake`.

---

## Optional Interfaces

These two interfaces are the extension points for the two most common customization needs. Both have sensible defaults, so you only implement them when the default isn't enough.

---

### IRateBlocker — suppress the prompt at bad moments

**Problem:** The internal poll loop checks thresholds every second. As soon as the thresholds are met it tries to show the dialog — but your game might be mid-tutorial, showing a cutscene, or already displaying another modal. Showing a rate dialog on top of those would feel jarring.

**Solution:** Implement `IRateBlocker` and return `false` whenever the prompt should wait. The poll loop will keep retrying every second until you return `true`.

```csharp
// Attach this to a persistent GameObject (the same one running your game state).
public class MyGameBootstrap : MonoBehaviour, IRateBlocker
{
    private bool _tutorialActive;
    private int  _openModals;

    // The poll loop calls this every second. Return true = safe to show.
    public bool CanShowRate() => !_tutorialActive && _openModals == 0;

    private void Awake()
    {
        // Pass 'this' because this MonoBehaviour implements IRateBlocker.
        RateControl.Initialize(_config, blocker: this);
    }

    // Call these from your game code to keep the state up to date.
    public void StartTutorial()  => _tutorialActive = true;
    public void FinishTutorial() => _tutorialActive = false;
    public void OpenModal()      => _openModals++;
    public void CloseModal()     => _openModals--;
}
```

If you omit `blocker`, the default implementation always returns `true` (never blocks).

---

### IRateVersionProvider — control when "new version" resets the prompt

**Problem:** When a player taps "No Thanks" or "Rate Now", Rate Control sets a flag so it never bothers them again. That's correct — but if you ship a major update, you may want to ask again. The package handles this automatically: if the stored version doesn't match the current version, the "don't ask" flag is cleared.

By default it reads `Application.version` (the value in **Project Settings → Player → Version**). That's fine for most games, but if your game uses a separate marketing version string that differs from the Unity build version, the comparison will fire at the wrong time.

**Solution:** Implement `IRateVersionProvider` to return exactly the string you want to compare between sessions.

```csharp
// Simple class — no MonoBehaviour needed.
public class MarketingVersionProvider : IRateVersionProvider
{
    // Return whatever version string your game considers a "meaningful upgrade".
    public string GetCurrentVersion() => MyGame.MarketingVersion; // e.g. "2.0"
}

// Pass a new instance to Initialize.
RateControl.Initialize(_config, version: new MarketingVersionProvider());
```

If you omit `version`, the default reads `Application.version`.

---

### Using both at once

All parameters are independent and optional — combine freely:

```csharp
RateControl.Initialize(
    _config,
    blocker:  this,                          // IRateBlocker
    version:  new MarketingVersionProvider() // IRateVersionProvider
);
```

### IRateAnalytics — measure the funnel

Every step is reported: `rate_prompt_queued`, `_shown`, `_rated`, `_later`, `_declined` and
`_session_skipped`. Subscribe to the event, or implement `IRateAnalytics` on a MonoBehaviour
(auto-discovered) or pass it to `Initialize(analytics:)`:

```csharp
RateControl.OnAnalyticsEvent += e =>
    MyAnalytics.Track(e.EventName, ("scene", e.Scene), ("shows", e.ShowCount), ("version", e.AppVersion));
```

With **Sentry for Unity 4.10+** installed, each step is also added as a Sentry breadcrumb automatically.

### Cloud save

The state is one JSON value in PlayerPrefs (`{StorageKeyPrefix}.State`). To keep the player's choice across
devices and reinstalls, upload it when it changes and merge the downloaded copy back:

```csharp
RateControl.OnStateChanged += json => MyCloudSave.Put("rate", json);
// after downloading:
RateControl.ImportState(MyCloudSave.Get("rate")); // merges: max counters, "don't ask" wins, later cooldown wins
```

---

## In-Game Debug & QA Overlay

`RateControl` includes a full in-game runtime debug overlay (`RateDebugOverlay`) to inspect live state and test prompting logic in Play Mode and Development Builds.

It is a page of the shared Wagenheimer debug overlay and needs the optional `com.wagenheimer.debugkit` package
(Package Manager > Add package from git URL: `https://github.com/wagenheimer/UnityDebugKit.git#v1.0.0`).
Without it RateControl works normally, just with no overlay.

### Features
- **Diagnostics & Status**: Inspects current eligibility (`Eligible`, `Suppressed`, `Blocked`), active scene blacklist status, `IRateBlocker` evaluation, `DontAsk` state, and remaining cooldown time for "Remind Me Later".
- **Counters & Thresholds**: Live progress of `EventCount` vs `EventsPerPrompt`, `StartCount` vs threshold, and `ShowCount`.
- **Simulation Actions**:
  - `Log Event (+1)`: Simulates game progress events.
  - `Log Start (+1)`: Simulates application launches.
  - `Force Show Prompt`: Immediately displays the dialog, bypassing blockers, scene blacklist, and thresholds.
  - `Clear Remind Cooldown`: Resets the countdown so the prompt can trigger again right away.
  - `Simulate Actions`: Test "Rate Now", "Remind Later", and "No Thanks" flows without leaving the editor.
  - `Reset All State`: Wipes PlayerPrefs keys for clean-slate testing.
- **Store & Platform Info**: Inspects detected runtime platform, installer name, package identifiers, and includes test buttons for `RateNow()` and `ShowMoreGames()`.
- **Live Event Log**: Displays an ongoing log of fired events (`OnPromptRequested`, `OnUserRated`, etc.).

### How to use
- **Hotkey**: Press **`F9`** in Play Mode to toggle the **Rate Control** page.
- **On-Screen Button**: Tap the floating **`DEBUG`** button and pick **Rate Control**.
- **Auto-attach**: The overlay is controlled by **`EnableDebugOverlay`** in `RateConfig` (default: **on**) and only attaches in the Unity Editor and Development Builds — never in release builds.
  - Toggle via the `RateConfig` inspector (**Debug & QA** section) or the **Live QA & Tester** tab in the Dashboard.
  - Or in code: `RateDebugOverlay.CreateOverlay();`

---

### Hiding every Wagenheimer debug overlay at once

For screenshots, trailers or store captures, **Tools ▸ Wagenheimer ▸ Debug Overlays** (Package Hub) turns off
every Wagenheimer overlay together:

- **Hide All Debug Overlays**: hides them in Play Mode right away (PlayerPrefs key `Wagenheimer.DebugOverlays.Hidden` = 1);
  untick it and they come back. Game code can do the same with `Wagenheimer.DebugKit.DebugKit.SetHidden(true)`, also in a development build.
- **Strip From Builds (current platform)**: adds the `WAGENHEIMER_NO_DEBUG_OVERLAYS` scripting define, so no overlay is created
  at all, in the Editor or in builds.

Without Package Hub, set that key or define yourself. This overlay's own settings keep working; the shared switch only adds an "off".

## Central Dashboard & Diagnostic Suite

Open the central UI Toolkit dashboard via **`Tools > Wagenheimer > Rate Control > Dashboard...`**.

The dashboard includes 5 integrated workspaces:
- **Setup & Diagnostics**: Comprehensive quality gates inspecting active platform store IDs, `RateConfig` resource location, dialog prefab bindings, code integration scans, and release readiness.
- **Live QA & Tester**: Live PlayerPrefs inspector, readiness progress bars, interactive simulation actions (`Force Show Prompt`, `+1 Event`, `+1 Start`, `Clear Cooldown`), and debug overlay toggle.
- **Configuration**: Active `RateConfig` summary, thresholds, and cross-platform distribution channels.
- **Documentation**: Embedded setup guide with one-click copyable API snippets.
- **About & Updates**: Package metadata and direct update checks via `PackageHub`.

---

## Migrating from the legacy in-house RateControl

Open **Tools ▸ Wagenheimer ▸ Rate Control ▸ Legacy Migration Assistant...** (the Dashboard and Setup windows show a banner when legacy traces exist). Every check is listed, passed ones included, grouped by area:

| Area | What is checked | Automatic fix |
|---|---|---|
| RateConfig | exists in `Resources/`, AutoInitialize, unique PlayerPrefs prefix, legacy thresholds, splash/loading scenes blacklisted, legacy player progress import | create/move the asset, copy `EventsToShow`/`StartsToShow*`/`LevelsToIgnore`, set the flags |
| Rate Dialog | `formRate` inherits `RateDialog`, `DialogPrefab` wired (broken references detected), buttons call existing methods | upgrades the script **in place** (keeps sounds, tweens, localization and the game's dialog system), wires the prefab |
| Scenes & Prefabs | legacy `RateControl`/bootstrap components (even as Missing Script) and copies of the dialog in **Main** or any scene/prefab | removes them (YAML-level, safe for open scenes) |
| Code Call Sites | `RateControl.instance.*`, `RateNowNative*`, `FindObjectOfType<RateControl>`, references to `formRate`, missing `using Wagenheimer.RateControl;` | rewrites every safe mapping and adds the `using` |
| Runtime Integration | a canvas for the dialog, the game's version number, an `IRateBlocker` | none: generates the exact code to add |
| Legacy Files | old `RateControl.cs`, `RateControlBootstrap.cs` | deletes them once nothing depends on them |

**Fix Everything Automatically** runs the fixes in a safe order, backs up every file to `Library/RateControlMigration/Backup/`, and resumes on its own after Unity recompiles. Whatever is left becomes a precise brief (files, lines, current code, expected result): **Copy AI Instructions** or **Save RATECONTROL_MIGRATION_TODO.md**.

With `RateConfig.AutoDiscoverServices` (default on) you only need to implement the interfaces on your persistent main manager; no `Initialize()` call or scene component:

```csharp
public class Main : MainBase, IRateBlocker, IRateCanvasProvider, IRateVersionProvider
{
    public bool CanShowRate() => !Dialogs.IsThereAnyVisible;
    public Transform GetDialogParent() => Canvas.transform;
    public string GetCurrentVersion() => Config.GameVersion.GameVersionAsText;
}
```

## Editor Menu Reference

All commands are grouped under **`Tools > Wagenheimer > Rate Control`**:

| Menu Item | Description |
|---|---|
| **Dashboard...** | Opens the unified UI Toolkit dashboard. |
| **Setup & Diagnostics...** | Opens the Dashboard directly to the Diagnostics tab. |
| **Live QA & Testing...** | Opens the Dashboard directly to the QA & Testing tab. |
| **Configuration...** | Opens the Dashboard directly to the Configuration tab. |
| **Documentation & Guide** | Opens the Dashboard directly to the Documentation tab. |
| **Legacy Migration Assistant...** | Scans and migrates the legacy in-house RateControl (see below). |
| **Quick Actions > Create Rate Config Asset** | Creates a new `RateConfig` ScriptableObject asset. |
| **Quick Actions > Create Default Dialog Prefab** | Generates the default Canvas `RateDialog` prefab. |
| **Quick Actions > Reset Saved State (PlayerPrefs)** | Clears all PlayerPrefs keys for testing. |
| **Quick Actions > Migrate Legacy RateControl...** | Opens the Legacy Migration Assistant. |
| **Check for Updates...** | Opens PackageHub to check for new releases. |

---

## License

MIT — see [LICENSE](LICENSE).

---

### Wagenheimer Unity ecosystem

[Package Hub](https://github.com/wagenheimer/UnityPackageHub) ·
[Unity Utils](https://github.com/wagenheimer/UnityUtils) ·
[Build Pipeline](https://github.com/wagenheimer/UnityBuildPipeline) ·
[Cloud Save](https://github.com/wagenheimer/UnityCloudSave) ·
[Rate Control](https://github.com/wagenheimer/UnityRateControl) ·
[IAP Helper](https://github.com/wagenheimer/UnityIAPHelper) ·
[LevelPlay Helper](https://github.com/wagenheimer/UnityLevelPlayHelper) ·
[Native Social](https://github.com/wagenheimer/UnityNativeSocial) ·
[Rewired Helper](https://github.com/wagenheimer/RewiredHelper) ·
[Timeline Typewriter](https://github.com/wagenheimer/UnityTimelineTypewriter) ·
[Tk2d Porter](https://github.com/wagenheimer/UnityTk2dPorter) ·
[Tracking](https://github.com/wagenheimer/UnityTracking) ·
[I2 Localization](https://github.com/wagenheimer/UnityI2Localization)

Explore every project at **[wagenheimer.com/opensource](https://wagenheimer.com/opensource)**.
