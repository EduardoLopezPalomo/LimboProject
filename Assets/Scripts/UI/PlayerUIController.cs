using System;
using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerUIController : MonoBehaviour
{
    public GameObject playerUI;
    public GameObject PauseMenu;
    public GameObject AblityMenu;
    public GameObject OptionsMenu;
    public GameObject DeathMenu;
    public float TotalVolumeDB = -6f;
    public float DurationMusicFade = 2f;

    private PlayerInput playerInput;
    private MenuNavigation optionsMenuNavigation;

    // T-086: one coordinator for map/diary transitions and the input paths that
    // must remain reachable while the diary owns the UI action map.
    private MapToggle mapToggle;
    private InputAction openMapAction;
    private InputAction uiCancelAction;
    private InputAction uiBackAction;
    private bool openMapEnabledForDiary;
    private bool screenSwitchPending;

    // T-013: SoundMixerManager is not on this object - it arrives on the GlobalManager prefab - so it is null in
    // any scene that does not carry that prefab, and during the frames before its Awake has run. This class used
    // to dereference it four times, which turned a pause keypress into a NullReferenceException in exactly the
    // menu the player is trying to reach. See FadePauseVolume for what happens instead.
    private bool warnedMissingMixer;

    // T-056: one line per missing reference for the rest of the scene, not one per keypress - the same shape as
    // warnedMissingMixer, for the same reason: a path that cannot work runs again on every press of the button.
    private readonly HashSet<string> warnedReferences = new HashSet<string>(StringComparer.Ordinal);

    private void Awake()
    {
        playerInput = GetComponent<PlayerInput>();
        mapToggle = FindFirstObjectByType<MapToggle>();

        if (playerInput == null || playerInput.actions == null) return;

        openMapAction = playerInput.actions.FindAction("Player/OpenMap");
        uiCancelAction = playerInput.actions.FindAction("UI/Cancel");
        uiBackAction = playerInput.actions.FindAction("UI/Back");

        if (openMapAction != null) openMapAction.performed += OnOpenMapAction;
        if (uiCancelAction != null) uiCancelAction.performed += OnUICancel;
        if (uiBackAction != null) uiBackAction.performed += OnUIBack;
    }

    private void Start()
    {
        // T-056: say what is missing while the scene loads, instead of leaving it to be discovered as a dead
        // keypress minutes later. These five slots plus the PlayerInput component are everything this class
        // touches and nothing else in the project ever looked at them: Assets/Characters/Player.prefab ships all
        // five empty on purpose and every playable scene fills them in on its own Player instance, so a copied
        // scene, a deleted HUD canvas or the wrong prefab dropped into a slot was a silent, scene-wide break.
        // HasSlot IS the audit here (its return value is not what these five calls are for) and WarnMissing
        // prints each reference once, so a fully wired scene - all eight built ones are - still prints nothing.
        HasSlot("playerUI", playerUI);
        HasSlot("PauseMenu", PauseMenu);
        HasSlot("AblityMenu", AblityMenu);
        HasSlot("OptionsMenu", OptionsMenu);
        HasSlot("DeathMenu", DeathMenu);
        if (playerInput == null)
            WarnMissing("the PlayerInput component on this GameObject",
                "there is nothing to switch the action map on and the player keeps driving the game while a menu is open");

        if (PauseMenu)
        {
            PauseMenu menu = PauseMenu.GetComponent<PauseMenu>();
            // T-056: the guard here tested the SLOT and then dereferenced the COMPONENT, so a PauseMenu slot
            // pointing at a GameObject without the PauseMenu script threw on the first statement of Start() and
            // took the options-menu wiring below it down with it.
            if (menu) menu.player = gameObject;
            else WarnMissing("the PauseMenu script on \"" + PauseMenu.name + "\"",
                "the pause menu's own buttons have no player to save or to hand back");
        }

        if (OptionsMenu)
        {
            optionsMenuNavigation = OptionsMenu.GetComponent<MenuNavigation>();
            if (optionsMenuNavigation == null)
                WarnMissing("the MenuNavigation script on \"" + OptionsMenu.name + "\"",
                    "the back button inside the options menu does nothing");
        }

        // T-075: hand the four menu panels to the cursor authority so opening ANY of them releases
        // the hardware mouse. The authority polls activeInHierarchy, so GoBack, the options-over-pause
        // swap, the death path and the guarded restores above need no cursor code of their own -
        // panel state IS the signal, and no path can forget to release.
        UiCursorController cursor = GetComponent<UiCursorController>();
        if (cursor != null)
        {
            RegisterPanelWithCursor(cursor, UiCursorController.CursorOwner.PauseMenu, PauseMenu);
            RegisterPanelWithCursor(cursor, UiCursorController.CursorOwner.AbilityMenu, AblityMenu);
            RegisterPanelWithCursor(cursor, UiCursorController.CursorOwner.OptionsMenu, OptionsMenu);
            RegisterPanelWithCursor(cursor, UiCursorController.CursorOwner.DeathMenu, DeathMenu);
        }
        else
            WarnMissing("the UiCursorController component on this GameObject",
                "menus cannot release the mouse cursor, so every panel stays keyboard/gamepad-only (T-075)");
    }

    /// <summary>T-075: registration is per non-null slot - a scene that ships without one of the four
    /// (the audit above names it) simply does not register that screen, and the authority's gameplay
    /// state stays in charge for it.</summary>
    private static void RegisterPanelWithCursor(UiCursorController cursor, string holder, GameObject panel)
    {
        if (panel != null) cursor.RegisterPanel(holder, panel);
    }

    public void PressStartButton()
    {
        if (screenSwitchPending) return;

        if (IsDiaryOpen)
        {
            OnBackMenu();
            return;
        }

        if (IsMapOpenOrBusy())
        {
            GetMapToggle().ToggleMap();
            return;
        }

        var ready = HasSlot("playerUI", playerUI);
        ready &= HasSlot("PauseMenu", PauseMenu);
        ready &= HasSlot("AblityMenu", AblityMenu);
        if (!ready) return;

        playerUI.SetActive(false);
        PauseMenu.SetActive(true);
        SwitchActionMap("UI");
        TimeEffectsManager.PauseGame(TimeEffectsManager.PauseOwner.PauseMenu);

        FadePauseVolume(TotalVolumeDB);
    }

    public void PressAbilityMenuButton()
    {
        if (screenSwitchPending) return;

        if (IsDiaryOpen)
        {
            OnBackMenu();
            return;
        }

        if (PauseMenu != null && PauseMenu.activeSelf) return;

        MapToggle map = GetMapToggle();
        if (map != null && (map.IsBigMapOpen || map.IsBusy))
        {
            screenSwitchPending = true;
            StartCoroutine(SwitchToDiaryAfterMap(map));
            return;
        }

        OpenDiaryNow();
    }

    public void OnBackMenu()
    {
        if (IsDiaryOpen)
        {
            RestoreFrom(AblityMenu);
            return;
        }

        MapToggle map = GetMapToggle();
        if (map != null && (map.IsBigMapOpen || map.IsBusy))
        {
            map.ToggleMap();
            return;
        }

        if (PauseMenu != null && PauseMenu.activeSelf)
        {
            RestoreFrom(PauseMenu);
            return;
        }

        if (OptionsMenu != null && OptionsMenu.activeSelf)
        {
            if (optionsMenuNavigation == null) return;
            optionsMenuNavigation.GoBack();
        }
    }

    /// <summary>
    /// Shows the death screen and hands controls to the menu. Called from EXACTLY ONE place in the whole
    /// project, and it is not code: the AnimationEvent string "ShowDeathMenu" at 0.5 s inside
    /// Assets/Animations/Other/PlayerDeath.anim.
    ///
    /// FRAGILITY - read before touching either side of this wiring (tracked as T-011, open):
    /// Unity delivers animation events by method NAME via SendMessage, and this clip's events carry
    /// messageOptions 0, so renaming or moving this method, deleting or re-timing the event, or reimporting
    /// a replacement death clip does NOT fail to compile and does NOT log. The player dies and the screen
    /// never appears, in silence. The twin event at 0.7 s ("InputAfterDeath") is worse: it lands in the
    /// read-only ThirdPersonController and is the only thing that frees movement after death, so a broken
    /// clip strands the death menu AND the controls together.
    /// There is no backstop yet - T-011 proposes a watchdog in PlayerHealthResponse.DeathBehavior.
    /// DO NOT RENAME this method without editing PlayerDeath.anim in the same change, and treat the clip's
    /// event names as part of this class's public API even though no compiler can see it.
    ///
    /// T-056: the single string caller is also why the throw this used to allow is invisible: nothing to
    /// press again, no stack trace anyone reads, just a player who is dead with no death screen and -
    /// because the action map switch sat BELOW the throw - no switch either. The two statements now stand
    /// on their own.
    /// </summary>
    public void ShowDeathMenu()
    {
        if (HasSlot("DeathMenu", DeathMenu)) DeathMenu.SetActive(true);
        SwitchActionMap("UI");
    }

    /// <summary>
    /// T-056: the two "back" branches were the same four statements written out twice, and those copies are where
    /// the unguarded dereferences lived. The order is the original one, so a fully wired scene behaves exactly as
    /// before; a missing reference now costs that one statement and its warning, never the resume - the game is
    /// never left paused behind a panel that was already closed.
    /// </summary>
    private void RestoreFrom(GameObject panel)
    {
        DisableOpenMapForDiary();

        if (HasSlot("playerUI", playerUI)) playerUI.SetActive(true);
        panel.SetActive(false);
        SwitchActionMap("Player");
        TimeEffectsManager.ResumeGame(panel == AblityMenu
            ? TimeEffectsManager.PauseOwner.AbilityMenu
            : TimeEffectsManager.PauseOwner.PauseMenu);

        FadePauseVolume(0f);
    }

    /// <summary>
    /// T-056: the action map switch is the statement the player feels most and the one that cannot be recovered
    /// from at this level - with no PlayerInput there is nothing to switch, and a player with no PlayerInput is
    /// already broken. Skipping it lets the caller finish the statements that still work, where the old code threw
    /// and abandoned them: PressStartButton threw before pausing the game, ShowDeathMenu threw before handing the
    /// controls over. It still names the reference once, so this is no path in the class that fails in silence;
    /// the key matches the one the Start audit uses, so a scene missing the component is one line, not four.
    /// </summary>
    private void SwitchActionMap(string mapName)
    {
        if (playerInput == null)
        {
            WarnMissing("the PlayerInput component on this GameObject",
                "there is nothing to switch the action map on, leaving player and menu on the same controls");
            return;
        }
        playerInput.SwitchCurrentActionMap(mapName);
    }

    /// <summary>
    /// T-056: true when the slot is filled; false, once and by name, when it is not. These five slots are set on
    /// the Player instance of each scene (the prefab leaves them empty), so the usual way one goes missing is a
    /// copied scene or a deleted HUD canvas, and Unity reports neither of those.
    /// </summary>
    private bool HasSlot(string slot, GameObject value)
    {
        if (value != null) return true;
        WarnMissing("the " + slot + " slot on this component", "the menu path that needs it is skipped");
        return false;
    }

    /// <summary>
    /// T-056: the second family of bare dereferences in this file, found while T-013 removed the first. These are
    /// not managers a scene might not carry - they are this component's own five slots and its own GetComponent
    /// results, and no validator covered any of them, so a wrong reference was a NullReferenceException instead
    /// of a name. One line per reference per scene naming the reference, what it was needed for and where it is
    /// set: the loud-once version of Working Agreement 4 for a component that is queried once per keypress.
    /// </summary>
    private void WarnMissing(string reference, string impact)
    {
        if (!warnedReferences.Add(reference)) return;
        Debug.LogWarning("PlayerUIController on " + name + ": " + reference + " is not available, so " + impact
            + ". These are set per scene on the Player instance, not in Assets/Characters/Player.prefab.", this);
    }

    /// <summary>
    /// T-013: the one place this class touches the audio mixer. The fade is cosmetic, so a scene without
    /// SoundMixerManager skips the fade and the menu transition continues - the old direct call threw instead, and
    /// because it sat last in each method it threw after the panel was already swapped, leaving the game paused
    /// with the UI half changed. Warned once (see warnedMissingMixer) rather than once per keypress.
    /// </summary>
    private void FadePauseVolume(float targetDb)
    {
        SoundMixerManager mixer = SoundMixerManager.instance;
        if (mixer == null)
        {
            if (!warnedMissingMixer)
            {
                warnedMissingMixer = true;
                Debug.LogWarning("PlayerUIController: no SoundMixerManager in this scene (it arrives on the "
                    + "GlobalManager prefab), so the pause music fade is skipped. The menus still open and close.",
                    this);
            }
            return;
        }

        mixer.FadeVolumeToTarget(MixerNames.pausedVolume, targetDb, DurationMusicFade);
    }



    public bool IsDiaryOpen => AblityMenu != null && AblityMenu.activeInHierarchy;

    private void OnDestroy()
    {
        if (openMapAction != null) openMapAction.performed -= OnOpenMapAction;
        if (uiCancelAction != null) uiCancelAction.performed -= OnUICancel;
        if (uiBackAction != null) uiBackAction.performed -= OnUIBack;
        DisableOpenMapForDiary();
    }

    private void OnOpenMapAction(InputAction.CallbackContext context)
    {
        if (context.performed && IsDiaryOpen) RequestMap();
    }

    private void OnUICancel(InputAction.CallbackContext context)
    {
        if (context.performed) OnBackMenu();
    }

    private void OnUIBack(InputAction.CallbackContext context)
    {
        if (!context.performed) return;

        // Keyboard B also requests the diary through Player/AbilityMenu.
        // While the map is up, only gamepad East takes this path; in the diary
        // both keyboard B and gamepad East use the same complete close path.
        if (IsDiaryOpen || (IsMapOpenOrBusy() && context.control != null && context.control.device is Gamepad))
            OnBackMenu();
    }

    private MapToggle GetMapToggle()
    {
        if (mapToggle == null) mapToggle = FindFirstObjectByType<MapToggle>();
        return mapToggle;
    }

    private bool IsMapOpenOrBusy()
    {
        MapToggle map = GetMapToggle();
        return map != null && (map.IsBigMapOpen || map.IsBusy);
    }

    private void EnableOpenMapForDiary()
    {
        if (openMapAction == null || openMapEnabledForDiary || openMapAction.enabled) return;
        openMapAction.Enable();
        openMapEnabledForDiary = true;
    }

    private void DisableOpenMapForDiary()
    {
        if (!openMapEnabledForDiary || openMapAction == null) return;
        openMapAction.Disable();
        openMapEnabledForDiary = false;
    }

    private void OpenDiaryNow()
    {
        var ready = HasSlot("playerUI", playerUI);
        ready &= HasSlot("PauseMenu", PauseMenu);
        ready &= HasSlot("AblityMenu", AblityMenu);
        ready &= HasSlot("OptionsMenu", OptionsMenu);
        if (!ready) return;
        if (PauseMenu.activeSelf) return;

        playerUI.SetActive(false);
        AblityMenu.SetActive(true);
        SwitchActionMap("UI");
        EnableOpenMapForDiary();
        TimeEffectsManager.PauseGame(TimeEffectsManager.PauseOwner.AbilityMenu);
        FadePauseVolume(TotalVolumeDB);
    }

    public void RequestMap()
    {
        if (screenSwitchPending) return;

        MapToggle map = GetMapToggle();
        if (map == null) return;

        if (!IsDiaryOpen)
        {
            map.ToggleMap();
            return;
        }

        screenSwitchPending = true;
        StartCoroutine(SwitchToMapAfterDiary(map));
    }

    private IEnumerator SwitchToDiaryAfterMap(MapToggle map)
    {
        float started = Time.unscaledTime;
        while (map.IsBusy && Time.unscaledTime - started < 10f) yield return null;

        if (map.IsBigMapOpen) map.ToggleMap();

        while ((map.IsBusy || map.IsBigMapOpen) && Time.unscaledTime - started < 10f) yield return null;

        screenSwitchPending = false;
        if (map.IsBusy || map.IsBigMapOpen)
        {
            Debug.LogWarning("T-086: the map did not finish closing, so the diary was not opened.", this);
            yield break;
        }

        OpenDiaryNow();
    }

    private IEnumerator SwitchToMapAfterDiary(MapToggle map)
    {
        OnBackMenu();
        yield return null;

        screenSwitchPending = false;
        if (!IsDiaryOpen && !map.IsBusy && !map.IsBigMapOpen)
            map.ToggleMap();
    }
}
