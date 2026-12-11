using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WildPoly.AnimatedAnimals
{
    public class SceneSwitcher : MonoBehaviour
    {
        public List<GameObject> availableScenes = new();
        public List<Sprite> sceneIcons = new();
        public GameObject buttonPrefab;
        public Transform buttonParent;

        private readonly List<SceneSwitchButton> constructed = new();
        private readonly List<int> buttonSceneIndices = new();
        private int activeSceneIndex = -1;

        public event Action<int> SceneIndexChanged;

        public int ActiveSceneIndex => activeSceneIndex;

        private void Start()
        {
            if (availableScenes.Count > 0 && activeSceneIndex < 0)
                SwitchToSceneIndex(0);

            if (buttonPrefab == null || buttonParent == null)
                return;

            for (var i = 0; i < availableScenes.Count; i++)
            {
                if (availableScenes[i] == null)
                    continue;

                var sceneIndex = i;
                var button = Instantiate(buttonPrefab, buttonParent).GetComponent<SceneSwitchButton>();
                if (button.previewIcon != null)
                {
                    var icon = i < sceneIcons.Count ? sceneIcons[i] : null;
                    if (icon != null)
                        button.previewIcon.sprite = icon;
                }

                constructed.Add(button);
                buttonSceneIndices.Add(sceneIndex);
                button.GetComponent<Button>().onClick.AddListener(() => SwitchToSceneIndex(sceneIndex));
            }
        }

        public void SwitchToSceneIndex(int sceneIndex)
        {
            if (sceneIndex < 0 || sceneIndex >= availableScenes.Count)
                return;

            var targetScene = availableScenes[sceneIndex];
            if (targetScene == null)
                return;

            activeSceneIndex = sceneIndex;

            for (var i = 0; i < constructed.Count; i++)
            {
                if (constructed[i] == null)
                    continue;

                if (buttonSceneIndices[i] == sceneIndex)
                    constructed[i].SetActive();
                else
                    constructed[i].SetInactive();
            }

            for (var i = 0; i < availableScenes.Count; i++)
            {
                var scene = availableScenes[i];
                if (scene != null)
                    scene.SetActive(i == sceneIndex);
            }

            SceneIndexChanged?.Invoke(sceneIndex);
        }
    }
}
