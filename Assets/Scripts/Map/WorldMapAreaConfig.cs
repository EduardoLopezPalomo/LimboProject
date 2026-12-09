using UnityEngine;

/// <summary>
/// T-069 step 3: the per-area fit guards, authored ON the area's prefab next to the pins it
/// guards. They live here and not on the scene's MapView/MapSceneBinder so the area's calibration
/// data travels with the area and never dirties a scene file.
///
/// The 2-pin regime is exactly determined (D-21 Q2), so the residual is identically zero and
/// these bounds plus the separation threshold are the whole safety net (T-069 section 6):
/// the measured close-pins blow-up (12/04/2026: 36 m recovered a 12x scale error) is a live
/// failure mode, not a degenerate one.
/// </summary>
public class WorldMapAreaConfig : MonoBehaviour
{
    [SerializeField, Min(0f), Tooltip("Refuse the fit when the two pins' world separation is under this. Per area, recorded - about 20% of the landmark span is a starting point to measure, not a number to trust (D-21 Q2).")]
    private float minSeparationMetres = 100f;

    [SerializeField, Min(0f), Tooltip("Sanity band on the solved scale (normalised units per world metre), from the art's pixel extent vs the level's world span.")]
    private float minScale = 0.0005f;

    [SerializeField, Tooltip("Upper sanity bound on the solved scale. Must be >= minScale.")]
    private float maxScale = 0.005f;

    public float MinSeparationMetres => minSeparationMetres;
    public float MinScale => minScale;
    public float MaxScale => maxScale;

    [Header("Marker sizes")]
    [SerializeField, Min(1f), Tooltip("Places (shops, portals, camps, quest pins): the side of the SQUARE BOX the icon is fitted into, in screen units at the canvas reference resolution. Same on-screen size in the minimap crop and the big map.")]
    private float staticMarkerSize = 34f;

    [SerializeField, Min(1f), Tooltip("Characters (enemies, NPCs, monsters): the box the icon is fitted into, in screen units. Deliberately smaller than a place so a crowd reads underneath them.")]
    private float dynamicMarkerSize = 26f;

    [SerializeField, Min(1f), Tooltip("The player's own marker: the box the icon is fitted into, in screen units. The biggest of the three.")]
    private float playerMarkerSize = 40f;

    [SerializeField, Min(0.1f), Tooltip("Applied on top of the tier size while a marker is a quest goal.")]
    private float goalMarkerMultiplier = 1.5f;

    [Header("Framing")]
    [SerializeField, Min(1f), Tooltip("World metres across the square HUD window. Smaller = more zoomed in. The most-asked-about feel knob.")]
    private float minimapCropMetres = 110f;

    [SerializeField, Min(1f), Tooltip("T-074 step 2: the MEDIUM crop the eye-grow reveal settles on, in world metres across. The big map opens on MinimapCropMetres and the reveal zooms out to this; the player's free zoom (T-053) multiplies on top of the settled crop. Keep at or above MinimapCropMetres.")]
    private float bigMapMediumCropMetres = 260f;

    [SerializeField, Min(0.05f), Tooltip("Floor of the big-map zoom range AND the value it opens at, as a multiple of the fit-to-screen scale.")]
    private float bigMapMinZoom = 1f;

    [SerializeField, Min(1f), Tooltip("How far in the player may zoom, as a multiple of the fit-to-screen scale.")]
    private float bigMapMaxZoom = 4f;

    [SerializeField, Range(0f, 360f), Tooltip("Which way the PLAYER-tier art points, clockwise from the top of its texture. The antler icon faces down: 180.")]
    private float markerArtFacingDegrees = 180f;

    public float StaticMarkerSize => staticMarkerSize;
    public float DynamicMarkerSize => dynamicMarkerSize;
    public float PlayerMarkerSize => playerMarkerSize;
    public float GoalMarkerMultiplier => goalMarkerMultiplier;
    public float MinimapCropMetres => minimapCropMetres;
    public float BigMapMediumCropMetres => bigMapMediumCropMetres;
    public float BigMapMinZoom => bigMapMinZoom;
    public float BigMapMaxZoom => bigMapMaxZoom;
    public float MarkerArtFacingDegrees => markerArtFacingDegrees;

#if UNITY_EDITOR
        /// <summary>Knob changes must show up the moment they are typed, without waiting on an
        /// editor tick (an idle/backgrounded editor does not run MonoBehaviour Update reliably -
        /// measured 2026-12-05). OnValidate fires on Inspector edits, so it pushes the new sizes
        /// to the calibration pins and refreshes the preview icons right here.</summary>
        private void OnValidate()
        {
            if (Application.isPlaying) return;

            MapPin[] pins = GetComponentsInChildren<MapPin>(true);
            foreach (MapPin p in pins)
            {
                RectTransform rr = p.GetComponent<RectTransform>();
                if (rr != null) rr.sizeDelta = new Vector2(staticMarkerSize, staticMarkerSize);
            }

            MapIconPreview preview = GetComponentInChildren<MapIconPreview>(true);
            if (preview != null) preview.RefreshPreviews();
        }
#endif

    /// <summary>The tier's marker box from THIS surface (the authored canvas), or from the
    /// definition when no area config is present.</summary>
    public float GetMarkerSize(MapMarkerTier tier)
    {
        switch (tier)
        {
            case MapMarkerTier.Static: return staticMarkerSize;
            case MapMarkerTier.Player: return playerMarkerSize;
            case MapMarkerTier.Dynamic:
            default: return dynamicMarkerSize;
        }
    }
}