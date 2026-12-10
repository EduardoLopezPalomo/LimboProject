using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;

public class TeleportScript : MonoBehaviour
{
    [SerializeField] private string sceneName;
    [SerializeField] private Vector3 pointInNewScene;
    [SerializeField] private Quaternion rotationInNewScene;
    [SerializeField] private bool PartyOn = false;
    [SerializeField] private GameObject popUp;
    [FormerlySerializedAs("botonAceptar")]
    [SerializeField] private GameObject acceptButton;

    [FormerlySerializedAs("mensajePopUP")]
    [SerializeField][TextArea] private string popupMessage;


    private PlayerInput playerInput;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            popUp.SetActive(true);
            PopUpUI popUpUI = popUp.GetComponent<PopUpUI>();

            playerInput = other.GetComponent<PlayerInput>();

            if (playerInput != null && popUpUI != null)
            {
                playerInput.SwitchCurrentActionMap("UI");
                popUpUI.SetVariables(PartyOn, playerInput, sceneName, pointInNewScene, rotationInNewScene);
                popUpUI.ShowMessage(popupMessage);
                
            }

            EventSystem.current.SetSelectedGameObject(acceptButton);
            TimeEffectsManager.PauseGame(TimeEffectsManager.PauseOwner.TeleportPopup);


        }
    }
}