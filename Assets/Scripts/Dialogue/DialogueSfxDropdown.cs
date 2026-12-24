using TMPro;
using UnityEngine;

[RequireComponent(typeof(TMP_Dropdown))]
public class DialogueSfxDropdown : MonoBehaviour
{
    private TMP_Dropdown dropdown;

    private void Awake()
    {
        dropdown = GetComponent<TMP_Dropdown>();
        dropdown.onValueChanged.AddListener(OnDropdownChanged);
    }

    private void OnEnable()
    {
        SoundMixerManager.OnDialogueSFXModeChanged += Refresh;

        // Show the saved mode every time the menu opens.
        SoundMixerManager mixer = SoundMixerManager.instance;
        if (mixer != null) Refresh(mixer.GetDialogueSFXMode());
    }

    private void OnDisable()
    {
        SoundMixerManager.OnDialogueSFXModeChanged -= Refresh;
    }

    private void OnDestroy()
    {
        if (dropdown != null) dropdown.onValueChanged.RemoveListener(OnDropdownChanged);
    }

    private void OnDropdownChanged(int index)
    {
        SoundMixerManager mixer = SoundMixerManager.instance;
        if (mixer != null) mixer.SetDialogueSFXMode(index);
    }

    // Moves the dropdown without firing onValueChanged, so it can't loop back into the manager.
    private void Refresh(DialogueSFXMode mode)
    {
        dropdown.SetValueWithoutNotify((int)mode);
    }
}