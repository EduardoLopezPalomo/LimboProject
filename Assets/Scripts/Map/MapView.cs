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

    private readonly Dictionary<MapIconType, Queue<RectTransform>> pools = new Dictionary<MapIconType, Queue<RectTransform>>();

    // Authored-canvas state (T-069 step 3, decision C). Not serialized: bound at scene load from
    // the instantiated per-area prefab by BuildAuthored, reset by Teardown.
    private bool authored;
    private GameObject authoredInstance;
    private RectTransform authoredBigViewport;
    private RectTransform authoredPinRoot;
    private MapPinFit solvedFit;
    private WorldMapAreaConfig areaConfig;

    /// <summary>True when the content was bound from an authored per-area prefab instead of being
    /// built at runtime (T-069 step 3).</summary>
    public bool IsAuthored => authored;

    /// <summary>The display surface for the authored path: the prefab's WorldMapAreaConfig when
    /// present. One area reads exactly one surface (authored -> prefab, legacy -> definition), so
    /// the two can never disagree inside an area (2026-12-05: knobs moved onto the canvas).</summary>
    private WorldMapAreaConfig Cfg => areaConfig;

    private float CropMetres => authored && areaConfig != null ? areaConfig.MinimapCropMetres : (definition != null ? definition.MinimapCropMetres : 110f);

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
        : (authored ? authoredBigViewport : bigMapViewpport);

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
    /// Returns false - having logged loudly - when the prefab is missing parts or the two-pin fit
    /// is refused; the caller then falls back to the legacy runtime-built path.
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

        solvedFit = MapPinFit.Solve(
            new MapPinPair(pins[0].SnapshotWorldPosition.x, pins[0].SnapshotWorldPosition.z, pins[0].CanvasPosition.x, pins[0].CanvasPosition.y),
            new MapPinPair(pins[1].SnapshotWorldPosition.x, pins[1].SnapshotWorldPosition.z, pins[1].CanvasPosition.x, pins[1].CanvasPosition.y),
            minSep, minS, maxS, -180f, 180f);
        if (!solvedFit.Success)
        {
            Debug.LogError(name + ": refused the two-pin fit for scene '" + gameObject.scene.name + "': " + solvedFit.FailureReason + " Falling back to the legacy runtime-built map (T-069 section 6).", this);
            authoredInstance = null;
            return false;
        }

        authored = true;
        framing = Framing.Minimap;
        bigMapZoom = Mathf.Clamp(definition.BigMapMinZoom, definition.BigMapMinZoom, definition.BigMapMaxZoom);
        bigMapPan = Vector2.zero;

        for (int i = 0; i < pins.Length; i++)
        {
            // The calibration pins display at the area's STATIC marker size (2026-12-05 request):
            // what the designer sees on the canvas is the size the map will draw, and it follows
            // the config knob live in the editor (MapPin.Update) and at bind time here.
            float staticSize = areaConfig != null ? areaConfig.StaticMarkerSize : (definition != null ? definition.GetMarkerSize(MapMarkerTier.Static) : 34f);
            RectTransform pinRect = pins[i].GetComponent<RectTransform>();
            if (pinRect != null) pinRect.sizeDelta = new Vector2(staticSize, staticSize);
            pins[i].ApplyIcon(catalog.Get(pins[i].IconType));
        }

        Debug.Log(name + " bound the authored canvas '" + authoredGO.name + "' for scene '" + gameObject.scene.name + "': scale " + solvedFit.Scale.ToString("E3", System.Globalization.CultureInfo.InvariantCulture) +
                  " normalised units per metre, rotation " + solvedFit.RotationDegrees.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " deg, separation " +
                  solvedFit.WorldSeparationMetres.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " m (T-069 step 3, decision C).", this);
        return true;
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
        if (ApplyWholeMapPlacement() && framing == Framing.BigMap)
            ApplyFraming(Vector3.zero);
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
        authoredPinRoot = null;
        solvedFit = default(MapPinFit);
        areaConfig = null;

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
        ApplyFraming(playerWorld);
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
            float cropUnits = CropMetres * (authored ? solvedFit.Scale : 1f);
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
            // Authored canvas (decision D + 2026-12-05): the big map shows the canvas AS THE
            // DESIGNER LAID IT OUT - identity transform (times the player's zoom), no runtime fit
            // and no padding border. Margins on the canvas are the designer's; the runtime must
            // not second-guess them. Pan (T-053) still moves the content within the window.
            if (authored)
            {
                framingScale = bigMapZoom;
                contentRoot.localScale = Vector3.one * framingScale;
                contentRoot.anchoredPosition = ClampOffset(bigMapPan, content * framingScale, window);
                baseImage.raycastTarget = true;
            }
            else
            {
                // FIT against the drawing turned-but-not-magnified. Using the placed box here divided
                // the fit by Map Scale Multiplier while the MapSpace node still multiplied by it, so the
                // art stayed pinned to the frame and only the pins grew - the bug reported 11/15/2026.
                // The clamp two lines below keeps using the PLACED box, because that is what is on screen.
                Vector2 fit = definition.FitContentSize;
                float fitX = fit.x > 0.0001f ? (window.x - definition.BigMapPaddingPixels * 2f) / fit.x : 1f;
                float fitY = fit.y > 0.0001f ? (window.y - definition.BigMapPaddingPixels * 2f) / fit.y : 1f;
                framingScale = Mathf.Max(0.0001f, Mathf.Min(fitX, fitY)) * bigMapZoom;

                contentRoot.localScale = Vector3.one * framingScale;
                contentRoot.anchoredPosition = ClampOffset(bigMapPan, content * framingScale, window);
                baseImage.raycastTarget = true;
            }
        }

        if (!Mathf.Approximately(lastAppliedScale, framingScale))
        {
            lastAppliedScale = framingScale;
            if (FramingScaleChanged != null)
                FramingScaleChanged();
        }
    }

    /// <summary>Pan and zoom touch the framing transform only, never a marker's map-space
    /// position (D-11 Q7).</summary>
    public void AddPan(Vector2 deltaViewportUnits)
    {
        if (!IsBuilt || framing != Framing.BigMap) return;
        bigMapPan += deltaViewportUnits;
        ApplyFraming(Vector3.zero);
    }

    public void AddZoom(float multiplier)
    {
        if (!IsBuilt || framing != Framing.BigMap) return;
        bigMapZoom = Mathf.Clamp(bigMapZoom * multiplier, definition.BigMapMinZoom, definition.BigMapMaxZoom);
        ApplyFraming(Vector3.zero);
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
