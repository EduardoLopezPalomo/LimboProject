using UnityEngine;

public class ControlCursor : MonoBehaviour
{
    void Start()
    {
        // T-075: where the Player carries a UiCursorController, that authority owns the cursor and
        // this component is its second writer - the three-way scramble this work exists to end
        // (D-12 Q2). Disable self and let the authority run. Scenes without a player (the Extra_cinema
        // cutscene) keep the legacy behaviour untouched. T-018 is only half answered here: the cursor
        // half is, the remappable-action and Active-Input-Handling halves are not.
        if (FindFirstObjectByType<UiCursorController>() != null)
        {
            enabled = false;
            return;
        }

        // Oculta y bloquea el cursor
        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
    }

    // Para mostrar el cursor si se presiona Escape
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }
    }
}
