using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// T-069 spike (D-21 Q2): one of the EXACTLY TWO hand-placed calibration pins on a
/// per-area map prefab.
///
/// In the Inspector you assign a scene object - the landmark this pin calibrates against.
/// The pin then snapshots that object's world position (through its MapMarker's
/// MarkerWorldPosition, the same point the live map draws) and takes its MapMarker icon,
/// and the designer drags the pin's canvas position onto the landmark's spot on the
/// drawing by hand. Those two (world, drawing) pairs are the correspondence set the
/// solved similarity (MapPinFit) projects every other icon through - the characters,
/// the player, the POI triggers. Nothing else is hand-placed.
///
/// The SNAPSHOT, not a live follow, is the contract: a calibration anchor that moved
/// would move the whole transform under every icon, and the landmarks are static
/// (D-21 Q2). The anchor reference is kept for the stale-position drift warning
/// (T-069 section 6), now implemented by ValidateForSolve, which the solve runs on
/// both instantiation paths before it trusts any pin.
///
/// The snapshot fields below are CAPTURE-ONLY: they are serialized so the editor capture
/// survives into play mode - the in-scene instance path never re-captures - but they are
/// [HideInInspector] so nobody can hand-edit them into disagreeing with the anchor. The
/// anchor is the single source, and a pin that cannot reach its anchor at solve time is
/// refused, not solved against stale Inspector data.
///
/// At RUNTIME the pins are HIDDEN (user decision 2026-12-10): they are calibration UI for the
/// editor's drag-onto-the-landmark workflow, and what proves the fit in game is the projected
/// icons landing on their landmarks. MapView.BuildAuthored switches the pin GameObjects off
/// after the solve has read them; the editor never runs that path, so what the designer drags
/// is unaffected, and leaving play mode restores the authored active state.
///
/// The position IS the rect: the designer drags the pin around the canvas (or types its
/// RectTransform Pos X / Pos Y) and those anchoredPosition values under the fixed-size PinRoot
/// are the stored correspondence point, read at solve time and never overwritten (rev
/// 2026-12-05: the normalised 0-1 field and its capture button are gone - "drag it, that is the
/// position" is what the design team asked for). The PinRoot is fixed-size, so canvas units are
/// stable across resolutions and framings without any normalisation.
/// </summary>
public class MapPin : MonoBehaviour
{
    [Header("Calibration anchor (D-21 Q2)")]
    [SerializeField, Tooltip("The scene object this pin calibrates against - a landmark. Assign it in the Inspector; the pin snapshots its world position and takes its MapMarker icon. No MapMarker on the anchor: one LogError, the pin stays invisible, never a throw (D-21 Q2).")]
    private GameObject anchor;

    [Header("Snapshot (captured from the anchor, capture-only, D-21 Q2)")]
    [SerializeField, HideInInspector, Tooltip("World position captured from the anchor's MapMarker. Capture-only - hidden in the Inspector on purpose: the anchor is the single source, so a hand-editable copy here could only ever disagree with it. OnValidate (editor) and SetAnchor (runtime) re-derive it from the anchor, and ValidateForSolve refuses the fit when a pin cannot reach its anchor. A moved anchor does NOT move this - the landmarks are static.")]
    private Vector3 worldPosition;

    [SerializeField, HideInInspector, Tooltip("Icon type captured from the anchor's MapMarker. Capture-only, hidden for the same reason as the world position: a hand-edited glyph here would draw an icon the anchor never asked for.")]
    private MapIconType iconType;

    private RectTransform rect;
    private Image icon;

    public GameObject Anchor => anchor;
    public Vector3 SnapshotWorldPosition => worldPosition;
    public MapIconType IconType => iconType;
    /// <summary>The stored position: the pin's RectTransform Pos X / Pos Y under the PinRoot.
    /// The designer drags the pin (or types the fields); the solve reads this. The runtime never
    /// writes it, so a hand drag survives every framing and resolution.</summary>
    public Vector2 CanvasPosition => rect != null ? rect.anchoredPosition : Vector2.zero;

    private void EnsureComponents()
    {
        if (rect == null) rect = GetComponent<RectTransform>();
        if (icon == null) icon = GetComponent<Image>();
    }

    /// <summary>Assigns the anchor and snapshots it. The one way the snapshot is taken.
    /// Returns false - loudly logged, never a throw - when the anchor or its MapMarker
    /// is missing (D-21 Q2 / T-069 section 6), in which case the pin stays invisible.</summary>
    public bool CaptureFromAnchor()
    {
        EnsureComponents();

        if (anchor == null)
        {
            Debug.LogError(name + ": no calibration anchor assigned, so the pin cannot snapshot a world position or take an icon and stays invisible. Assign a scene object in the Inspector (D-21 Q2: exactly 2 pins per area).", this);
            SetIconVisible(false);
            return false;
        }

        MapMarker marker = anchor.GetComponent<MapMarker>();
        if (marker == null)
        {
            Debug.LogError(name + ": anchor '" + anchor.name + "' has no MapMarker, so the pin cannot take its icon and stays invisible (D-21 Q2: one LogError, never a throw). Put a MapMarker on the landmark, or assign a different object.", anchor);
            SetIconVisible(false);
            return false;
        }

        // MarkerWorldPosition, not transform.position: the live map draws the anchor at
        // its MapMarker position (host transform + worldOffset), so the snapshot has to
        // be the same point or the pin calibrates against a spot nothing else uses.
        worldPosition = marker.MarkerWorldPosition;
        iconType = marker.IconType;
        return true;
    }

    /// <summary>Lets the binder / drill assign the anchor at runtime, then captures.</summary>
    public void SetAnchor(GameObject newAnchor)
    {
        anchor = newAnchor;
        CaptureFromAnchor();
    }

    /// <summary>Snapshot-vs-anchor drift that counts as "the anchor moved", in metres. The
    /// snapshot and the live position are the same computation while nothing moves, so anything
    /// past a millimetre is real movement, not float noise.</summary>
    const float SnapshotDriftEpsilonMetres = 0.001f;

    /// <summary>Solve-time guard (T-069 section 6), run by MapView.BuildAuthored on BOTH
    /// instantiation paths - the in-scene instance and the instantiated prefab - before the
    /// two-pin fit is solved. Returns false, loudly logged and never a throw, when the pin
    /// cannot honestly calibrate: no anchor assigned, or the anchor lost its MapMarker. Such a
    /// pin must not solve against whatever stale snapshot the serialized fields happen to hold.
    /// This is the other half of closing the Inspector trap: the snapshot fields are capture-only
    /// (HideInInspector), and a pin that cannot reach its anchor is refused, not guessed at.</summary>
    public bool ValidateForSolve()
    {
        if (anchor == null)
        {
            Debug.LogError(name + ": no calibration anchor assigned, so the solve-time guard cannot verify this pin and the fit would calibrate against a stale snapshot. Assign a scene object in the Inspector (D-21 Q2: exactly 2 pins per area).", this);
            return false;
        }

        MapMarker marker = anchor.GetComponent<MapMarker>();
        if (marker == null)
        {
            Debug.LogError(name + ": anchor '" + anchor.name + "' has no MapMarker, so the solve-time guard cannot verify this pin (D-21 Q2: one LogError, never a throw). Put a MapMarker on the landmark, or assign a different object.", anchor);
            return false;
        }

        // The stale-position drift warning the anchor reference was kept for (T-069 section 6).
        // The snapshot is frozen at capture time, so an anchor that moved since then leaves the
        // correspondence stale: the fit would keep projecting every icon from a spot the landmark
        // no longer occupies. Warn with both numbers and keep solving on the snapshot - a moved
        // anchor moves the whole transform under every icon, and only the designer can say whether
        // the landmark or the calibration moved (D-21 Q2: landmarks are static, so this warning
        // means one of them moved).
        Vector3 live = marker.MarkerWorldPosition;
        float drift = Vector3.Distance(live, worldPosition);
        if (drift > SnapshotDriftEpsilonMetres)
        {
            Debug.LogWarning(name + ": anchor '" + anchor.name + "' has moved since the snapshot was taken - its live MapMarker position " + live + " is " + drift.ToString("F2") + " m from the frozen snapshot " + worldPosition + ". The fit continues on the snapshot, but re-place this pin on its landmark or re-author the area (D-21 Q2: landmarks are static).", this);
        }

        return true;
    }

#if UNITY_EDITOR
        /// <summary>Decision A workflow: the designer assigns the anchor in the Inspector on the
        /// in-scene instance; the snapshot (world position + icon) and the editor glyph are taken
        /// here, in the editor, so what is configured is what ships. Runtime SetAnchor re-captures
        /// the same snapshot, so the two paths cannot disagree.</summary>
        private void OnValidate()
        {
            if (anchor != null) CaptureFromAnchor();
            ApplyEditorIcon();
        }

        /// <summary>Live editor feedback (2026-12-05 request): the calibration pins on the canvas
        /// display at the area's Static Marker Size, exactly like the editor previews do for their
        /// tier, so what the designer sees while dragging a pin is the size the map will draw.
        /// Bind time re-applies the same size (MapView.BuildAuthored), editor and game agree.</summary>
        private void OnEnable()
        {
            if (!Application.isPlaying) ApplyEditorSize();
        }

        private void Update()
        {
            if (Application.isPlaying) return;
            ApplyEditorSize();
        }

        private void ApplyEditorSize()
        {
            WorldMapAreaConfig cfg = GetComponentInParent<WorldMapAreaConfig>();
            if (cfg == null) return;

            RectTransform rr = GetComponent<RectTransform>();
            if (rr == null) return;

            Vector2 want = new Vector2(cfg.StaticMarkerSize, cfg.StaticMarkerSize);
            if (rr.sizeDelta != want)
            {
                rr.sizeDelta = want;
                UnityEditor.EditorUtility.SetDirty(this);
            }
        }

        /// <summary>The editor shows the anchor's icon, resolved through the scene's
        /// MapIconCatalog, instead of an empty glyph; with no catalog or no sprite for the type
        /// the glyph stays hidden rather than painting a blank box.</summary>
        private void ApplyEditorIcon()
        {
            EnsureComponents();
            if (icon == null) return;

            // Nothing captured yet (iconType still the default): hide the glyph instead of asking
            // the catalog for None, which logs a miss and paints the fallback drawing.
            if (iconType == MapIconType.None)
            {
                icon.enabled = false;
                return;
            }

            MapSceneBinder binder = FindFirstObjectByType<MapSceneBinder>();
            Sprite sprite = binder != null && binder.IconCatalog != null ? binder.IconCatalog.Get(iconType) : null;

            if (sprite != null)
            {
                icon.sprite = sprite;
                icon.enabled = true;
            }
            else
            {
                icon.enabled = false;
            }
        }
#endif

    /// <summary>Applies the icon resolved from the catalog. A null sprite means the
    /// catalog already logged it (T-069 section 6: keep today's behaviour - one error,
    /// stay invisible, never a throw), so this only hides the glyph.</summary>
    public void ApplyIcon(Sprite sprite)
    {
        EnsureComponents();
        if (icon == null) return;

        if (sprite == null)
        {
            SetIconVisible(false);
            return;
        }

        icon.sprite = sprite;
        icon.enabled = true;
    }

    private void SetIconVisible(bool visible)
    {
        EnsureComponents();
        if (icon != null) icon.enabled = visible;
    }
}