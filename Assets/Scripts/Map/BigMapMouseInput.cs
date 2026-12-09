using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// The mouse half of the big map's pan and zoom (T-075 slice 2 - the deferred input half of T-053):
/// drag to pan, scroll wheel to zoom toward the cursor. MapView.AddPan / AddZoom were built for this
/// and had ZERO callers since 11/15 (T-053's measurement, still standing); this component is the
/// driver that task file asked for, and it drives through MapService's facade - the only seam T-053
/// prescribes - never into the view's internals.
///
/// WHERE IT LIVES
/// MapView adds it to the drawing's own Image (the "Art" node) when it builds or binds a map. That
/// Image is ALREADY the big map's raycast target: MapView.ApplyFraming sets baseImage.raycastTarget
/// = true in the BigMap branch and false in the Minimap one, so the driver receives pointer events
/// exactly while the map owns the screen, and nothing new has to be authored, spawned or re-ordered
/// (the authored-canvas contract stays untouched - a runtime component on the drawing, not a rewrite
/// of the scene).
///
/// ANCHORED ZOOM
/// AddZoom scales about the point frozen at open, which for a mouse would mean "zooms toward the
/// middle of the opening crop" - T-053 item 3 called that out as feeling broken. The driver
/// therefore reports the cursor's position in viewport units and MapView.AddZoomAt does the maths
/// (pan' = k*pan + (1-k)*v, derived from the frozen-centre framing equation pos(p) = (p-C)*s + pan).
///
/// SERVICE RESOLUTION
/// FindFirstObjectByType once per enable - the pattern MapMarker uses for MapService, because
/// MapService deliberately has no static instance (Working Agreement section 4 / T-023). Every
/// handler gates on IsBigMapOpen: the authored canvas is switched by Canvas.enabled rather than
/// SetActive, and a disabled canvas is not a raycast promise this component bets events on.
/// </summary>
public class BigMapMouseInput : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
{
    [SerializeField, Min(0.01f), Tooltip("Zoom step per scroll notch: one notch up multiplies by 1+step, one notch down by its reciprocal. The wheel is discrete, so each notch fires exactly one FramingScaleChanged pass over the markers - T-053 item 6's per-frame storm is a stick-zoom concern, not a wheel one.")]
    private float scrollZoomStep = 0.15f;

    private MapService service;
    private bool serviceWarned;
    private RectTransform viewport;
    private Camera eventCamera;
    private bool cameraLookupDone;
    private bool dragging;
    private Vector2 lastLocalPoint;

    private void OnEnable()
    {
        // The Art node's activeSelf does not change per framing (ApplyFraming re-parents the content,
        // it does not toggle the art), so the component stays enabled and the IsBigMapOpen gate in
        // every handler is what brackets a map session. Drag state still resets on enable.
        dragging = false;
        ResolveService();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (!IsBigMapUp()) return;
        dragging = true;
        lastLocalPoint = ToViewportLocal(eventData.position);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!dragging || !IsBigMapUp()) return;

        Vector2 point = ToViewportLocal(eventData.position);
        Vector2 delta = point - lastLocalPoint;
        lastLocalPoint = point;

        // The content follows the cursor: pan feeds the content root's offset, so a rightward drag
        // (positive delta) moves the drawing right and reveals what sat off its left edge.
        if (delta.sqrMagnitude > 0.000001f) service.PanBigMap(delta);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        dragging = false;
    }

    public void OnScroll(PointerEventData eventData)
    {
        if (!IsBigMapUp()) return;

        // Sign-only: how far a notch reports varies by device and driver; the step is this knob's.
        float multiplier = eventData.scrollDelta.y > 0f
            ? 1f + scrollZoomStep
            : 1f / (1f + scrollZoomStep);

        service.ZoomBigMapAt(ToViewportLocal(eventData.position), multiplier);
    }

    private bool IsBigMapUp()
    {
        return ResolveService() != null;
    }

    private MapService ResolveService()
    {
        if (service != null) return service;

        service = FindFirstObjectByType<MapService>();

        if (service == null && !serviceWarned)
        {
            serviceWarned = true;
            Debug.LogWarning($"{name} found no MapService in the scene, so the big map cannot pan or zoom with the mouse. The drawing still shows - what is missing is the MapManager pair (T-058 M7).", this);
        }

        return service;
    }

    /// <summary>
    /// Screen point to viewport-local units - the same space MapService.PanBigMap and
    /// MapView.AddZoomAt speak. The content root is parented to the active viewport by ApplyFraming,
    /// so its parent IS the rect every pan/zoom number is measured in; the canvas camera is null for
    /// an overlay canvas and the rendering camera for every other mode.
    /// </summary>
    private Vector2 ToViewportLocal(Vector2 screenPoint)
    {
        if (viewport == null)
        {
            MapService svc = ResolveService();
            if (svc == null || svc.View == null || svc.View.ContentRoot == null || svc.View.ContentRoot.parent == null)
                return Vector2.zero;

            viewport = svc.View.ContentRoot.parent as RectTransform;
        }

        if (!cameraLookupDone)
        {
            cameraLookupDone = true;
            Canvas canvas = viewport != null ? viewport.GetComponentInParent<Canvas>() : null;
            eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        }

        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, screenPoint, eventCamera, out local);
        return local;
    }
}