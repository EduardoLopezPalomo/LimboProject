using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The map you can see: one content root holding the drawing and every marker in map space,
/// plus the two framings that only ever change that root's scale and offset (D-11 Q1).
///
/// Markers are never positioned per view, so switching framings cannot make one jump. That is the
/// whole point of the design, and it is what verification item 7 in T-045 checks.
///
/// Inside the content root sits one <c>MapSpace</c> node carrying the definition's Whole map
/// placement (offset / rotation / scale), and the drawing and the marker layer are its two children.
/// That is what lets a designer move, turn or resize the entire map - art and icons as one picture -
/// without any code touching a marker's map-space position or the world calibration.
/// </summary>
public class MapView : MonoBehaviour
{
    public enum Framing
    {
        /// <summary>The masked HUD window, centred on the player.</summary>
        Minimap = 0,

        /// <summary>The full-screen drawing opened by OpenMap.</summary>
        BigMap = 1
    }

    [Header("Viewports (authored in the HUD)")]
    [SerializeField, Tooltip("EyeUI_Small/Minimap - the 200x200 Image+Mask that PlayerHUDMenu.rectTransformMinimap points at, so the HUD size and opacity settings keep working.")]
    private RectTransform minimapViewport;

    [SerializeField, Tooltip("EyeUI_BIG/Canvas - the full-screen canvas the drawing is fit into.")]
    private RectTransform bigMapViewpport;

    [Header("Behaviour")]
    [SerializeField, Tooltip("Stop the minimap crop scrolling past the edge of the drawing. Off keeps the player dead-centre, which is what the scrapped camera did.")]
    private bool clampMinimapToContent = false;

    [SerializeField, Tooltip("Upper bound on pooled marker RectTransforms per icon type.")]
    private int poolCapPerIconType = 64;

    [Header("Reveal (T-074 step 2)")]
    [SerializeField, Min(0f), Tooltip("Unscaled seconds the eye-grow reveal takes when the big map opens: the authored 'Eye' group scales up while the crop widens from the opening crop to the medium one. 0 snaps straight to the medium crop. Unscaled on purpose - the world is paused while the map is up.")]
    private float revealSeconds = 0.9f;

    [SerializeField, Min(1f), Tooltip("Target scale of the authored 'Eye' group at the end of the reveal - the eye's frame grows to cover more screen. The player's zoom (bigMapZoom) multiplies on top of the settled crop afterwards (T-053).")]
    private float eyeRevealScale = 1.35f;

    private const string ContentName = "MapContent";
    private const string MapSpaceName = "MapSpace";
    private const string MapArtName = "Art";
    private const string MarkerLayerName = "Markers";

    private MapDefinition definition;
    private MapIconCatalog catalog;
    private RectTransform contentRoot;
    private RectTransform mapSpaceRoot;
    private RectTransform markerLayer;
    private Image baseImage;
    private RectTransform placeholderLabelRect;
    private Framing framing = Framing.Minimap;

    private float framingScale = 1f;
    private float lastAppliedScale;
    private float bigMapZoom = 1f;
    private Vector2 bigMapPan;

    // T-074 step 2 reveal state: the unscaled start time (-1 = idle), and the two values the
    // reveal drives - the crop multiplier (1 at open, medium/open at rest) and the Eye group scale.
    private RectTransform authoredEyeGroup;
    private float revealStartedUnscaled = -1f;
    private float revealCropFactor = 1f;
    private float revealEyeScale = 1f;

    // T-074: the player's content-space point at the moment the big map opened. The world is paused
    // while the map is up, so the crop centre is frozen at open and read from here - the BigMap
    // branch of ApplyFraming is also called with Vector3.zero on pan/zoom/placement changes, so it
    // cannot recompute the centre from its playerWorld argument.
    private Vector2 bigMapCenterContent;
    private Vector2 bigMapZoomCenter;
    private bool bigMapZoomCenterFrozen;

    private readonly Dictionary<MapIconType, Queue<RectTransform>> pools = new Dictionary<MapIconType, Queue<RectTransform>>();

    // Authored-canvas state (T-069 step 3, decision C). Not serialized: bound at scene load from
    // the instantiated per-area prefab by BuildAuthored, reset by Teardown.
    private bool authored;
    private GameObject authoredInstance;
    private RectTransform authoredBigViewport;
    private RectTransform pupilViewport;
    private GameObject pupilMaskGO;
    private RectTransform authoredPinRoot;
    private MapPinFit solvedFit;
    private WorldMapAreaConfig areaConfig;
    private MapPin[] calibrationPins;

    /// <summary>True when the content was bound from an authored per-area prefab instead of being
    /// built at runtime (T-069 step 3).</summary>
    public bool IsAuthored => authored;

    /// <summary>The root of the authored per-area canvas this view is bound onto, or null on the
    /// legacy path. MapToggle reparents the big eye under it on scenes that ship an authored map
    /// (2026-12-07): one canvas, one scale mode, and the eye immune to the HUD's fades.</summary>
    public GameObject AuthoredInstance => authoredInstance;

    /// <summary>The display surface for the authored path: the prefab's WorldMapAreaConfig when
    /// present. One area reads exactly one surface (authored -> prefab, legacy -> definition), so
    /// the two can never disagree inside an area (2026-12-05: knobs moved onto the canvas).</summary>
    private WorldMapAreaConfig Cfg => areaConfig;

    private float CropMetres => authored && areaConfig != null ? areaConfig.MinimapCropMetres : (definition != null ? definition.MinimapCropMetres : 110f);

    /// <summary>T-074 step 2: the crop the reveal settles on, in world metres. Authored reads the
    /// area config - the knob lives on the canvas like every other framing knob; the legacy
    /// definition carries no such knob, so it falls back to a multiple of its minimap crop.</summary>
    private float MediumCropMetres => authored && areaConfig != null
        ? areaConfig.BigMapMediumCropMetres
        : (definition != null ? definition.MinimapCropMetres * 2.4f : CropMetres * 2.4f);

    /// <summary>The minimap crop radius in world metres for the authored path (cull + goal clamp).</summary>
    public float AuthoredCropRadiusMetres => CropMetres * 0.5f;

    /// <summary>Which way the player-tier art points, from the authored config when present.</summary>
    public float MarkerArtFacingDegrees => authored && areaConfig != null ? areaConfig.MarkerArtFacingDegrees : (definition != null ? definition.MarkerArtFacingDegrees : 180f);

    /// <summary>Raised when the map-space to viewport scale changes, i.e. on a framing switch.
    /// <see cref="MapService"/> re-sizes the live markers in response; marker *positions* are
    /// untouched, which is the invariant D-11 Q1 locks.</summary>
    public event Action FramingScaleChanged;

    public bool IsBuilt => contentRoot != null;
    public RectTransform ContentRoot => contentRoot;
    public RectTransform MarkerLayer => markerLayer;
    public MapDefinition Definition => definition;
    public Framing CurrentFraming => framing;

    /// <summary>Current map-space to viewport-unit scale of the content root.</summary>
    public float FramingScale => framingScale;

    /// <summary>Size of whichever viewport is showing, in that viewport's own units.</summary>
    public Vector2 ViewportSize => ActiveViewport == null ? Vector2.zero : ActiveViewport.rect.size;

    public float BigMapZoom => bigMapZoom;

    private RectTransform ActiveViewport => framing == Framing.Minimap
        ? minimapViewport
        : (authored ? (pupilViewport != null ? pupilViewport : authoredBigViewport) : bigMapViewpport);

    /// <summary>Builds the content root under the active viewport. Safe to call again: it rebuilds
    /// from scratch, which is what a scene change or a definition change needs.</summary>
    public void Build(MapDefinition newDefinition, MapIconCatalog newCatalog)
    {
        if (newDefinition == null)
        {
            Debug.LogError($"{name} cannot build a map: no MapDefinition was supplied.", this);
            return;
        }

        if (minimapViewport == null || bigMapViewpport == null)
        {
            Debug.LogError($"{name} needs both viewports assigned - EyeUI_Small/Minimap and EyeUI_BIG/Canvas.", this);
            return;
        }

        definition = newDefinition;
        catalog = newCatalog;
        Teardown();

        // The hierarchy is the whole reason the two framings can never disagree, and why the
        // Whole map placement knobs move the art and its pins together:
        //
        //   contentRoot - framing ONLY: scale (crop or fit x zoom) and offset (follow or pan)
        //     MapSpace  - Whole map placement: offset, rotation and scale of the picture as one
        //       Art     - the drawing, stretched over the world rectangle
        //       Markers - every pin, still written in raw map-space coordinates by MapService
        //
        // A pin is placed once, in map space, and no view ever re-places it (D-11 Q1). Moving
        // MapSpace therefore cannot desync the minimap from the big map: there is one pin layer and
        // both framings look at the same one.
        GameObject contentGO = new GameObject(ContentName, typeof(RectTransform), typeof(CanvasRenderer));
        contentGO.transform.SetParent(minimapViewport, false);
        contentRoot = (RectTransform)contentGO.transform;
        contentRoot.anchorMin = new Vector2(0.5f, 0.5f);
        contentRoot.anchorMax = new Vector2(0.5f, 0.5f);
        contentRoot.pivot = new Vector2(0.5f, 0.5f);
        contentRoot.sizeDelta = definition.PlacedContentSize;
        contentRoot.localRotation = Quaternion.identity;

        GameObject mapSpaceGO = new GameObject(MapSpaceName, typeof(RectTransform));
        mapSpaceGO.transform.SetParent(contentRoot, false);
        mapSpaceRoot = (RectTransform)mapSpaceGO.transform;
        mapSpaceRoot.anchorMin = new Vector2(0.5f, 0.5f);
        mapSpaceRoot.anchorMax = new Vector2(0.5f, 0.5f);
        mapSpaceRoot.pivot = new Vector2(0.5f, 0.5f);
        mapSpaceRoot.sizeDelta = definition.ContentSize;

        GameObject artGO = new GameObject(MapArtName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        artGO.transform.SetParent(mapSpaceRoot, false);
        RectTransform artRect = (RectTransform)artGO.transform;
        artRect.anchorMin = new Vector2(0.5f, 0.5f);
        artRect.anchorMax = new Vector2(0.5f, 0.5f);
        artRect.pivot = new Vector2(0.5f, 0.5f);
        artRect.sizeDelta = definition.ContentSize;

        baseImage = artGO.GetComponent<Image>();
        baseImage.sprite = definition.BaseMap;
        baseImage.type = Image.Type.Simple;
        baseImage.preserveAspect = false;
        baseImage.color = Color.white;
        baseImage.raycastTarget = false;

        GameObject markersGO = new GameObject(MarkerLayerName, typeof(RectTransform));
        markersGO.transform.SetParent(mapSpaceRoot, false);
        markerLayer = (RectTransform)markersGO.transform;
        markerLayer.anchorMin = new Vector2(0.5f, 0.5f);
        markerLayer.anchorMax = new Vector2(0.5f, 0.5f);
        markerLayer.pivot = new Vector2(0.5f, 0.5f);
        markerLayer.sizeDelta = Vector2.zero;
        markerLayer.localScale = Vector3.one;

        framing = Framing.Minimap;
        bigMapZoom = Mathf.Clamp(definition.BigMapMinZoom, definition.BigMapMinZoom, definition.BigMapMaxZoom);
        bigMapPan = Vector2.zero;

        BuildPlaceholderLabel();
        // The node is brand new, so its transform must be written even when the knobs happen to
        // match what the previous node was given: drop the write-guard first.
        placementApplied = false;
        ApplyWholeMapPlacement();
        ApplyFraming(Vector3.zero);
        EnsureMouseDriver();
    }

    private Vector2 lastPlacedOffset;
    private float lastPlacedRotation;
    private float lastPlacedScale;
    private bool placementApplied;

    /// <summary>
    /// T-069 step 3 (decision C): bind onto an AUTHORED per-area canvas instead of building the
    /// hierarchy at runtime. The prefab carries the art, the PinRoot with the 2 calibration pins,
    /// the Markers layer and - by decision C - the eye itself (frame, lids, blink) plus the two
    /// viewports, all on ONE canvas with ONE scale mode, outside the HUD. Content is built once
    /// and only this class ever writes the container's scale/offset (D-11 Q1): the single content
    /// root is reparented between the masked minimap crop and the full-screen viewport, exactly as
    /// the legacy path reparents its runtime-built root.
    ///
    /// Returns false - having logged loudly - ONLY when the prefab is missing contract parts
    /// (BigViewport, MapContent/Art, PinRoot, Markers); the caller then falls back to the legacy
    /// runtime-built path. A failed solve-time guard or a refused two-pin fit no longer returns
    /// false: the canvas binds UNCALIBRATED instead - placeholder mode: art, eye group, pan/zoom,
    /// no markers (HasUsableCalibration is false, so MapService's one visibility seam skips the
    /// marker pass), and the refusal still logs loudly. 2026-12-10, user report: pressing M in
    /// Village froze time and hid the HUD but showed no eye and no map - the legacy fallback draws
    /// into EyeUI_BIG, which sits under the HUD CanvasGroup MapToggle hides while the map is up,
    /// and its eye node is empty, so a scene whose pins are not set yet drew NOTHING at all.
    /// </summary>
    public bool BuildAuthored(GameObject authoredGO, MapDefinition newDefinition, MapIconCatalog newCatalog)
    {
        if (authoredGO == null || newDefinition == null || newCatalog == null)
        {
            Debug.LogError(name + ": BuildAuthored needs the instantiated area prefab, a definition and a catalog; got " + (authoredGO == null ? "no prefab instance" : "null parts") + ".", this);
            return false;
        }

        Teardown();

        authoredInstance = authoredGO;
        authoredBigViewport = authoredGO.transform.Find("BigViewport") as RectTransform;
        authoredPinRoot = authoredGO.transform.Find("MapContent/Art/PinRoot") as RectTransform;
        RectTransform authoredMarkers = authoredGO.transform.Find("MapContent/Art/Markers") as RectTransform;
        RectTransform authoredArt = authoredGO.transform.Find("MapContent/Art") as RectTransform;

        if (authoredBigViewport == null || authoredPinRoot == null || authoredMarkers == null || authoredArt == null)
        {
            Debug.LogError(name + ": the authored prefab '" + authoredGO.name + "' is missing parts of the authored-canvas contract (BigViewport, MapContent/Art, MapContent/Art/PinRoot, MapContent/Art/Markers). Falling back to the legacy runtime-built map (T-069 step 3).", this);
            authoredInstance = null;
            return false;
        }

        contentRoot = authoredGO.transform.Find("MapContent") as RectTransform;
        markerLayer = authoredMarkers;
        baseImage = authoredArt.GetComponent<Image>();
        definition = newDefinition;
        catalog = newCatalog;

        MapPin[] pins = authoredGO.GetComponentsInChildren<MapPin>(true);
        if (pins.Length != 2)
        {
            Debug.LogError(name + ": authored prefab '" + authoredGO.name + "' carries " + pins.Length + " MapPin components, not exactly 2 (D-21 Q2). Falling back to the legacy path (T-069 section 6).", this);
            authoredInstance = null;
            return false;
        }

        areaConfig = authoredGO.GetComponent<WorldMapAreaConfig>();
        float minSep = 100f, minS = 0.0005f, maxS = 0.005f;
        if (areaConfig != null)
        {
            minSep = areaConfig.MinSeparationMetres;
            minS = areaConfig.MinScale;
            maxS = areaConfig.MaxScale;
        }
        else
        {
            Debug.LogWarning(name + ": authored prefab '" + authoredGO.name + "' has no WorldMapAreaConfig; using the default guards (100 m separation, scale 5e-4..5e-3). Author one per area (T-069 section 6).", this);
        }

        // T-069 section 6 solve-time guard: a pin that cannot reach its anchor (missing object,
        // missing MapMarker) must not solve against a stale serialized snapshot. ValidateForSolve
        // logs the specific problem and carries the stale-position drift warning.
        //
        // 2026-12-10: a failed guard or a refused fit no longer bails out to the legacy path - the
        // canvas binds UNCALIBRATED (placeholder mode: art + eye + pan/zoom, no markers - see the
        // method doc for why the legacy fallback draws nothing on rolled-out scenes). The loud
        // error stays: this state is "calibration pending", not normal.
        bool fitOk = true;
        for (int i = 0; i < pins.Length; i++)
        {
            if (!pins[i].ValidateForSolve())
            {
                Debug.LogError(name + ": pin " + i + " of the authored canvas '" + authoredGO.name + "' failed the solve-time guard for scene '" + gameObject.scene.name + "'. Drawing the canvas UNCALIBRATED - art and eye, no markers - until both pins are anchored and dragged onto their landmarks (T-069 section 6).", this);
                fitOk = false;
                break;
            }
        }

        if (fitOk)
        {
            solvedFit = MapPinFit.Solve(
                new MapPinPair(pins[0].SnapshotWorldPosition.x, pins[0].SnapshotWorldPosition.z, pins[0].CanvasPosition.x, pins[0].CanvasPosition.y),
                new MapPinPair(pins[1].SnapshotWorldPosition.x, pins[1].SnapshotWorldPosition.z, pins[1].CanvasPosition.x, pins[1].CanvasPosition.y),
                minSep, minS, maxS, -180f, 180f);
            if (!solvedFit.Success)
            {
                Debug.LogError(name + ": refused the two-pin fit for scene '" + gameObject.scene.name + "': " + solvedFit.FailureReason + " Drawing the canvas UNCALIBRATED - art and eye, no markers - until the pins are fixed (T-069 section 6).", this);
                fitOk = false;
            }
        }
        if (!fitOk) solvedFit = default(MapPinFit);

        authored = true;
        framing = Framing.Minimap;
        bigMapZoom = Mathf.Clamp(definition.BigMapMinZoom, definition.BigMapMinZoom, definition.BigMapMaxZoom);
        bigMapPan = Vector2.zero;

        calibrationPins = pins;
        for (int i = 0; i < pins.Length; i++)
            pins[i].ApplyIcon(catalog.Get(pins[i].IconType));

        // The calibration pins display at the area's STATIC marker size (2026-12-05 request) - but
        // COMPENSATED, through the same seam as the live markers: bug reported 2026-12-10, the pins
        // were written here RAW while SetMarkerSize divides by framingScale, so at the big map's
        // scale the pins drew about twice the on-screen size of every icon (70 configured -> pins
        // sizeDelta 70, icons 35.6, i.e. pins 137 on-screen). lastAppliedScale is forced to -1 so
        // the first ApplyFraming re-runs the sizing with the real framingScale even if the stale
        // value happens to equal the new one and would not fire the event.
        lastAppliedScale = -1f;
        ApplyCalibrationPinSizes();

        // The pins are calibration UI, not player-facing content (user decision 2026-12-10): they
        // exist for the designer to drag onto landmarks in the EDITOR, and what proves the fit at
        // runtime is the projected icons landing on their landmarks - the teleport icons under the
        // pins are the visible evidence, at their own compensated sizes. Hidden here, after the
        // solve and the sizing have read them; leaving play mode restores the authored active
        // state, and the editor never runs this path, so the dragging workflow is untouched.
        for (int i = 0; i < calibrationPins.Length; i++)
            if (calibrationPins[i] != null) calibrationPins[i].gameObject.SetActive(false);

        authoredEyeGroup = authoredGO.transform.Find("Eye") as RectTransform;
        if (authoredEyeGroup == null)
            Debug.LogError(name + ": the authored canvas '" + authoredGO.name + "' has no 'Eye' node, so the T-074 reveal cannot scale the eye while the crop widens - the reveal will still widen the crop. Author an 'Eye' RectTransform at the iris centre holding PupilMask and 'parpado grande' (T-074 step 2).", this);

        EnsurePupilMask();
        EnsureMouseDriver();
        EnsureEyeOverlaysDoNotEatRays();

        if (solvedFit.Success)
            Debug.Log(name + " bound the authored canvas '" + authoredGO.name + "' for scene '" + gameObject.scene.name + "': scale " + solvedFit.Scale.ToString("E3", System.Globalization.CultureInfo.InvariantCulture) +
                      " normalised units per metre, rotation " + solvedFit.RotationDegrees.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " deg, separation " +
                      solvedFit.WorldSeparationMetres.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " m (T-069 step 3, decision C).", this);
        else
            Debug.LogWarning(name + " bound the authored canvas '" + authoredGO.name + "' for scene '" + gameObject.scene.name + "' UNCALIBRATED: drawing art and eye, no markers, whole-art framing. The marker pass reads HasUsableCalibration, which stays false until the two-pin fit succeeds - fix the pins and reload (T-069 section 6).", this);
        return true;
    }

    /// <summary>T-074: bind the AUTHORED pupil-mask node on the canvas - the eye's opening - as the
    /// BigMap viewport. The node, its circle sprite and its Mask are authored in the scene (and, from
    /// step 3, on the per-area prefab) so the editor shows exactly what the runtime clips to, and a
    /// designer seats it on the iris by dragging it: position and size live on its RectTransform,
    /// never in code knobs. Nothing here creates, re-seats or fills in anything - a missing or
    /// half-authored node is named loudly in the console and the scene is left alone, the same rule
    /// MapToggle.ValidateAuthoredEyeOrder applies to the eye order (2026-12-07). Without a usable
    /// node the big map falls back to the unclipped viewport and this error is the only signal.</summary>
    private void EnsurePupilMask()
    {
        if (authoredInstance == null || pupilViewport != null) return;

        RectTransform pupil = FindByName(authoredInstance.transform, "PupilMask");
        if (pupil == null)
        {
            Debug.LogError(name + ": the authored canvas '" + authoredInstance.name + "' has no 'PupilMask' node, so the big map cannot be clipped to the eye's opening and draws unclipped. Author the node as a child of the canvas's 'Eye' group - RectTransform + Image (circle sprite) + Mask with showMaskGraphic off - placed BEFORE 'parpado grande', then seat it on the iris in the editor (T-074).", this);
            return;
        }

        Mask mask = pupil.GetComponent<Mask>();
        Image img = pupil.GetComponent<Image>();
        if (mask == null || img == null || img.sprite == null)
        {
            Debug.LogError(name + ": the authored 'PupilMask' node on '" + authoredInstance.name + "' is incomplete - Mask " + (mask != null ? "ok" : "MISSING") + ", Image " + (img != null ? "ok" : "MISSING") + ", sprite " + (img != null && img.sprite != null ? "ok" : "MISSING") + ". The node must carry all three (Mask with showMaskGraphic off so the circle is never drawn); the runtime will not fill them in. Fix the node in the editor (T-074).", this);
            return;
        }

        // A stray Scene-view gizmo drag once saved the mask at scale 0 (2026-12-09): every node
        // under it - the whole map - then drew nothing and the player saw only fondo, with a clean
        // console. The reveal scales the Eye PARENT, never this node, so anything but 1 here is
        // authored corruption: name it and refuse to bind, instead of silently drawing nothing.
        if ((pupil.localScale - Vector3.one).sqrMagnitude > 0.0001f)
        {
            Debug.LogError(name + ": the authored 'PupilMask' node on '" + authoredInstance.name + "' has localScale " + pupil.localScale + ", but the eye mask must sit at scale 1 - the reveal scales its 'Eye' parent, not this node. At any other scale the clip is the wrong size, and at zero the map draws nothing at all. Fix the node's scale in the editor (T-074).", this);
            return;
        }

        pupilMaskGO = pupil.gameObject;
        pupilViewport = pupil;
    }

    /// <summary>Finds a descendant at ANY depth by name. <c>Transform.Find</c> with a simple name
    /// only matches DIRECT children (recursion needs a '/' path), and the pupil mask lives one
    /// level deeper now that the eye parts sit under the 'Eye' group (T-074 step 2) - measured
    /// 2026-12-09: the bind logged "no PupilMask node" and the big map silently lost its clip.</summary>
    private static RectTransform FindByName(UnityEngine.Transform root, string childName)
    {
        RectTransform[] all = root.GetComponentsInChildren<RectTransform>(true);
        for (int i = 0; i < all.Length; i++)
            if (all[i].name == childName) return all[i];
        return null;
    }

    /// <summary>The solved two-pin fit of the authored canvas; default on the legacy path.</summary>
    public MapPinFit SolvedFit => solvedFit;

    /// <summary>The authored canvas's PinRoot; null on the legacy path.</summary>
    public RectTransform AuthoredPinRoot => authoredPinRoot;

    /// <summary>The calibration gate that follows the path: the authored canvas is usable when its
    /// two-pin fit solved; the legacy one when the definition carries calibration.</summary>
    public bool HasUsableCalibration => authored ? solvedFit.Success : (definition != null && definition.HasCalibration);

    /// <summary>
    /// The one projection seam MapService uses: a world position to a position in CONTENT space -
    /// authored pixels through the solved fit, or map-space metres on the legacy path. The player
    /// arrow's facing consumes differences of these, exactly as MapService always has (T-069 §3).
    /// </summary>
    public bool TryProjectToContentPx(Vector3 world, out Vector2 contentPoint)
    {
        contentPoint = Vector2.zero;

        if (authored)
        {
            float mx, my;
            if (!solvedFit.TryProject(world.x, world.z, out mx, out my)) return false;
            // The fit solves world -> canvas pixels DIRECTLY now (the pins store their RectTransform
            // Pos X / Pos Y, not a normalised space), so a projected point IS its content-space
            // position - no rect size anywhere in the path.
            contentPoint = new Vector2(mx, my);
            return true;
        }

        if (definition == null) return false;
        contentPoint = definition.WorldToMapPoint(world);
        return true;
    }

    /// <summary>T-074: the one world-to-content-point seam for a crop centre. Authored reads the
    /// solved fit's content pixels; legacy applies the whole-map placement, because a crop centre is
    /// measured against the VIEWPORT (the placed picture), exactly as the minimap's is. Returns the
    /// content centre, or zero when there is nothing to project onto.</summary>
    private Vector2 ProjectWorldToContent(Vector3 world)
    {
        if (authored)
        {
            Vector2 px;
            if (TryProjectToContentPx(world, out px)) return px;
            return Vector2.zero;
        }

        if (definition == null) return Vector2.zero;
        return definition.ApplyMapPlacement(definition.WorldToMapPoint(world));
    }

    /// <summary>Writes the definition's Whole map placement knobs to the MapSpace node, which is the
    /// shared parent of the drawing and the marker layer. That parenting IS the feature: offset,
    /// rotation and scale reach the art and every pin at once, while <see cref="MapService"/> keeps
    /// writing raw map-space positions and calibration stays untouched.
    ///
    /// ⚠️ This MUST stay in step with <see cref="ApplyFraming"/>, which re-centres the crop through
    /// <see cref="MapDefinition.ApplyMapPlacement"/> every frame. Applying it only at build time was
    /// the bug the user reported on 11/15/2026: dragging Map Rotation or Map Scale while playing
    /// moved the crop and left the picture behind, so the player's pin slid off the art. It is
    /// therefore called from <see cref="LateUpdate"/> (both framings) and from the head of
    /// <see cref="ApplyFraming"/> (whichever runs first in a frame wins the sync, and the second
    /// call is free because of the guard below).
    ///
    /// Write-only-on-change, the house pattern from T-046 wave 1: three comparisons per frame, and
    /// zero transform writes while nothing moves.</summary>
    private bool ApplyWholeMapPlacement()
    {
        if (mapSpaceRoot == null || definition == null) return false;

        Vector2 offset = definition.MapOffset;
        float rotation = definition.MapRotationDegrees;
        float scale = definition.MapScaleMultiplier;

        if (placementApplied && offset == lastPlacedOffset
            && Mathf.Approximately(rotation, lastPlacedRotation)
            && Mathf.Approximately(scale, lastPlacedScale))
            return false;

        lastPlacedOffset = offset;
        lastPlacedRotation = rotation;
        lastPlacedScale = scale;
        placementApplied = true;

        mapSpaceRoot.anchoredPosition = offset;
        mapSpaceRoot.localRotation = Quaternion.Euler(0f, 0f, rotation);
        mapSpaceRoot.localScale = Vector3.one * scale;

        // Nothing measures contentRoot.rect (the framing maths reads the definition and the
        // viewport), so this is cosmetic - but it costs nothing here and stops the next reader
        // assuming the size is deliberately stale.
        if (contentRoot != null)
            contentRoot.sizeDelta = definition.PlacedContentSize;

        return true;
    }

    /// <summary>Keeps the MapSpace node honest with the asset every frame, in both framings. The big
    /// map deliberately does NOT re-apply framing per frame (nothing moves while the player just
    /// looks at it), so without this a placement knob edited while the big map is open would land on
    /// the crop maths only, and the art would only follow when something panned or zoomed.
    ///
    /// A placement change also re-fits the big map, because its fit divides by
    /// <see cref="MapDefinition.PlacedContentSize"/>: turn the drawing and the box it must fit inside
    /// changes shape. The minimap needs nothing extra - it is re-framed every frame anyway.</summary>
    private void LateUpdate()
    {
        if (!IsBuilt) return;
        bool placementChanged = ApplyWholeMapPlacement();
        bool revealChanged = AdvanceReveal();
        if (framing == Framing.BigMap && (placementChanged || revealChanged))
            ApplyFraming(Vector3.zero);
    }

    /// <summary>T-074 step 2: advance the eye-grow reveal one frame and say whether the crop or the
    /// eye scale changed, so LateUpdate knows when to re-apply framing. Runs on UNSCALED time because
    /// the world is paused while the map is up. Smoothstep in, holds at the medium crop and the eye
    /// scale once finished - <c>bigMapZoom</c> keeps multiplying on top afterwards, so the player's
    /// zoom (T-053) is never disturbed by the reveal having settled.</summary>
    private bool AdvanceReveal()
    {
        if (revealStartedUnscaled < 0f) return false;
        float t = revealSeconds > 0.0001f ? (Time.unscaledTime - revealStartedUnscaled) / revealSeconds : 1f;
        if (t > 1f) t = 1f;
        float eased = t * t * (3f - 2f * t);
        float newCrop = Mathf.Lerp(1f, MediumCropMetres / Mathf.Max(0.0001f, CropMetres), eased);
        float newEye = Mathf.Lerp(1f, eyeRevealScale, eased);
        bool changed = !Mathf.Approximately(newCrop, revealCropFactor) || !Mathf.Approximately(newEye, revealEyeScale);
        revealCropFactor = newCrop;
        revealEyeScale = newEye;
        if (authoredEyeGroup != null) authoredEyeGroup.localScale = Vector3.one * revealEyeScale;
        if (t >= 1f) revealStartedUnscaled = -1f; // settled: stop waking LateUpdate every frame
        return changed;
    }

    /// <summary>A placeholder definition has no calibration, so it shows the drawing plus a label
    /// and nothing else (D-11 Q5). The label follows the active viewport rather than the content, so
    /// it stays centred and legible in the small window as well as on the big map.</summary>
    private void BuildPlaceholderLabel()
    {
        if (definition.HasCalibration || string.IsNullOrEmpty(definition.PlaceholderLabel)) return;

        GameObject labelGO = new GameObject("PlaceholderLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelGO.transform.SetParent(minimapViewport, false);
        placeholderLabelRect = (RectTransform)labelGO.transform;
        placeholderLabelRect.anchorMin = new Vector2(0.5f, 0.5f);
        placeholderLabelRect.anchorMax = new Vector2(0.5f, 0.5f);
        placeholderLabelRect.pivot = new Vector2(0.5f, 0.5f);
        placeholderLabelRect.sizeDelta = new Vector2(Mathf.Min(320f, minimapViewport.rect.width), 60f);
        placeholderLabelRect.localScale = Vector3.one;

        TextMeshProUGUI text = labelGO.GetComponent<TextMeshProUGUI>();
        text.text = definition.PlaceholderLabel;
        text.fontSize = 32f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(0.15f, 0.13f, 0.1f, 1f);
        text.raycastTarget = false;
    }

    public void Teardown()
    {
        if (contentRoot != null)
            Destroy(contentRoot.gameObject);
        if (authored && authoredInstance != null)
            Destroy(authoredInstance);

        authored = false;
        authoredInstance = null;
        authoredBigViewport = null;
        authoredEyeGroup = null;
        revealStartedUnscaled = -1f;
        revealCropFactor = 1f;
        revealEyeScale = 1f;
        if (pupilMaskGO != null) Destroy(pupilMaskGO);
        pupilMaskGO = null;
        pupilViewport = null;
        authoredPinRoot = null;
        solvedFit = default(MapPinFit);
        areaConfig = null;
        calibrationPins = null;

        contentRoot = null;
        mapSpaceRoot = null;
        markerLayer = null;
        baseImage = null;
        placementApplied = false;
        if (placeholderLabelRect != null) Destroy(placeholderLabelRect.gameObject);
        placeholderLabelRect = null;
        pools.Clear();
    }

    /// <summary>Switches which viewport shows the content. The eye animation covers the swap, so
    /// re-parenting here is invisible and markers keep their map-space positions.</summary>
    public void SetFraming(Framing target, Vector3 playerWorld)
    {
        if (!IsBuilt) return;
        framing = target;
        // T-074: freeze the big map's crop centre at open. The world is paused while the map is up,
        // so the player cannot move and the centre stays valid for the whole time the map is open.
        if (target == Framing.BigMap)
        {
            bigMapCenterContent = ProjectWorldToContent(playerWorld);
            // T-074: the zoom is NOT armed here - the open chain calls BeginReveal once the big
            // eye has finished opening, so the sequence reads closed eye, open, then zoom
            // (2026-12-09 user direction). Until then the map holds its open crop.
            revealStartedUnscaled = -1f;
            revealCropFactor = 1f;
            revealEyeScale = 1f;
            bigMapZoomCenterFrozen = false;
        }
        else
        {
            // Closed: everything the reveal drove goes back to rest. The authored canvas is off
            // from here, so the snap is never seen; the next open replays the reveal from zero.
            revealStartedUnscaled = -1f;
            revealCropFactor = 1f;
            revealEyeScale = 1f;
            if (authoredEyeGroup != null) authoredEyeGroup.localScale = Vector3.one;
        }
        ApplyFraming(playerWorld);
    }

    /// <summary>T-074: arms the eye-grow zoom. <see cref="SetFraming"/> deliberately does NOT
    /// start it: the open chain (MapToggle) calls this once the big eye has finished opening, so
    /// the sequence reads closed eye, open, then zoom (2026-12-09 user direction). Until it is
    /// armed the big map simply holds its open crop - which is exactly the closed-eye beat.</summary>
    public void BeginReveal()
    {
        if (!IsBuilt || framing != Framing.BigMap) return;
        revealStartedUnscaled = Time.unscaledTime;
        revealCropFactor = 1f;
        revealEyeScale = 1f;
    }

    /// <summary>Per-frame follow of the player while in the minimap framing.</summary>
    public void FollowPlayer(Vector3 playerWorld)
    {
        if (!IsBuilt || framing != Framing.Minimap) return;
        ApplyFraming(playerWorld);
    }

    /// <summary>The one place the content root's scale and offset are written.</summary>
    public void ApplyFraming(Vector3 playerWorld)
    {
        if (!IsBuilt) return;

        // Sync the placement node BEFORE any framing maths, so the picture and the crop centre can
        // never be computed from two different values of Map Offset / Rotation / Scale. Free when
        // nothing changed (see ApplyWholeMapPlacement).
        ApplyWholeMapPlacement();

        // The authored canvas only owns the screen while the big map is open: in the minimap
        // framing the single content root lives in the HUD's window, and an empty overlay canvas
        // would sit over the world for nothing (T-069 step 3, decision D). Toggled on the CANVAS
        // component, not the GameObject: a scene-placed instance (decision A) ships with its canvas
        // off so the editor's game view stays clear, and the framing is what turns it on.
        if (authored && authoredInstance != null)
        {
            UnityEngine.Canvas authoredCanvas = authoredInstance.GetComponent<UnityEngine.Canvas>();
            bool wantActive = framing == Framing.BigMap;
            if (authoredCanvas != null && authoredCanvas.enabled != wantActive) authoredCanvas.enabled = wantActive;
        }

        RectTransform viewport = ActiveViewport;
        if (viewport == null) return;

        if (contentRoot.parent != viewport)
            contentRoot.SetParent(viewport, false);

        if (placeholderLabelRect != null && placeholderLabelRect.parent != viewport)
        {
            placeholderLabelRect.SetParent(viewport, false);
            placeholderLabelRect.anchoredPosition = Vector2.zero;
            placeholderLabelRect.localScale = Vector3.one;
        }

        // The PLACED box (turned AND magnified): what the pan clamp must keep covering the window.
        // The big-map fit uses FitContentSize instead - scale included there would cancel the knob.
        // Authored path: the content root's own rect IS the content (art pixels), no placement knobs.
        Vector2 content = authored ? contentRoot.rect.size : definition.PlacedContentSize;
        Vector2 window = viewport.rect.size;

        if (framing == Framing.Minimap)
        {
            // Map space is metres (see MapDefinition.ContentSize), so the crop window is simply
            // MinimapCropMetres of it wide. MapScaleMultiplier does NOT belong here: it is on the
            // MapSpace node below contentRoot, so it magnifies the content inside this window
            // instead - which is why a bigger map shows fewer world metres, and why MapService
            // divides the cull radius by it.
            // Authored path: the window is a fixed number of ART pixels - crop metres times the
            // solved pixels-per-metre - because the content is authored pixels, not metres.
            // Placeholder mode (authored but no solved fit - pins not yet validated, 2026-12-10):
            // there is no pixels-per-metre to turn crop metres through, so the window shows the
            // WHOLE art fitted - a static thumbnail; no player follow, because the marker pass is
            // off until the fit exists.
            float cropUnits = authored && !solvedFit.Success
                ? WholeArtCropUnits(content, window)
                : CropMetres * (authored ? solvedFit.Scale : 1f);
            framingScale = cropUnits > 0.0001f ? window.x / cropUnits : 1f;

            // Centre on the player's point WITH the whole-map placement applied, or turning the map
            // would slide the art out from under the pin. The pin itself needs no correction - it is
            // a child of MapSpace, so it turns and scales with the drawing by construction. A
            // MapOffset therefore cancels here (the crop follows the placed player): the offset is a
            // big-map knob, while rotation and scale read on both framings.
            Vector2 playerMapPoint;
            if (authored)
            {
                if (!TryProjectToContentPx(playerWorld, out playerMapPoint)) playerMapPoint = Vector2.zero;
            }
            else
            {
                playerMapPoint = definition.ApplyMapPlacement(definition.WorldToMapPoint(playerWorld));
            }
            Vector2 offset = -playerMapPoint * framingScale;
            if (clampMinimapToContent)
                offset = ClampOffset(offset, content * framingScale, window);

            contentRoot.localScale = Vector3.one * framingScale;
            contentRoot.anchoredPosition = offset;
            baseImage.raycastTarget = false;
        }
        else
        {
            // T-074 (design request 2026-12-08): the big map OPENS AS A PLAYER-CENTRED CROP - the
            // same crop the minimap uses - instead of the whole drawing fitted to the screen. It is
            // centred on bigMapCenterContent (frozen at open; the world is paused while the map is
            // up), scaled so cropUnits of content fill the window, and bigMapZoom multiplies on top
            // for the reveal and the future free zoom (D-11 Q7 / T-053). Pan still moves the crop.
            //
            // The crop size is CropMetres for now (the minimap's knob), so the big map opens on the
            // very same world area as the HUD window, much larger. The reveal (T-074 step 2) will
            // animate this toward the medium crop. Authored content is pixels (crop metres through
            // the solved pixels-per-metre); legacy content is map-space metres (factor 1).
            // Placeholder mode: the WHOLE art fitted (the reveal still animates the zoom-out on
            // top of it); calibrated mode keeps the player-centred crop above.
            float cropUnits = (authored && !solvedFit.Success
                ? WholeArtCropUnits(content, window)
                : CropMetres * (authored ? solvedFit.Scale : 1f)) * revealCropFactor;
            float cropScale = cropUnits > 0.0001f ? window.x / cropUnits : 1f;
            framingScale = cropScale * bigMapZoom;

            // T-074: the zoom freezes its centre at open - the content-local point sitting at the
            // window centre on the first frame (clamped or not, that is the point the player
            // actually sees centred) - and every later frame scales around THAT point:
            // offset = pan - centre * scale. Re-deriving the offset from bigMapCenterContent plus
            // a per-frame ClampOffset made the view slide sideways while the scale changed (the
            // clamp bound moves with the scale), which read as "zooms to the side" instead of a
            // pure zoom (measured 2026-12-09).
            if (!bigMapZoomCenterFrozen)
            {
                Vector2 openOffset = ClampOffset(bigMapPan - bigMapCenterContent * framingScale, content * framingScale, window);
                bigMapZoomCenter = -openOffset / Mathf.Max(0.0001f, framingScale);
                bigMapZoomCenterFrozen = true;
            }

            contentRoot.localScale = Vector3.one * framingScale;
            contentRoot.anchoredPosition = bigMapPan - bigMapZoomCenter * framingScale;
            baseImage.raycastTarget = true;
        }

        if (!Mathf.Approximately(lastAppliedScale, framingScale))
        {
            lastAppliedScale = framingScale;
            // The calibration pins ride the same seam as the live markers: MapService re-sizes the
            // markers through the event below, and the pins - which live under the same scaled
            // content root - are re-sized here, so the two can never drift apart in size again
            // (bug 2026-12-10) and a pin keeps its screen size across framings, reveal and zoom.
            ApplyCalibrationPinSizes();
            if (FramingScaleChanged != null)
                FramingScaleChanged();
        }
    }

    /// <summary>The content width that fits the WHOLE art box inside the window on the tighter
    /// axis: framingScale = window.x / cropUnits must be <= both window.x/content.x and
    /// window.y/content.y, so cropUnits = max(content.x, content.y * window.x / window.y).
    /// Placeholder mode only (authored canvas, no solved fit - 2026-12-10).</summary>
    private static float WholeArtCropUnits(Vector2 content, Vector2 window)
    {
        if (content.x <= 0.0001f || content.y <= 0.0001f || window.y <= 0.0001f) return 1f;
        return Mathf.Max(content.x, content.y * (window.x / window.y));
    }

    /// <summary>Pan and zoom touch the framing transform only, never a marker's map-space
    /// position (D-11 Q7).</summary>
    public void AddPan(Vector2 deltaViewportUnits)
    {
        if (!IsBuilt || framing != Framing.BigMap) return;
        // T-075: the mouse driver is AddPan's first caller (T-053 measured zero since 11/15), so the
        // clamp it never needed before lands here: the proposed pan is kept only so far as the content
        // keeps covering the window - a drag cannot push the drawing into the void. The open chain and
        // SetFraming keep their proven maths untouched; T-053 item 4's "pan pinned until the content
        // overflows" blind spot still stands and is simply the clamp doing its job (a level whose crop
        // equals its drawing pans ~0).
        bigMapPan = ClampPan(bigMapPan + deltaViewportUnits, framingScale);
        ApplyFraming(Vector3.zero);
    }

    public void AddZoom(float multiplier)
    {
        if (!IsBuilt || framing != Framing.BigMap) return;
        bigMapZoom = Mathf.Clamp(bigMapZoom * multiplier, definition.BigMapMinZoom, definition.BigMapMaxZoom);
        ApplyFraming(Vector3.zero);
    }

    /// <summary>
    /// T-075/T-053 item 3: zoom while HOLDING STILL the content point under the given anchor, in
    /// viewport units relative to the window centre. AddZoom scales about the point frozen at open,
    /// which for a mouse reads as "zooms toward the middle of the opening crop" - the broken feel
    /// T-053 warned about. Derived from the frozen-centre equation ApplyFraming writes,
    /// pos(p) = (p - C)*s + pan: keeping the anchor's content point under v while s scales by k
    /// gives pan' = k*pan + (1-k)*v, applied BEFORE the clamp, exactly as AddPan's is.
    /// </summary>
    public void AddZoomAt(Vector2 anchorViewportUnits, float multiplier)
    {
        if (!IsBuilt || framing != Framing.BigMap || definition == null) return;

        float targetZoom = Mathf.Clamp(bigMapZoom * multiplier, definition.BigMapMinZoom, definition.BigMapMaxZoom);
        float k = targetZoom / Mathf.Max(0.0001f, bigMapZoom);
        if (Mathf.Approximately(k, 1f)) return; // already at a limit: nothing moves, no marker pass fires

        bigMapZoom = targetZoom;
        // The new framing scale is the old one times k: framingScale == cropScale * bigMapZoom holds
        // between ApplyFraming calls because the zoom only ever changes inside these two methods.
        bigMapPan = ClampPan(bigMapPan * k + anchorViewportUnits * (1f - k), framingScale * k);
        ApplyFraming(Vector3.zero);
    }

    /// <summary>
    /// Keeps a proposed pan so the drawn content still covers the window (ClampOffset's rule, which
    /// centres when the content is smaller than the window). Only the driver-facing paths call this;
    /// the open chain keeps its maths untouched. Without the frozen centre there is nothing to clamp
    /// against yet, so the proposal passes through unchanged.
    /// </summary>
    private Vector2 ClampPan(Vector2 proposedPan, float newFramingScale)
    {
        if (!bigMapZoomCenterFrozen || ActiveViewport == null || definition == null) return proposedPan;

        Vector2 content = authored ? contentRoot.rect.size : definition.PlacedContentSize;
        Vector2 window = ActiveViewport.rect.size;
        Vector2 offset = ClampOffset(proposedPan - bigMapZoomCenter * newFramingScale, content * newFramingScale, window);
        return offset + bigMapZoomCenter * newFramingScale;
    }

    /// <summary>
    /// T-075: puts the big map's mouse driver on the drawing's own Image. That graphic is already the
    /// big map's raycast target (ApplyFraming writes baseImage.raycastTarget per framing), so the
    /// driver hears pointer events exactly while the map is up, and nothing is spawned, authored or
    /// re-ordered. Idempotent: Build can follow a failed BuildAuthored on the same content.
    /// </summary>
    private void EnsureMouseDriver()
    {
        if (baseImage == null) return;
        if (baseImage.GetComponent<BigMapMouseInput>() == null)
            baseImage.gameObject.AddComponent<BigMapMouseInput>();
    }

    /// <summary>
    /// T-075 (second pass, user report "the map doesn't work"): the eye's visual overlays must never
    /// eat the map's pointer events. Measured in Forest play mode 12/09: the ray at the iris centre
    /// hit [parpado grande depth=54] [Art depth=2] [fondo depth=0], and uGUI dispatches to the
    /// FRONTMOST hit only - so the eyelid's rect (raycastTarget=1 from the authored default, and a
    /// rect test counts transparent pixels) swallowed every drag and every wheel notch before it
    /// could reach the Art image that carries BigMapMouseInput. Both overlays are pure decoration -
    /// nothing on them is ever clicked - so the bind turns them off here, beside the driver that
    /// needs them gone. The canvas is disabled outside the big map, so there is nothing to restore;
    /// the next open re-runs this. The legacy runtime-built path has no authored overlays and needs
    /// nothing. If an eyelid ever gets a button ON it, this is the line to revisit - say so loudly
    /// in that task rather than deleting it silently.
    /// </summary>
    private void EnsureEyeOverlaysDoNotEatRays()
    {
        if (authoredEyeGroup == null) return;
        DisableRaysUnder(authoredEyeGroup, "fondo");
        DisableRaysUnder(authoredEyeGroup, "parpado grande");
    }

    /// <summary>Turns every Graphic's raycastTarget off under one named direct child. Silent when the
    /// child is absent - the eye-order contract (MapToggle.ValidateAuthoredEyeOrder) already names a
    /// missing overlay loudly, and this method must not duplicate that warning.</summary>
    private static void DisableRaysUnder(Transform parent, string childName)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            if (parent.GetChild(i).name != childName) continue;
            foreach (UnityEngine.UI.Graphic g in parent.GetChild(i).GetComponents<UnityEngine.UI.Graphic>())
                g.raycastTarget = false;
        }
    }

    public void ResetBigMapView()
    {
        bigMapZoom = Mathf.Clamp(definition.BigMapMinZoom, definition.BigMapMinZoom, definition.BigMapMaxZoom);
        bigMapPan = Vector2.zero;
    }

    /// <summary>Takes a marker RectTransform of this icon type from the pool, creating one only when
    /// the pool is empty. Callers must never destroy what they get back - release it.</summary>
    public RectTransform AcquireMarker(MapIconType iconType)
    {
        if (!IsBuilt) return null;

        Sprite sprite = catalog == null ? null : catalog.Get(iconType);
        if (sprite == null) return null;

        if (!pools.TryGetValue(iconType, out Queue<RectTransform> pool))
        {
            pool = new Queue<RectTransform>();
            pools[iconType] = pool;
        }

        RectTransform rect = null;
        while (rect == null && pool.Count > 0)
            rect = pool.Dequeue();

        if (rect == null)
        {
            GameObject markerGO = new GameObject("Marker_" + iconType, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            rect = (RectTransform)markerGO.transform;
            Image image = markerGO.GetComponent<Image>();
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.raycastTarget = false;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        Image target = rect.GetComponent<Image>();
        if (target != null)
        {
            target.sprite = sprite;
            target.color = Color.white;
        }

        rect.SetParent(markerLayer, false);
        rect.localRotation = Quaternion.identity;
        return rect;
    }

    public void ReleaseMarker(MapIconType iconType, RectTransform rect)
    {
        if (rect == null) return;

        rect.gameObject.SetActive(false);

        if (!pools.TryGetValue(iconType, out Queue<RectTransform> pool))
        {
            pool = new Queue<RectTransform>();
            pools[iconType] = pool;
        }

        // Bounded, so a scene that stops using an icon type hands its rectangles back instead of
        // holding them for the rest of the play session.
        if (pool.Count < poolCapPerIconType)
            pool.Enqueue(rect);
        else
            Destroy(rect.gameObject);
    }

    /// <summary>Sizes a marker in viewport units, compensating for the framing scale so the same
    /// drawing reads the same size in the minimap and on the big map.</summary>
    public void SetMarkerSize(RectTransform rect, Vector2 viewportUnits)
    {
        if (rect == null) return;
        float compensation = framingScale > 0.0001f ? 1f / framingScale : 1f;
        rect.sizeDelta = viewportUnits * compensation;
    }

    /// <summary>Sizes the two calibration pins on the authored canvas: the area's STATIC marker
    /// size, compensated by the framing scale EXACTLY like the live markers through SetMarkerSize.
    /// The pins live under the same scaled content root as the marker layer, so this is what makes
    /// a pin and a static-tier icon read at the same on-screen size - and what keeps that size
    /// constant across the minimap, the big map, the reveal and the player's zoom. Re-run from the
    /// FramingScaleChanged seam in ApplyFraming, the same way MapService re-sizes the markers.
    /// (Bug 2026-12-10: the pins used to be written raw at bind time while the markers were
    /// compensated, so they drew about twice the configured size at the big map's scale.)</summary>
    private void ApplyCalibrationPinSizes()
    {
        if (!authored || calibrationPins == null || calibrationPins.Length == 0) return;

        float staticSize = areaConfig != null ? areaConfig.StaticMarkerSize
            : (definition != null ? definition.GetMarkerSize(MapMarkerTier.Static) : 34f);
        float compensation = framingScale > 0.0001f ? 1f / framingScale : 1f;
        Vector2 size = new Vector2(staticSize, staticSize) * compensation;

        for (int i = 0; i < calibrationPins.Length; i++)
        {
            if (calibrationPins[i] == null) continue;
            RectTransform pinRect = calibrationPins[i].GetComponent<RectTransform>();
            if (pinRect != null) pinRect.sizeDelta = size;
        }
    }

    /// <summary>The marker's box in viewport units: the tier size on the definition, times that
    /// definition's global Marker Size Multiplier, times this pin's own multiplier on
    /// <see cref="MapMarker"/>, times the quest-goal bump. One square box, because the icon is fitted
    /// inside it with its own proportions (see <c>AcquireMarker</c>).
    ///
    /// Whole-map MapScaleMultiplier is deliberately NOT here: the pin is a child of the MapSpace node
    /// that carries it, so the glyph scales with the picture through the hierarchy, without this
    /// number having to know about it.</summary>
    public Vector2 GetMarkerSizeUnits(MapMarker marker)
    {
        if (definition == null || marker == null) return Vector2.zero;

        WorldMapAreaConfig cfg = authored ? areaConfig : null;
        float tierSize = cfg != null ? cfg.GetMarkerSize(marker.Tier) : definition.GetMarkerSize(marker.Tier);
        // The authored surface dropped its global multiplier (2026-12-05): Forest's x1.5 is folded
        // into the prefab tier sizes instead. The legacy definition keeps its multiplier.
        float globalMult = cfg != null ? 1f : definition.MarkerSizeMultiplier;
        float size = tierSize * globalMult * marker.SizeMultiplier;

        if (marker.IsGoal)
            size *= cfg != null ? cfg.GoalMarkerMultiplier : definition.GoalMarkerMultiplier;

        return Vector2.one * size;
    }

    /// <summary>Keeps the content covering the window when it is bigger than the window, and centred
    /// when it is smaller.</summary>
    private static Vector2 ClampOffset(Vector2 desired, Vector2 contentSize, Vector2 windowSize)
    {
        float maxX = Mathf.Max(0f, (contentSize.x * 0.5f) - (windowSize.x * 0.5f));
        float maxY = Mathf.Max(0f, (contentSize.y * 0.5f) - (windowSize.y * 0.5f));
        return new Vector2(Mathf.Clamp(desired.x, -maxX, maxX), Mathf.Clamp(desired.y, -maxY, maxY));
    }
}
