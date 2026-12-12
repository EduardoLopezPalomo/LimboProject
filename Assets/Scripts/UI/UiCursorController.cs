using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using StarterAssets;

/// <summary>
/// The ONE owner of the hardware cursor during gameplay (T-075, design request 2026-12-09).
///
/// WHY THIS CLASS EXISTS
/// Cursor state had three writers and no owner. StarterAssetsInputs re-locked the cursor on every
/// OnApplicationFocus (cursorLocked = true on the Player prefab), ControlCursor hid + locked at Start
/// and showed on a LEGACY Input Escape in three scenes, and no menu open/close path touched the
/// cursor at all - so pause, inventory, death and the big map all opened with the hardware cursor
/// still locked and invisible, and nothing could be clicked with the mouse even though the
/// EventSystem's InputSystemUIInputModule and the UI map's mouse bindings were already wired
/// (measured 12/09/2026: T-075's evidence tables). This component is the owner: in gameplay scenes
/// it is the only code that writes Cursor.visible / Cursor.lockState.
///
/// HOW IT WORKS - state derived from panels, not from events
/// Every screen that needs the mouse REGISTERS its root GameObject once (PlayerUIController
/// registers the four menu panels, DialogueUI the dialogue panel, MapToggle bigRoot). Each frame the
/// authority asks "is any registered panel activeInHierarchy?" and writes the cursor to match: a
/// panel up = visible + unlocked, none = locked + hidden. Deriving state from what is on screen
/// instead of pairing acquire/release calls is the lesson of T-001 (InputController): hand-paired
/// calls strand state when one path forgets its release, and here there are more paths than pairs -
/// MenuNavigation.GoBack, the map watchdog's ApplyState, options-over-pause, animation events.
/// Polling a handful of activeInHierarchy bools is the cheap, unfakeable answer, and writes happen
/// only when the screen state flips (the T-046 write-only-on-change pattern).
///
/// FOCUS (D-12 Q2=B, answered 11/17/2026)
/// OnApplicationFocus re-asserts the cursor FROM THE PANELS, so an open menu wins over the focus
/// re-lock, and StarterAssetsInputs routes its own focus handler here instead of writing the lock
/// itself. The rule D-12 prescribed verbatim: "re-assert the cursor from the map's own open state on
/// focus gained, so the map wins while it is up and everybody else wins when it is not."
///
/// RESIDUAL LOOK (D-12 Q1's symptom)
/// ThirdPersonController.CameraRotation applies _input.look every LateUpdate, does NOT scale mouse
/// look by deltaTime, and StarterAssetsInputs.look is never reset - a mouse flick just before a menu
/// opened kept swinging the camera behind the paused world. On every transition INTO a UI-open state
/// the authority zeroes look once, the discipline MapToggle.SetLookLocked already applies for the
/// map. The authority deliberately does NOT touch cursorInputForLook: MapToggle owns that gate, and
/// two writers on one field is the fight D-12 warned about.
///
/// PLACEMENT
/// On the Player root, beside InputController and StarterAssetsInputs, so every gameplay scene
/// carries it with no per-scene wiring. Menu-only scenes carry no player and no authority - there the
/// cursor is Unity's default (visible), which is why those screens are already mouse-usable.
/// </summary>
public class UiCursorController : MonoBehaviour
{
    /// <summary>
    /// Holders are the screens, named exactly like the slots that register them - the same
    /// convention InputController.LockOwner uses for ability and system locks, so a log line or a
    /// debugger watch reads as the screen that owns the cursor right now.
    /// </summary>
    public static class CursorOwner
    {
        public const string PauseMenu = "PauseMenu";
        public const string AbilityMenu = "AbilityMenu";
        public const string OptionsMenu = "OptionsMenu";
        public const string DeathMenu = "DeathMenu";
        public const string Dialogue = "Dialogue";
        public const string BigMap = "BigMap";
        /// <summary>The teleport confirmation popup (PopUpUI, which registers itself in OnEnable -
        /// 2026-12-10: it shipped dead to the mouse because it was never a registered panel).</summary>
        public const string TeleportPopup = "TeleportPopup";
        /// <summary>The tutorial modal panels (TutorialTrigger registers the four TutorialPanels when
        /// a zone opens - T-077: frozen confirm-to-read, mouse-clickable like the teleport popup).</summary>
        public const string Tutorial = "Tutorial";
    }

    private struct PanelEntry
    {
        public string holder;
        public GameObject panel;
    }

    private readonly List<PanelEntry> panels = new List<PanelEntry>();

    // The last state actually written, and whether anything has been written yet. This guard is what
    // lets Update poll every frame for free: a write happens only when the screen state flips.
    private bool applied;
    private bool cursorShown;

    // T-085: the residual-look zero rides the PANEL transition, not the cursor transition, so a
    // gamepad screen-open (cursor deliberately hidden) still zeroes it; the scheme lookup is cached
    // like the inputs lookup below.
    private bool panelUpLast;
    private PlayerInput playerInput;
    private bool playerInputLookupAttempted;

    private StarterAssetsInputs playerInputs;
    private bool inputsLookupAttempted;
    private bool warnedNoInputs;

    /// <summary>True while a registered panel owns the screen and the cursor is shown.</summary>
    public bool IsUiCursorShown => cursorShown;

    /// <summary>
    /// Registers a screen root with the authority. Idempotent per (holder, panel) pair, so a
    /// registrar that re-registers on re-enable cannot corrupt the set. A destroyed or never-assigned
    /// panel reads as "not up" forever and is skipped - the entry costs nothing, and the authority
    /// dies with the player at scene unload, so entries cannot leak across scenes.
    /// </summary>
    public void RegisterPanel(string holder, GameObject panel)
    {
        if (string.IsNullOrEmpty(holder))
        {
            Debug.LogError($"{name} was asked to register a panel under an empty holder name, which could never be told apart from another screen's. Pass the screen's name from CursorOwner.", this);
            return;
        }

        for (int i = 0; i < panels.Count; i++)
            if (panels[i].holder == holder && panels[i].panel == panel) return;

        panels.Add(new PanelEntry { holder = holder, panel = panel });
    }

    /// <summary>
    /// Removes a (holder, panel) entry - the mirror of RegisterPanel. Added for T-077: the
    /// tutorial modal registers its panels only while the freeze is up, because the authority
    /// shows the cursor for ANY registered panel that is activeInHierarchy, and the tutorial's
    /// passive re-entry mode keeps the panels visible without the modal - there the cursor must
    /// stay gameplay-locked. Idempotent: an absent entry is a no-op.
    /// </summary>
    public void UnregisterPanel(string holder, GameObject panel)
    {
        for (int i = panels.Count - 1; i >= 0; i--)
        {
            if (panels[i].holder == holder && panels[i].panel == panel) panels.RemoveAt(i);
        }
    }

    private void OnEnable()
    {
        // Edit mode keeps its own cursor: this component writes none outside Play mode. (OnEnable runs
        // for scene objects in the editor; Update does not.)
        if (!Application.isPlaying) return;

        // Re-establish on every enable (scene load, teleport). Registrants usually register after this
        // runs - they register in their own Awake/Start - so the first frames evaluate to the gameplay
        // state and the first Update after registration corrects it. One frame at worst, and a state
        // nobody can see flicker because the write guard below only fires on a flip.
        applied = false;
        ApplyFromPanels(force: false);
    }

    private void Update()
    {
        ApplyFromPanels(force: false);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        // D-12's focus trap: the re-assert must be FORCED, not guarded. A rival (the legacy
        // StarterAssetsInputs handler on another platform path, or Unity itself) may have written the
        // lock between our last apply and this focus gain, and the cached "already correct" state
        // would skip exactly the write that fixes it.
        ReassertCursor();
    }

    /// <summary>
    /// Writes the cursor to match the registered panels right now, whatever the cache thinks. Public
    /// because StarterAssetsInputs routes its OnApplicationFocus here (T-075) and must not write the
    /// lock itself while an authority exists.
    /// </summary>
    public void ReassertCursor()
    {
        ApplyFromPanels(force: true);
    }

    private void ApplyFromPanels(bool force)
    {
        bool panelUp = AnyPanelActive();

        // T-085 (design feedback 12/12/2026): with a gamepad as the ACTIVE scheme the player never
        // touches the mouse, so opening a screen must NOT raise the cursor. The scheme auto-switches
        // on device use (T-080), so a gamepad player who reaches for the mouse flips the scheme and
        // the cursor appears on the next poll - the write guard below only fires on a flip. The
        // residual-look zero stays on the PANEL transition (D-12 Q1), scheme-independent.
        bool want = panelUp && !IsGamepadScheme();
        if (panelUp && !panelUpLast) ZeroResidualLook();
        panelUpLast = panelUp;

        if (applied && !force && want == cursorShown) return;

        cursorShown = want;
        applied = true;

        // UI open = the cursor is SHOWN and free; gameplay = hidden and locked. Locked hides the
        // cursor by itself, but the property must agree with the state: the first version of this
        // line had the polarity inverted, which play-mode probes caught as a free-floating
        // INVISIBLE cursor with any menu open - worse than either intended state.
        Cursor.visible = want;
        Cursor.lockState = want ? CursorLockMode.None : CursorLockMode.Locked;
    }

    /// <summary>
    /// True when the active control scheme is a gamepad scheme - InputIconSwitcher's test (the
    /// scheme name contains "Gamepad"). A null scheme (a fresh player mid scene-load, T-080) reads
    /// as NOT gamepad, which keeps the old show-the-cursor behaviour for at most a frame.
    /// </summary>
    private bool IsGamepadScheme()
    {
        if (playerInput == null && !playerInputLookupAttempted)
        {
            playerInputLookupAttempted = true;
            playerInput = GetComponent<PlayerInput>();
            if (playerInput == null) playerInput = FindFirstObjectByType<PlayerInput>(FindObjectsInactive.Include);
        }
        return playerInput != null
            && playerInput.currentControlScheme != null
            && playerInput.currentControlScheme.Contains("Gamepad");
    }

    private bool AnyPanelActive()
    {
        for (int i = 0; i < panels.Count; i++)
        {
            GameObject panel = panels[i].panel;
            if (panel != null && panel.activeInHierarchy) return true;
        }
        return false;
    }

    /// <summary>
    /// The D-12 Q1 symptom guard, resolved once and warned once (the MapToggle lookup pattern): the
    /// cursor itself works without this - only the residual camera swing does not.
    /// </summary>
    private void ZeroResidualLook()
    {
        if (playerInputs == null && !inputsLookupAttempted)
        {
            inputsLookupAttempted = true;
            playerInputs = FindFirstObjectByType<StarterAssetsInputs>();

            if (playerInputs == null && !warnedNoInputs)
            {
                warnedNoInputs = true;
                Debug.LogWarning($"{name} found no StarterAssetsInputs in the scene, so a mouse flick just before a menu opened cannot be zeroed and ThirdPersonController keeps applying the residual look value behind the paused world (the D-12 Q1 symptom). The cursor itself still works.", this);
            }
        }

        if (playerInputs != null) playerInputs.look = Vector2.zero;
    }
}