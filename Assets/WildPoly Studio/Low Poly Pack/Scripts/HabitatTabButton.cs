using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace WildPoly.AnimatedAnimals
{
    public class HabitatTabButton : MonoBehaviour
    {
        public SceneSwitchButton sceneSwitchButton;

        public void Configure(Sprite icon, UnityAction onClick)
        {
            if (sceneSwitchButton == null)
                sceneSwitchButton = GetComponent<SceneSwitchButton>();

            if (sceneSwitchButton != null && sceneSwitchButton.previewIcon != null && icon != null)
                sceneSwitchButton.previewIcon.sprite = icon;

            var button = GetComponent<Button>();
            if (button == null)
                return;

            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(onClick);
        }

        public void SetSelected(bool selected)
        {
            if (sceneSwitchButton == null)
                return;

            if (selected)
                sceneSwitchButton.SetActive();
            else
                sceneSwitchButton.SetInactive();
        }
    }
}
