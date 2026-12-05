using UnityEngine;

/// <summary>
/// Answers one question for one scene: which <see cref="MapDefinition"/> draws it. The reference is
/// serialized in the scene itself, so only the loaded scene's drawing is resident (D-11 Q6) - there
/// is deliberately no list of all five maps anywhere, and nothing here is DontDestroyOnLoad.
///
/// It can never hand back null and it can never hand back a scene with no map: a scene whose
/// definition is unset gets <see cref="fallback"/>, which draws a placeholder and shows no markers
/// because it has no calibration. That removes the "widget missing, NRE on frame 1" class entirely
/// (D-11 Q5). The one warning about it is MapService's, naming the scene once per load.
/// </summary>
public class MapSceneBinder : MonoBehaviour
{
    [SerializeField, Tooltip("This scene's map. Leave empty only for scenes that have no drawing yet.")]
    private MapDefinition definition;

    [SerializeField, Tooltip("What to show instead when this scene has no MapDefinition: the grey parchment placeholder with no calibration and no markers.")]
    private MapDefinition fallback;

    [SerializeField, Tooltip("Shared MapIconType to sprite table. Small enough to live in every scene.")]
    private MapIconCatalog iconCatalog;

    [Header("Authored canvas (D-21 Q3, T-069 step 3)")]
    [SerializeField, Tooltip("This area's authored map prefab: its own overlay canvas, the art, the PinRoot with the 2 calibration pins, the masked minimap viewport and the full-screen viewport. MapView instantiates it on scene load from here, so the 5 scenes stay untouched (D-21 Q3 option b). Leave empty until the area's prefab and its 2 landmarks are authored (T-069 section 6 authoring gate); the area then keeps the legacy runtime-built path.")]
    private GameObject worldMapPrefab;

    [SerializeField, Tooltip("Decision A (D-21 amendment): this scene's authored map instance, placed by hand in the scene so the pins can be configured in the editor with art and landmarks in one view. When set, the runtime REUSES it instead of instantiating worldMapPrefab, and its pins carry their own assigned anchors. Never destroyed by the runtime.")]
    private GameObject worldMapInstance;

    [SerializeField, Tooltip("This area's two calibration landmarks - the scene objects the prefab's 2 MapPins snapshot at instantiation (D-21 Q2). Exactly 2, distinct and well separated (T-069 section 6 guard). Only used on the instantiate path; an in-scene instance's pins carry their own assigned anchors.")]
    private GameObject[] pinAnchors = new GameObject[0];

    public MapIconCatalog IconCatalog => iconCatalog;
    public MapDefinition Fallback => fallback;

    /// <summary>True when the scene has its own drawing rather than the placeholder.</summary>
    public bool HasOwnDefinition => definition != null;

    /// <summary>The definition to draw, or null only if neither this scene nor the project has one.</summary>
    public MapDefinition Resolve()
    {
        if (definition != null) return definition;
        return fallback;
    }

    /// <summary>This area's authored canvas prefab, or null until the area is wired (T-069 step 3).</summary>
    public GameObject WorldMapPrefab => worldMapPrefab;

    /// <summary>The scene-placed authored instance (decision A), or null to instantiate on load.</summary>
    public GameObject WorldMapInstance => worldMapInstance;

    /// <summary>The area's two calibration landmarks (D-21 Q2), as assigned in the scene.</summary>
    public GameObject[] PinAnchors => pinAnchors;

    /// <summary>True when this scene is wired to an authored canvas instead of the legacy
    /// runtime-built one.</summary>
    public bool HasAuthoredWorldMap => worldMapPrefab != null;

    /// <summary>
    /// Instantiates this area's authored canvas into the scene - never DontDestroyOnLoad (D-11 Q6) -
    /// and hands the binder's two landmarks to the prefab's MapPins, which snapshot world position
    /// and icon at assignment (D-21 Q2). Returns null, with one loud LogError naming the scene,
    /// when the prefab is missing, when the anchor count is not exactly 2, or when the prefab
    /// does not carry exactly 2 pins (T-069 section 6: no transform exists); the caller then keeps
    /// the legacy path. Nothing calls this yet: the instantiation lands with the step 3 MapView
    /// binding, which is what gives the canvas its framings.
    /// </summary>
    public GameObject InstantiateWorldMap()
    {
        // Decision A (D-21 amendment): the scene already carries the instance. Reuse it - never
        // destroy a scene object - and let its pins keep the anchors assigned in the editor.
        if (worldMapInstance != null)
        {
            MapPin[] scenePins = worldMapInstance.GetComponentsInChildren<MapPin>(true);
            if (scenePins.Length != 2)
            {
                Debug.LogError(name + " (scene '" + gameObject.scene.name + "'): the in-scene authored instance '" + worldMapInstance.name + "' carries " + scenePins.Length + " MapPin components, not exactly 2 (D-21 Q2). Nothing is projected (T-069 section 6).", this);
                return null;
            }

            return worldMapInstance;
        }

        if (worldMapPrefab == null) return null;

        int usableAnchors = 0;
        if (pinAnchors != null)
        {
            for (int i = 0; i < pinAnchors.Length; i++)
                if (pinAnchors[i] != null) usableAnchors++;
        }

        if (usableAnchors != 2)
        {
            Debug.LogError(name + " (scene '" + gameObject.scene.name + "') references world map prefab '" + worldMapPrefab.name + "' but has " + usableAnchors + " usable pin anchors; D-21 Q2 fixes the regime at exactly 2 distinct, well-separated landmarks. Assign both or clear the prefab reference (T-069 section 6).", this);
            return null;
        }

        GameObject instance = Object.Instantiate(worldMapPrefab);
        MapPin[] pins = instance.GetComponentsInChildren<MapPin>(true);
        if (pins.Length != 2)
        {
            Debug.LogError(name + " (scene '" + gameObject.scene.name + "'): world map prefab '" + worldMapPrefab.name + "' carries " + pins.Length + " MapPin components, not exactly 2 (D-21 Q2). Nothing is projected (T-069 section 6).", this);
            Object.Destroy(instance);
            return null;
        }

        pins[0].SetAnchor(pinAnchors[0]);
        pins[1].SetAnchor(pinAnchors[1]);
        return instance;
    }
}
