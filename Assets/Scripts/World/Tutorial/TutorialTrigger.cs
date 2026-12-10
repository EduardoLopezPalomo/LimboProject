using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// T-077 (design request 2026-12-10, third revision): a tutorial zone over the UI system's own
/// panels, with the three behaviours the design team asked for:
///
/// 1. SIMULTANEOUS panels - a zone with two contents shows BOTH at once (the layout was built
///    for it: the General panel's art sits screen-left, the Exception panel's screen-right).
/// 2. DELAYED open - the freeze + panels open openDelaySeconds after entering, because
///    FirstForest's spawn point sits inside a trigger and freezing during the loading fade-out
///    looked broken. Leaving during the delay cancels it, and the tutorial stays UNSEEN.
/// 3. LINGER + PASSIVE re-entry - the first visit freezes and shows everything; Continue only
///    RESUMES THE CLOCK - the panels stay until the player leaves the trigger. Re-entering shows
///    the panels passively (no freeze, no button, no cursor release) until they leave again.
///
/// Freeze: TimeEffectsManager PauseOwner.Tutorial (D-18 reference counting, never a raw
/// Time.timeScale write). Input lock: "UI" map while the modal is up (PopUpUI pattern). Cursor:
/// panels registered ONLY while the modal is up (passive mode must keep the gameplay cursor).
/// The serialized shape keeps tutorialContents/tutorialManager/player, so the nine FirstForest
/// instances need no rewiring; openDelaySeconds is new with a 2 s default.
///
/// Two modes per zone (TutorialMode): FrozenModal (above) and PassivePanel - the ORIGINAL
/// behaviour, a one-shot floating panel hidden on exit, with no freeze, no button and no input
/// lock. PassivePanel exists for a zone that overlaps a dialogue moment: TutorialTrigger-Next
/// contains the InternalDialogueTrigger monologue ("My head hurts..."), and a frozen modal with
/// a Continue button there competes with the very dialogue the tutorial teaches - the typewriter
/// stalls at timeScale 0 and Enter does double duty. That zone ships set to PassivePanel.
/// </summary>
public class TutorialTrigger : MonoBehaviour
{
    private enum ModalState { Idle, Pending, Open, Passive }

    /// <summary>FrozenModal: the delayed freeze + confirm-button behaviour. PassivePanel: the
    /// original one-shot floating panel (no freeze, no button, no input lock, no delay) for zones
    /// that overlap a dialogue moment.</summary>
    public enum TutorialMode { FrozenModal, PassivePanel }

    public List<TutorialContent> tutorialContents;
    public TutorialManager tutorialManager;
    public GameObject player;

    [Tooltip("FrozenModal: the delayed freeze + confirm-button behaviour (design request 12/10). PassivePanel: the ORIGINAL behaviour - a one-shot floating panel, hidden on exit, with no freeze, no button and no input lock. Use PassivePanel where a zone overlaps a dialogue moment: TutorialTrigger-Next contains the InternalDialogueTrigger monologue, and a frozen modal there competes with the dialogue the tutorial teaches (the typewriter stalls at timeScale 0 and Enter does double duty).")]
    [SerializeField] private TutorialMode mode = TutorialMode.FrozenModal;

    [Tooltip("Seconds after entering (scaled time) before the freeze + panels open. FirstForest's spawn sits inside a trigger, so the delay lets the loading fade-out finish first (design request 12/10). A paused world holds the delay - that is intended. Ignored in PassivePanel mode.")]
    [SerializeField] private float openDelaySeconds = 2f;

    /// <summary>While a modal is open no other zone may open one: the player is frozen and cannot
    /// walk into a second trigger, but a teleport could land inside one - a warning beats two
    /// triggers fighting over the clock and the confirm seam.</summary>
    private static TutorialTrigger activeModal;

    private bool alreadyTriggered = false;   // "seen": set when the first modal opens; re-entries go passive
    private ModalState state = ModalState.Idle;
    private float delayTimer;
    private readonly List<TutorialContent> usableContents = new List<TutorialContent>();
    private readonly List<TutorialContent> shown = new List<TutorialContent>();
    private PlayerInput modalPlayerInput;
    private UiCursorController cursorAuthority;
    private bool cursorLookupDone;
    // The gate captured at entry: OpenModal reuses THIS reference instead of a second
    // InterfaceManager.Instance read, which keeps the file at the one access the validator's
    // frozen singleton debt allows (P1.3). The showTutorial value is still read live at open.
    private InterfaceManager gateManager;

    private void OnTriggerEnter(Collider other)
    {
        if (other.gameObject != player) return;

        InterfaceManager manager = InterfaceManager.Instance;
        if (manager == null)
        {
            Debug.LogError(name + ": found no InterfaceManager, so the 'show tutorials' option cannot be read; this zone stays silent.", this);
            return;
        }
        if (!manager.showTutorial) return;
        gateManager = manager;   // the ONE InterfaceManager.Instance access in this file; OpenModal reuses it

        if (state != ModalState.Idle) return;   // pending, open or lingering: nothing to re-arm

        if (tutorialManager == null)
        {
            Debug.LogError(name + ": no TutorialManager assigned, so the panels cannot be shown.", this);
            return;
        }

        usableContents.Clear();
        if (tutorialContents != null)
        {
            foreach (var content in tutorialContents)
            {
                if (content != null && !string.IsNullOrWhiteSpace(content.tutorialDescription)) usableContents.Add(content);
            }
        }
        if (usableContents.Count == 0)
        {
            Debug.LogWarning(name + ": no usable tutorialContents (every tutorialDescription empty), nothing to show; the zone stays armed.", this);
            return;
        }

        if (mode == TutorialMode.PassivePanel)
        {
            // The original one-shot floating panel: no freeze, no button, no input lock, no delay.
            // Leaving hides it (OnTriggerExit -> Passive); it never shows again this scene run,
            // exactly like the pre-T-077 trigger.
            if (alreadyTriggered) return;
            ShowPanels();
            SetConfirmButtonsVisible(false);
            alreadyTriggered = true;
            state = ModalState.Passive;
            return;
        }

        if (alreadyTriggered)
        {
            // Passive re-entry (design request 12/10, third revision): the images only - no delay,
            // no freeze, no button, no cursor release. Leaving hides them again (OnTriggerExit).
            ShowPanels();
            SetConfirmButtonsVisible(false);
            state = ModalState.Passive;
            return;
        }

        // First visit: wait out the delay, then freeze and show everything at once.
        delayTimer = 0f;
        state = ModalState.Pending;
    }

    private void Update()
    {
        if (state != ModalState.Pending) return;

        delayTimer += Time.deltaTime;
        if (delayTimer >= openDelaySeconds) OpenModal();
    }


    /// <summary>
    /// The delayed open: gates re-checked (the option may have changed), the confirm seam
    /// subscribed, BOTH panels shown at once, buttons visible and the first selected, cursor
    /// registration for the modal only, input lock, and - deliberately last - the D-18 freeze.
    /// </summary>
    private void OpenModal()
    {
        InterfaceManager manager = gateManager;
        if (manager == null || !manager.showTutorial)
        {
            Debug.LogWarning(name + ": the delay elapsed but the tutorial gate is gone or 'show tutorials' is off; the zone went idle and the tutorial stays unseen.", this);
            state = ModalState.Idle;
            return;
        }
        if (activeModal != null)
        {
            Debug.LogWarning(name + ": '" + activeModal.name + "' already owns the tutorial modal, so this delayed open was dropped. Leave and re-enter to try again.", this);
            state = ModalState.Idle;
            return;
        }

        PlayerInput playerInput = player != null ? player.GetComponent<PlayerInput>() : null;
        if (playerInput == null)
        {
            Debug.LogError(name + ": the player object has no PlayerInput, so the action map cannot be locked while the tutorial is up.", this);
            state = ModalState.Idle;
            return;
        }

        modalPlayerInput = playerInput;
        activeModal = this;
        alreadyTriggered = true;
        state = ModalState.Open;

        TutorialConfirmButton.OnConfirm += OnConfirm;
        ShowPanels();
        SetConfirmButtonsVisible(true);
        RegisterPanelsWithCursorAuthority();
        SelectFirstConfirmButton();

        // The input lock: movement bindings live on the "Player" map (PopUpUI/DialogueUI pattern).
        playerInput.SwitchCurrentActionMap("UI");

        // The clock: the D-18 reference-counted push, deliberately last so a throw above cannot
        // strand a freeze this component then cannot pop.
        TimeEffectsManager.PauseGame(TimeEffectsManager.PauseOwner.Tutorial);
    }

    /// <summary>
    /// Continue: resumes the clock and releases the lock, but KEEPS the panels up until the
    /// player leaves the trigger (design request 12/10, third revision). The zone then sits in
    /// the passive state; a re-entry shows the panels without any of the modal machinery.
    /// </summary>
    private void OnConfirm()
    {
        if (state != ModalState.Open) return;

        TutorialConfirmButton.OnConfirm -= OnConfirm;
        if (activeModal == this) activeModal = null;
        ReleaseModalLocks();
        SetConfirmButtonsVisible(false);
        state = ModalState.Passive;
    }

    private void ReleaseModalLocks()
    {
        if (modalPlayerInput != null) modalPlayerInput.SwitchCurrentActionMap("Player");
        modalPlayerInput = null;

        UnregisterPanelsFromCursorAuthority();

        // The D-18 pop: releases the clock only when this was the last owner, and a pop without a
        // matching push is a documented no-op - safe even if nothing was pushed.
        TimeEffectsManager.ResumeGame(TimeEffectsManager.PauseOwner.Tutorial);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.gameObject != player) return;

        if (state == ModalState.Pending)
        {
            // Left during the delay: cancelled, and NOT seen - re-entering re-arms the full flow.
            state = ModalState.Idle;
        }
        else if (state == ModalState.Open)
        {
            // Teleported out mid-modal: release everything, hide the panels, do not linger.
            TutorialConfirmButton.OnConfirm -= OnConfirm;
            if (activeModal == this) activeModal = null;
            ReleaseModalLocks();
            HidePanels();
            state = ModalState.Idle;
        }
        else if (state == ModalState.Passive)
        {
            HidePanels();
            state = ModalState.Idle;
        }
    }

    private void OnDisable()
    {
        // A zone disabled - or its scene unloaded - while its modal is open must not strand the
        // clock. LevelLoader.ClearPauseOwners is the backstop; this is the prompt one.
        if (state == ModalState.Open)
        {
            TutorialConfirmButton.OnConfirm -= OnConfirm;
            if (activeModal == this) activeModal = null;
            ReleaseModalLocks();
            HidePanels();
        }
        else if (state == ModalState.Passive)
        {
            HidePanels();
        }
        state = ModalState.Idle;
    }

    private void ShowPanels()
    {
        shown.Clear();
        foreach (var content in usableContents)
        {
            tutorialManager.ShowTutorial(content.tutorialID, content.tutorialSprite, content.tutorialDescription);
            shown.Add(content);
        }
    }

    private void HidePanels()
    {
        SetConfirmButtonsVisible(false);
        if (tutorialManager != null)
        {
            foreach (var content in shown) tutorialManager.HideTutorial(content.tutorialID);
        }
        shown.Clear();
    }

    /// <summary>The passive mode shows the images WITHOUT the modal, so the dead buttons hide
    /// there; the modal mode shows them again for the click/Submit confirm.</summary>
    private void SetConfirmButtonsVisible(bool visible)
    {
        if (tutorialManager == null) return;
        foreach (var content in shown)
        {
            TutorialConfirmButton confirm = FindConfirmButton(content.tutorialID);
            if (confirm != null) confirm.gameObject.SetActive(visible);
        }
    }

    private void SelectFirstConfirmButton()
    {
        if (shown.Count == 0) return;
        TutorialConfirmButton confirm = FindConfirmButton(shown[0].tutorialID);
        if (confirm != null) confirm.Select();
        else Debug.LogWarning(name + ": no TutorialConfirmButton under panel id '" + shown[0].tutorialID + "', so Enter/Submit cannot confirm this tutorial.", this);
    }

    /// <summary>
    /// The PopUpUI pattern (T-075): the cursor authority derives visibility from REGISTERED
    /// panels, so the tutorial panels must be registered while the modal is up or the confirm
    /// button is unclickable. Registration is MODAL-ONLY: the passive re-entry mode keeps the
    /// panels visible without the modal, and a registered-and-active panel would release the
    /// gameplay cursor - hence UnregisterPanel on every close path. Idempotent per (holder, panel).
    /// </summary>
    private void RegisterPanelsWithCursorAuthority()
    {
        if (cursorLookupDone) return;
        cursorLookupDone = true;

        cursorAuthority = FindFirstObjectByType<UiCursorController>();
        if (cursorAuthority == null)
        {
            Debug.LogWarning(name + ": found no UiCursorController in the scene, so the hardware cursor stays locked over the tutorial panels and the confirm button cannot be clicked with the mouse (T-075). Enter and gamepad still work.", this);
            return;
        }

        foreach (var ui in tutorialManager.tutorialUIs)
        {
            if (ui != null && ui.panel != null)
            {
                cursorAuthority.RegisterPanel(UiCursorController.CursorOwner.Tutorial, ui.panel);
            }
        }
    }

    /// <summary>Mirrors RegisterPanelsWithCursorAuthority exactly (same holder, same panel set)
    /// so the authority's entry list returns to its pre-modal state. No-op safe when the lookup
    /// never found an authority or nothing was ever registered.</summary>
    private void UnregisterPanelsFromCursorAuthority()
    {
        if (cursorAuthority == null || tutorialManager == null) return;
        foreach (var ui in tutorialManager.tutorialUIs)
        {
            if (ui != null && ui.panel != null)
            {
                cursorAuthority.UnregisterPanel(UiCursorController.CursorOwner.Tutorial, ui.panel);
            }
        }
    }

    private TutorialConfirmButton FindConfirmButton(string tutorialID)
    {
        TutorialManager.TutorialUI ui = tutorialManager.tutorialUIs.Find(t => t.tutorialID == tutorialID);
        if (ui == null || ui.panel == null) return null;
        return ui.panel.GetComponentInChildren<TutorialConfirmButton>(true);
    }
}

