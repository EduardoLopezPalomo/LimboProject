using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerControlSchemeNotifier : MonoBehaviour
{
    // This name is special: the Input System calls it automatically
    // because PlayerInput is configured in Send Messages mode
    public void OnControlsChanged(PlayerInput input)
    {
        InputIconSwitcher.NotifySchemeChanged(input);
    }
}