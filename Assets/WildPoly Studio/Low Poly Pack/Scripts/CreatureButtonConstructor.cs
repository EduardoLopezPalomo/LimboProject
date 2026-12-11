using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace WildPoly.AnimatedAnimals
{
    public class CreatureButtonConstructor : MonoBehaviour
    {
        public PodiumPreview podiumPreview;
        public SceneSwitcher sceneSwitcher;
        public GameObject buttonPrefab;
        public GameObject sceneSwitchButtonPrefab;
        public Transform buttonParent;
        public Transform tabBarParent;
        public List<Creature> creatures = new();

        private readonly List<GameObject> spawnedButtons = new();
        private readonly List<HabitatTabButton> habitatTabs = new();
        private AnimalHabitat activeHabitat = AnimalHabitat.Terrestrial;

        private static readonly AnimalHabitat[] Tabs =
        {
            AnimalHabitat.Terrestrial,
            AnimalHabitat.Aquatic,
            AnimalHabitat.Aerial
        };

        private void Awake()
        {
            if (sceneSwitcher == null)
                sceneSwitcher = GetComponent<SceneSwitcher>();

            if (sceneSwitchButtonPrefab == null && sceneSwitcher != null)
                sceneSwitchButtonPrefab = sceneSwitcher.buttonPrefab;

            if (sceneSwitcher != null)
                sceneSwitcher.SceneIndexChanged += OnSceneIndexChanged;

            ResolveTabBarParent();
        }

        private void OnDestroy()
        {
            if (sceneSwitcher != null)
                sceneSwitcher.SceneIndexChanged -= OnSceneIndexChanged;
        }

        private void Start()
        {
            if (buttonPrefab == null || buttonParent == null)
            {
                Debug.LogError("CreatureButtonConstructor is missing buttonPrefab or buttonParent.");
                return;
            }

            creatures = creatures
                .Where(creature => AnimalHabitatClassifier.IsIncludedInDemo(creature))
                .ToList();

            SetupTabs();
            SelectTab(AnimalHabitat.Terrestrial);
        }

        private void SetupTabs()
        {
            ResolveTabBarParent();
            EnsureTabBarParent();
            if (tabBarParent == null)
                return;

            tabBarParent.gameObject.SetActive(true);
            EnsureScenePickerLayout();

            if (TryBindExistingTabButtons())
            {
                RebuildTabBarLayout();
                return;
            }

            for (var i = tabBarParent.childCount - 1; i >= 0; i--)
                Destroy(tabBarParent.GetChild(i).gameObject);

            habitatTabs.Clear();

            if (sceneSwitchButtonPrefab == null)
            {
                Debug.LogError("CreatureButtonConstructor is missing sceneSwitchButtonPrefab.");
                return;
            }

            for (var i = 0; i < Tabs.Length; i++)
            {
                var habitat = Tabs[i];
                var selectedHabitat = habitat;
                var icon = GetHabitatIcon(i);
                habitatTabs.Add(CreateHabitatTabButton(habitat, icon, () => SelectTab(selectedHabitat)));
            }

            RebuildTabBarLayout();
        }

        private void RebuildTabBarLayout()
        {
            if (tabBarParent == null)
                return;

            CenterPillInRow();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)tabBarParent);

            if (tabBarParent.parent is RectTransform rowRect)
                LayoutRebuilder.ForceRebuildLayoutImmediate(rowRect);
        }

        private void ResolveTabBarParent()
        {
            if (tabBarParent != null)
                return;

            if (buttonParent == null)
                return;

            var searchRoot = buttonParent.parent != null ? buttonParent.parent : buttonParent;
            foreach (var transform in searchRoot.GetComponentsInChildren<Transform>(true))
            {
                if (transform.name != "Habitat Tabs")
                    continue;

                tabBarParent = transform;
                return;
            }
        }

        private bool TryBindExistingTabButtons()
        {
            habitatTabs.Clear();

            var existingTabs = tabBarParent.GetComponentsInChildren<HabitatTabButton>(true);
            if (existingTabs.Length != Tabs.Length)
                return false;

            for (var i = 0; i < Tabs.Length; i++)
            {
                var habitat = Tabs[i];
                var tab = existingTabs.FirstOrDefault(candidate => candidate.name == habitat.ToString());
                if (tab == null)
                    return false;

                var selectedHabitat = habitat;
                tab.Configure(GetHabitatIcon(i), () => SelectTab(selectedHabitat));
                habitatTabs.Add(tab);
            }

            return habitatTabs.Count == Tabs.Length;
        }

        private void EnsureTabBarParent()
        {
            if (tabBarParent != null)
                return;

            if (buttonParent == null || buttonParent.parent == null)
                return;

            var container = buttonParent.parent;
            var tabBarObject = new GameObject(
                "Habitat Tabs",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(HorizontalLayoutGroup),
                typeof(ContentSizeFitter));

            tabBarObject.transform.SetParent(container, false);
            tabBarObject.transform.SetSiblingIndex(buttonParent.GetSiblingIndex());

            var rectTransform = tabBarObject.GetComponent<RectTransform>();
            rectTransform.anchorMin = new Vector2(0.5f, 1f);
            rectTransform.anchorMax = new Vector2(0.5f, 1f);
            rectTransform.pivot = new Vector2(0.5f, 1f);
            rectTransform.sizeDelta = new Vector2(0f, 66.284f);

            CopyScenePickerBackground(tabBarObject.GetComponent<Image>());
            ApplyScenePickerLayout(tabBarObject.GetComponent<HorizontalLayoutGroup>());
            ApplyScenePickerContentSize(tabBarObject.GetComponent<ContentSizeFitter>());

            tabBarParent = tabBarObject.transform;
        }

        private void EnsureScenePickerLayout()
        {
            if (tabBarParent == null)
                return;

            EnsureTabBarRowWrapper();

            var verticalLayout = tabBarParent.GetComponent<VerticalLayoutGroup>();
            if (verticalLayout != null)
                Destroy(verticalLayout);

            if (tabBarParent.GetComponent<CanvasRenderer>() == null)
                tabBarParent.gameObject.AddComponent<CanvasRenderer>();

            var background = tabBarParent.GetComponent<Image>();
            if (background == null)
                background = tabBarParent.gameObject.AddComponent<Image>();

            CopyScenePickerBackground(background);

            var horizontalLayout = tabBarParent.GetComponent<HorizontalLayoutGroup>();
            if (horizontalLayout == null)
                horizontalLayout = tabBarParent.gameObject.AddComponent<HorizontalLayoutGroup>();

            ApplyScenePickerLayout(horizontalLayout);

            var contentSizeFitter = tabBarParent.GetComponent<ContentSizeFitter>();
            if (contentSizeFitter == null)
                contentSizeFitter = tabBarParent.gameObject.AddComponent<ContentSizeFitter>();

            ApplyScenePickerContentSize(contentSizeFitter);

            var layoutElement = tabBarParent.GetComponent<LayoutElement>();
            if (layoutElement != null)
                Destroy(layoutElement);
        }

        private void EnsureTabBarRowWrapper()
        {
            if (tabBarParent.parent != null && tabBarParent.parent.name == "Habitat Tabs Row")
            {
                ApplyRowCenteringLayout(tabBarParent.parent);
                CenterPillInRow();
                return;
            }

            var parent = tabBarParent.parent;
            if (parent == null)
                return;

            var siblingIndex = tabBarParent.GetSiblingIndex();
            var rowObject = new GameObject(
                "Habitat Tabs Row",
                typeof(RectTransform),
                typeof(LayoutElement),
                typeof(HorizontalLayoutGroup));
            rowObject.transform.SetParent(parent, false);
            rowObject.transform.SetSiblingIndex(siblingIndex);

            var rowRect = rowObject.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(1f, 1f);
            rowRect.pivot = new Vector2(0.5f, 1f);
            rowRect.sizeDelta = new Vector2(0f, 66.284f);

            var rowLayout = rowObject.GetComponent<LayoutElement>();
            rowLayout.minHeight = 66.284f;
            rowLayout.preferredHeight = 66.284f;

            ApplyRowCenteringLayout(rowObject.transform);

            tabBarParent.SetParent(rowObject.transform, false);
            CenterPillInRow();
        }

        private static void ApplyRowCenteringLayout(Transform rowTransform)
        {
            var rowHorizontalLayout = rowTransform.GetComponent<HorizontalLayoutGroup>();
            if (rowHorizontalLayout == null)
                return;

            rowHorizontalLayout.padding = new RectOffset(0, 0, 0, 0);
            rowHorizontalLayout.spacing = 0;
            rowHorizontalLayout.childAlignment = TextAnchor.MiddleCenter;
            rowHorizontalLayout.childForceExpandWidth = false;
            rowHorizontalLayout.childForceExpandHeight = false;
            rowHorizontalLayout.childControlWidth = false;
            rowHorizontalLayout.childControlHeight = false;
        }

        private void CenterPillInRow()
        {
            var pillRect = (RectTransform)tabBarParent;
            pillRect.anchorMin = new Vector2(0.5f, 0.5f);
            pillRect.anchorMax = new Vector2(0.5f, 0.5f);
            pillRect.pivot = new Vector2(0.5f, 0.5f);
            pillRect.anchoredPosition = Vector2.zero;
            pillRect.sizeDelta = new Vector2(0f, 66.284f);
        }

        private void CopyScenePickerBackground(Image background)
        {
            if (sceneSwitcher == null || sceneSwitcher.buttonParent == null)
                return;

            var scenePickerBackground = sceneSwitcher.buttonParent.GetComponent<Image>();
            if (scenePickerBackground == null || scenePickerBackground.sprite == null)
                return;

            background.sprite = scenePickerBackground.sprite;
            background.type = scenePickerBackground.type;
            background.color = scenePickerBackground.color;
            background.preserveAspect = scenePickerBackground.preserveAspect;
            background.raycastTarget = scenePickerBackground.raycastTarget;
        }

        private static void ApplyScenePickerLayout(HorizontalLayoutGroup horizontalLayout)
        {
            horizontalLayout.padding = new RectOffset(6, 6, 0, 0);
            horizontalLayout.spacing = 26;
            horizontalLayout.childAlignment = TextAnchor.MiddleCenter;
            horizontalLayout.childForceExpandWidth = false;
            horizontalLayout.childForceExpandHeight = false;
            horizontalLayout.childControlWidth = false;
            horizontalLayout.childControlHeight = false;
        }

        private static void ApplyScenePickerContentSize(ContentSizeFitter contentSizeFitter)
        {
            contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        }

        private HabitatTabButton CreateHabitatTabButton(AnimalHabitat habitat, Sprite icon, UnityEngine.Events.UnityAction onClick)
        {
            var iconObject = Instantiate(sceneSwitchButtonPrefab, tabBarParent);
            iconObject.name = habitat.ToString();

            var iconLayout = iconObject.GetComponent<LayoutElement>() ?? iconObject.AddComponent<LayoutElement>();
            iconLayout.preferredWidth = 66.284f;
            iconLayout.preferredHeight = 66.284f;
            iconLayout.minWidth = 66.284f;
            iconLayout.minHeight = 66.284f;

            var sceneSwitchButton = iconObject.GetComponent<SceneSwitchButton>();
            var habitatTab = iconObject.GetComponent<HabitatTabButton>();
            if (habitatTab == null)
                habitatTab = iconObject.AddComponent<HabitatTabButton>();

            habitatTab.sceneSwitchButton = sceneSwitchButton;
            habitatTab.Configure(icon, onClick);

            return habitatTab;
        }

        private Sprite GetHabitatIcon(int index)
        {
            if (sceneSwitcher == null || sceneSwitcher.sceneIcons == null)
                return null;

            return index < sceneSwitcher.sceneIcons.Count ? sceneSwitcher.sceneIcons[index] : null;
        }

        public void SelectTab(AnimalHabitat habitat, bool switchScene = true)
        {
            activeHabitat = habitat;
            UpdateTabVisuals();

            if (switchScene)
            {
                var sceneIndex = SceneIndexForHabitat(habitat);
                if (sceneSwitcher != null && sceneSwitcher.ActiveSceneIndex != sceneIndex)
                {
                    sceneSwitcher.SwitchToSceneIndex(sceneIndex);
                    return;
                }
            }

            ConstructButtons(true);
        }

        private void OnSceneIndexChanged(int sceneIndex)
        {
            SelectTab(HabitatForSceneIndex(sceneIndex), switchScene: false);
        }

        private static AnimalHabitat HabitatForSceneIndex(int sceneIndex)
        {
            return sceneIndex switch
            {
                0 => AnimalHabitat.Terrestrial,
                1 => AnimalHabitat.Aquatic,
                2 => AnimalHabitat.Aerial,
                _ => AnimalHabitat.Terrestrial
            };
        }

        private static int SceneIndexForHabitat(AnimalHabitat habitat)
        {
            return habitat switch
            {
                AnimalHabitat.Terrestrial => 0,
                AnimalHabitat.Aquatic => 1,
                AnimalHabitat.Aerial => 2,
                _ => 0
            };
        }

        private PodiumPreview ResolveActivePodiumPreview()
        {
            if (sceneSwitcher != null)
            {
                var sceneIndex = sceneSwitcher.ActiveSceneIndex;
                if (sceneIndex >= 0 && sceneIndex < sceneSwitcher.availableScenes.Count)
                {
                    var scene = sceneSwitcher.availableScenes[sceneIndex];
                    if (scene != null)
                    {
                        var preview = scene.GetComponentInChildren<PodiumPreview>(true);
                        if (preview != null)
                            return preview;
                    }
                }
            }

            return podiumPreview;
        }

        private void ClearAllPodiumPreviews()
        {
            if (sceneSwitcher != null)
            {
                foreach (var scene in sceneSwitcher.availableScenes)
                {
                    if (scene == null)
                        continue;

                    var preview = scene.GetComponentInChildren<PodiumPreview>(true);
                    preview?.ClearSpawnedCreatures();
                }

                return;
            }

            podiumPreview?.ClearSpawnedCreatures();
        }

        private void UpdateTabVisuals()
        {
            for (var i = 0; i < habitatTabs.Count; i++)
            {
                if (habitatTabs[i] == null)
                    continue;

                habitatTabs[i].SetSelected(Tabs[i] == activeHabitat);
            }
        }

        private void ConstructButtons(bool previewFirst)
        {
            if (buttonPrefab == null || buttonParent == null)
                return;

            foreach (var spawnedButton in spawnedButtons)
            {
                if (spawnedButton != null)
                    Destroy(spawnedButton);
            }

            spawnedButtons.Clear();
            ClearAllPodiumPreviews();

            var activePreview = ResolveActivePodiumPreview();

            var filteredCreatures = creatures
                .Where(creature => creature != null && creature.habitat == activeHabitat)
                .OrderBy(creature => creature.DisplayName, System.StringComparer.OrdinalIgnoreCase)
                .ToList();

            var shouldPreview = previewFirst;

            foreach (var creature in filteredCreatures)
            {
                var instance = Instantiate(buttonPrefab, buttonParent);
                spawnedButtons.Add(instance);

                var creatureButton = instance.GetComponent<CreatureButton>();
                if (creatureButton == null)
                    continue;

                creatureButton.SetCreature(creature);

                if (activePreview == null)
                    continue;

                var button = instance.GetComponent<Button>();
                if (button == null)
                    continue;

                var selectedCreature = creature;
                button.onClick.AddListener(() => ResolveActivePodiumPreview()?.PreviewCreature(selectedCreature));

                if (shouldPreview)
                {
                    activePreview.PreviewCreature(creature);
                    shouldPreview = false;
                }
            }
        }
    }
}
