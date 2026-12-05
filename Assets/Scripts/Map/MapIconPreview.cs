using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Editor-only preview aids for the design team (2026-12-05 request): sample tier icons sitting
/// on the authored canvas, sized LIVE from this area's WorldMapAreaConfig so tweaking a tier
/// size shows immediately without entering play mode. The node carries the runtime gate in
/// Awake(): the previews are switched off the moment the game starts, so nothing ships; in the
/// editor the Update tick keeps them visible, present and sized.
///
/// The node and its two children are ordinary RectTransforms while editing - move them anywhere
/// on the canvas; the gate hides the whole node at runtime regardless of where it sits.
/// </summary>
public class MapIconPreview : MonoBehaviour
{
    private void Awake()
    {
        // Runtime gate: the preview aids never ship into the game. The gate hides the dedicated
        // child node, not the host - the host carries real content.
        Transform preview = transform.Find("EditorPreview");
        if (preview != null) preview.gameObject.SetActive(false);
    }

#if UNITY_EDITOR
    /// <summary>Public refresh entry for other editor-time consumers (WorldMapAreaConfig.OnValidate
    /// pushes knob changes here so the previews never wait on an editor tick).</summary>
    public void RefreshPreviews()
    {
        if (Application.isPlaying) return;
        EnsurePreviews();
    }

    private void OnEnable()
    {
        // Run once on load/enable so the previews exist without waiting for an editor tick
        // (an idle, backgrounded editor does not run MonoBehaviour Update reliably).
        if (!Application.isPlaying) EnsurePreviews();
    }

    private void Update()
    {
        if (Application.isPlaying) return;
        EnsurePreviews();
    }

    private void EnsurePreviews()
    {
        WorldMapAreaConfig cfg = GetComponentInParent<WorldMapAreaConfig>();
        if (cfg == null) return;

        MapSceneBinder binder = UnityEngine.Object.FindFirstObjectByType<MapSceneBinder>();
        if (binder == null || binder.IconCatalog == null) return;

        if (!gameObject.activeSelf) gameObject.SetActive(true);

        Transform node = transform.Find("EditorPreview");
        if (node == null)
        {
            GameObject go = new GameObject("EditorPreview", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            ((RectTransform)go.transform).anchoredPosition = new Vector2(-700f, 450f);
            UnityEditor.EditorUtility.SetDirty(go);
            node = go.transform;
        }

        if (!node.gameObject.activeSelf) node.gameObject.SetActive(true);

        EnsureChild(node, "Preview_Dynamic", binder.IconCatalog.Get(MapIconType.Enemy), cfg.DynamicMarkerSize, new Vector2(-90f, 0f));
        EnsureChild(node, "Preview_Player", binder.IconCatalog.Get(MapIconType.MainCharacter), cfg.PlayerMarkerSize, Vector2.zero);
    }

    private void EnsureChild(Transform parent, string name, Sprite sprite, float size, Vector2 pos)
    {
        Transform t = parent.Find(name);
        if (t == null)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            t = go.transform;
            Image im = go.GetComponent<Image>();
            im.preserveAspect = true;
            im.raycastTarget = false;
            ((RectTransform)t).anchoredPosition = pos;
            UnityEditor.EditorUtility.SetDirty(go);
        }

        Image img = t.GetComponent<Image>();
        if (img == null) return;

        if (sprite != null && img.sprite != sprite) img.sprite = sprite;

        Vector2 want = new Vector2(size, size);
        RectTransform rr = t as RectTransform;
        if (rr != null && rr.sizeDelta != want)
        {
            rr.sizeDelta = want;
            UnityEditor.EditorUtility.SetDirty(t.gameObject);
        }
    }
#endif
}