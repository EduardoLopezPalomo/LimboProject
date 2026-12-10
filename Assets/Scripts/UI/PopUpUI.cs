using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

public class PopUpUI : MonoBehaviour
{
    [FormerlySerializedAs("infoDelPopUp")]
    public TMP_Text messageText;

    private bool PartyOn = false;
    private Vector3 pointNewScene;
    private Quaternion rotationNewScene;
    private PlayerInput playerInput;

    private string sceneName;

    private bool warnedNoAuthority;

    private void OnEnable()
    {
        // 2026-12-10 user report: the teleport popup was DEAD TO THE MOUSE. UiCursorController (T-075)
        // owns the cursor and derives it from its REGISTERED panels - the popup was never one of them,
        // so the cursor stayed hidden+locked over it (measured: Cursor.visible=False, lockState=Locked,
        // authority=gameplay-locked while the popup was up). Registering here makes the authority show
        // and release the cursor while the popup is up; the authority polls activeInHierarchy, so no
        // deregistration is needed - Cancel deactivates this GameObject and the entry reads as down.
        // RegisterPanel is idempotent per (holder, panel) pair, so a re-enable cannot duplicate it.
        // The buttons' raycast targets are a separate authoring fix in the scene/prefab data (they
        // shipped false - a click could not land even with the cursor released).
        UiCursorController authority = FindFirstObjectByType<UiCursorController>();
        if (authority != null) authority.RegisterPanel(UiCursorController.CursorOwner.TeleportPopup, gameObject);
        else if (!warnedNoAuthority)
        {
            warnedNoAuthority = true;
            Debug.LogWarning(name + ": no UiCursorController in the scene, so the teleport popup cannot release the mouse cursor - it stays keyboard/gamepad-only (T-075).", this);
        }
    }

    public void ShowMessage(string message)
    {
        messageText.text = message;
    }

    public void SetVariables(bool partyOn, PlayerInput input, string scene, Vector3 point, Quaternion rotation)
    {
        PartyOn = partyOn;
        playerInput = input;
        sceneName = scene;
        pointNewScene = point;
        rotationNewScene = rotation;
    }

    public void Confirm()
    {
        if (PartyOn)
        {
            LevelLoader.Instance.LoadLevelAndTeleportAsync("Party", pointNewScene, rotationNewScene, true);
        }
        else
        {
            LevelLoader.Instance.LoadLevelAndTeleportAsync(sceneName, pointNewScene, rotationNewScene, true);
        }
        playerInput.SwitchCurrentActionMap("Player");
        // D-18: pops the popup's own owner - the one TeleportScript pushed on the trigger.
        TimeEffectsManager.ResumeGame(TimeEffectsManager.PauseOwner.TeleportPopup);
    }

    public void Cancel()
    {
        gameObject.SetActive(false);

        if (playerInput != null)
        {
            playerInput.SwitchCurrentActionMap("Player");
        }

        TimeEffectsManager.ResumeGame(TimeEffectsManager.PauseOwner.TeleportPopup);
    }
}
