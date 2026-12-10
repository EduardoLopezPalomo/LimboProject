using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// T-077: the confirm button on the tutorial panels. One lives under each of the four
/// TutorialPanels inside UI.prefab, so whichever panel the modal is showing carries its own
/// button ("a button that we need to add", design request 2026-12-10).
///
/// The seam is a static event - the IConversation pattern: this component lives in the shared UI
/// prefab and can never hold a scene reference to the TutorialTrigger that opened it, while the
/// trigger must not hard-reference UI prefab internals beyond TutorialManager. A mouse click, or
/// Enter / gamepad Submit on the selected button (the trigger selects the active step's button -
/// the PauseMenu continueButton pattern), both arrive as onClick -> RaiseConfirm -> the open
/// trigger's Advance.
/// </summary>
public class TutorialConfirmButton : MonoBehaviour
{
    /// <summary>Raised by any confirm button when it is activated. TutorialTrigger subscribes
    /// while its modal is open and unsubscribes on close.</summary>
    public static event Action OnConfirm;

    /// <summary>Callers outside this component raise the seam through here - the
    /// IConversation.RaiseDialogueInit precedent - so a click, the EventSystem's Submit handling
    /// and an editor probe all land in one place.</summary>
    public static void RaiseConfirm()
    {
        OnConfirm?.Invoke();
    }

    private Button button;
    private bool wired;

    private void Awake()
    {
        if (wired) return;
        button = GetComponent<Button>();
        if (button == null)
        {
            Debug.LogError(name + ": TutorialConfirmButton needs a Button component on the same GameObject; the confirm seam would be dead.", this);
            return;
        }
        button.onClick.AddListener(RaiseConfirm);
        wired = true;
    }

    /// <summary>
    /// Selects the button so Submit (Enter / gamepad A) activates it - the PauseMenu
    /// continueButton.Select() pattern. Resolves the Button lazily so this also works before
    /// Awake has run (edit-mode tooling, or a panel activated in the same frame it was created).
    /// </summary>
    public void Select()
    {
        if (button == null) button = GetComponent<Button>();
        if (button == null)
        {
            Debug.LogError(name + ": TutorialConfirmButton.Select() found no Button component, so Submit cannot confirm this step.", this);
            return;
        }
        button.Select();
    }
}
