using UnityEngine;

/// <summary>
/// The fork cursor (T-084, design request 2026-12-12): replaces the IMAGE of the OS arrow
/// everywhere the cursor is visible, from one Inspector-tunable asset.
///
/// WHY A SCRIPTABLEOBJECT PLUS A BOOT HOOK
/// Cursor.SetCursor is global app state that survives scene loads, so ONE early apply covers the
/// gameplay scenes and the menu-only scenes alike; the only question was where the tunables live
/// so that a single Inspector edit reaches every code path. A Settings asset answers that: the
/// fields are edited in the Inspector on the asset, and the [RuntimeInitializeOnLoadMethod] hook
/// applies them once after the first scene load - in the editor and in player builds (the repo
/// already uses this hook shape in Layers.cs and in WildPoly's DualInputBootstrap). No component
/// has to be placed in any scene or prefab, which is what keeps the menu-only scenes (no player,
/// no UiCursorController) covered without per-scene wiring. The asset lives under
/// Assets/Resources because that is the only path runtime code can load a global singleton from
/// without wiring; this is the project's first Resources folder.
///
/// WHAT IT DELIBERATELY DOES NOT TOUCH
/// Cursor.visible / Cursor.lockState stay the exclusive property of UiCursorController (T-075,
/// D-12): gameplay still locks and hides the cursor, registered panels still show it. This class
/// swaps the image only. The repo's other SetCursor caller - third-party WildPoly
/// CustomGameCursor - writes Cursor.visible = true and is referenced only from the pack's demo
/// scene; it stays dead on purpose, its stray write being the rival-writer pattern T-075 removed.
///
/// WHY THE SIZE AND THE TILT ARE FIELDS AND NOT BAKED PNGS
/// Unity draws cursors 1:1 and the fork art is 566x1445 px, so a baked "cursor size" PNG would
/// freeze the choice. cursorHeight scales a runtime copy instead, and cursorAngle tilts it - the
/// user found the perfectly vertical fork weird (feedback 12/12/2026). The downscale is a
/// premultiplied box-average, NOT a straight-alpha bilinear blit: at ~22x reduction a bilinear
/// blit bleeds the transparent background's black into the thin gaps between the tines and
/// merges them into a stubby mass that reads as "too wide" (same feedback). Box-averaging in
/// premultiplied space keeps the gaps open. The sprite import is NOT Read/Write enabled, so the
/// CPU copy comes from a temporary RT + ReadPixels. Everything is cached and rebuilt only when a
/// field actually changes. Hotspot is normalized 0-1 over the sprite, origin top-left, so
/// (0.5, 0) = the middle tine tip, the fork's pointing end; it is carried through the rotation so
/// the tip stays under the OS cursor position at any angle.
///
/// COLOR: the temporary RT and the result both carry the project color space's sRGB flag
/// (QualitySettings.colorSpace), so the blit + readback round trip stores the same encoded bytes
/// the source texture carries and the cursor cannot gamma-shift under or over-expose the art.
/// </summary>
[CreateAssetMenu(menuName = "Ciro/Fork Cursor Settings", fileName = "ForkCursorSettings")]
public class ForkCursorSettings : ScriptableObject
{
    [Tooltip("Fork art drawn as the cursor. Default: the rectangular crop of the HUD weapon-selector fork.")]
    public Sprite cursorSprite;

    [Tooltip("On-screen height of the cursor in pixels. Unity draws cursors 1:1, so the source art is scaled to this height, keeping the aspect ratio.")]
    public float cursorHeight = 64f;

    [Tooltip("Pointing point, normalized 0-1 over the sprite, origin top-left. (0.5, 0) = the middle tine tip.")]
    public Vector2 hotspot = new Vector2(0.5f, 0f);

    [Tooltip("Tilt in degrees; positive leans the tine tips to the right (clockwise on screen), 0 = perfectly vertical. The canvas grows to fit the rotated fork and the hotspot follows the tip.")]
    public float cursorAngle = 20f;

    [Tooltip("Auto uses the hardware cursor when the platform allows it; SoftwareOnly is the safe choice for alpha-heavy art.")]
    public CursorMode cursorMode = CursorMode.Auto;

    /// <summary>True once the boot hook has run (editor play mode and player builds), for probes.</summary>
    public static bool BootHookRan { get; private set; }

    /// <summary>The settings asset the boot hook applied, null when none was found.</summary>
    public static ForkCursorSettings Applied { get; private set; }

    /// <summary>The scaled texture currently installed as the cursor image, null when none was built.</summary>
    public static Texture2D InstalledTexture { get; private set; }

    private Texture2D cachedScaled;
    private Sprite cachedSprite;
    private float cachedHeight = -1f;
    private float cachedAngle = -1f;
    private Vector2 cachedHotspot = Vector2.zero;
    private CursorMode cachedMode;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallAtBoot()
    {
        BootHookRan = true;

        ForkCursorSettings settings = Resources.Load<ForkCursorSettings>("ForkCursorSettings");
        if (settings == null)
        {
            Debug.LogWarning("ForkCursorSettings: no asset at Assets/Resources/ForkCursorSettings.asset, so the OS arrow stays the cursor. Create one (Create > Ciro > Fork Cursor Settings) to get the fork cursor.");
            return;
        }

        settings.Apply();
    }

    /// <summary>
    /// Builds the scaled copy of the sprite and installs it as the cursor image. Idempotent: a
    /// second call with unchanged fields neither rebuilds nor re-sets the cursor.
    /// </summary>
    public void Apply()
    {
        if (cursorSprite == null || cursorSprite.texture == null)
        {
            Debug.LogWarning($"{name}: no cursorSprite assigned, so the cursor image is left alone.", this);
            return;
        }

        int targetHeight = Mathf.RoundToInt(cursorHeight);
        if (targetHeight <= 0)
        {
            Debug.LogWarning($"{name}: cursorHeight must be positive (got {cursorHeight}), so the cursor image is left alone.", this);
            return;
        }

        bool unchanged = cachedScaled != null
            && cachedSprite == cursorSprite
            && Mathf.Approximately(cachedHeight, cursorHeight)
            && Mathf.Approximately(cachedAngle, cursorAngle)
            && cachedHotspot == hotspot
            && cachedMode == cursorMode;
        if (unchanged)
        {
            Applied = this;
            return;
        }

        Texture2D scaled;
        Vector2 hotspotPx;
        BuildCursorTexture(cursorSprite.texture, targetHeight, cursorAngle, hotspot, out scaled, out hotspotPx);
        if (scaled == null) return;

        if (cachedScaled != null) Destroy(cachedScaled);

        cachedScaled = scaled;
        cachedSprite = cursorSprite;
        cachedHeight = cursorHeight;
        cachedAngle = cursorAngle;
        cachedHotspot = hotspot;
        cachedMode = cursorMode;

        Cursor.SetCursor(scaled, hotspotPx, cursorMode);

        Applied = this;
        InstalledTexture = scaled;
    }

    /// <summary>
    /// Builds the cursor texture in two CPU steps from a full-res readable copy of the source
    /// (temporary RT + ReadPixels, because the sprite import is not Read/Write):
    /// 1. a premultiplied box-average downscale to cursorHeight - keeps the thin gaps between the
    ///    tines open instead of bleeding transparent black into them;
    /// 2. a bilinear rotation (premultiplied, so no fringe) into a canvas grown to the rotated
    ///    bounding box, with the normalized hotspot carried through the same rotation.
    /// The result carries the flags Cursor.SetCursor validates: RGBA32, readable (ctor default),
    /// no mip chain, alphaIsTransparency true (runtime textures ship it false).
    /// </summary>
    private static void BuildCursorTexture(Texture2D source, int targetHeight, float angleDeg, Vector2 hotspotNorm, out Texture2D result, out Vector2 hotspotPx)
    {
        result = null;
        hotspotPx = Vector2.zero;

        bool srgb = QualitySettings.activeColorSpace == ColorSpace.Linear;
        int smallWidth = Mathf.Max(1, Mathf.RoundToInt(source.width * (targetHeight / (float)source.height)));
        int smallHeight = Mathf.Max(1, targetHeight);

        // 1a. CPU copy of the full-res source (straight alpha; transparent pixels carry rgb 0).
        RenderTextureDescriptor copyDesc = new RenderTextureDescriptor(source.width, source.height)
        {
            colorFormat = RenderTextureFormat.ARGB32,
            useMipMap = false,
            sRGB = srgb
        };
        RenderTexture copyRt = RenderTexture.GetTemporary(copyDesc);
        Graphics.Blit(source, copyRt);
        Texture2D full = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, !srgb);
        RenderTexture.active = copyRt;
        full.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
        RenderTexture.active = null;
        RenderTexture.ReleaseTemporary(copyRt);
        Color[] srcPixels = full.GetPixels();

        // 1b. Premultiplied box-average downscale.
        float kx = source.width / (float)smallWidth;
        float ky = source.height / (float)smallHeight;
        Color[] smallPixels = new Color[smallWidth * smallHeight];
        for (int y = 0; y < smallHeight; y++)
        {
            int y0 = Mathf.FloorToInt(y * ky);
            int y1 = Mathf.Max(y0 + 1, Mathf.CeilToInt((y + 1) * ky));
            for (int x = 0; x < smallWidth; x++)
            {
                int x0 = Mathf.FloorToInt(x * kx);
                int x1 = Mathf.Max(x0 + 1, Mathf.CeilToInt((x + 1) * kx));
                float pr = 0f, pg = 0f, pb = 0f, pa = 0f;
                int count = 0;
                for (int sy = y0; sy < y1 && sy < source.height; sy++)
                {
                    for (int sx = x0; sx < x1 && sx < source.width; sx++)
                    {
                        Color c = srcPixels[sy * source.width + sx];
                        pr += c.r * c.a;
                        pg += c.g * c.a;
                        pb += c.b * c.a;
                        pa += c.a;
                        count++;
                    }
                }
                float inv = 1f / Mathf.Max(1, count);
                float avgA = pa * inv;
                if (avgA <= 0.0001f)
                    smallPixels[y * smallWidth + x] = Color.clear;
                else
                    smallPixels[y * smallWidth + x] = new Color(pr * inv / avgA, pg * inv / avgA, pb * inv / avgA, avgA);
            }
        }
        Destroy(full);
        // 2. Rotate into the grown canvas. Positive angle = clockwise on screen (texture space is
        // y-down); the inverse rotation maps each destination pixel back into the small copy.
        float rad = angleDeg * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        int canvasWidth = Mathf.Max(1, Mathf.Abs(Mathf.RoundToInt(smallWidth * cos)) + Mathf.Abs(Mathf.RoundToInt(smallHeight * sin)));
        int canvasHeight = Mathf.Max(1, Mathf.Abs(Mathf.RoundToInt(smallWidth * sin)) + Mathf.Abs(Mathf.RoundToInt(smallHeight * cos)));
        Vector2 centerSmall = new Vector2(smallWidth * 0.5f, smallHeight * 0.5f);
        Vector2 centerCanvas = new Vector2(canvasWidth * 0.5f, canvasHeight * 0.5f);

        Color[] canvasPixels = new Color[canvasWidth * canvasHeight];
        for (int y = 0; y < canvasHeight; y++)
        {
            for (int x = 0; x < canvasWidth; x++)
            {
                Vector2 d = new Vector2(x + 0.5f, y + 0.5f) - centerCanvas;
                Vector2 s = centerSmall + new Vector2(cos * d.x + sin * d.y, -sin * d.x + cos * d.y);
                float fx = s.x - 0.5f;
                float fy = s.y - 0.5f;
                int x0 = Mathf.FloorToInt(fx);
                int y0 = Mathf.FloorToInt(fy);
                float tx = fx - x0;
                float ty = fy - y0;
                float pr = 0f, pg = 0f, pb = 0f, pa = 0f;
                for (int dy = 0; dy <= 1; dy++)
                {
                    for (int dx = 0; dx <= 1; dx++)
                    {
                        int sx = Mathf.Clamp(x0 + dx, 0, smallWidth - 1);
                        int sy = Mathf.Clamp(y0 + dy, 0, smallHeight - 1);
                        Color c = smallPixels[sy * smallWidth + sx];
                        float w = (dx == 0 ? 1f - tx : tx) * (dy == 0 ? 1f - ty : ty);
                        pr += c.r * c.a * w;
                        pg += c.g * c.a * w;
                        pb += c.b * c.a * w;
                        pa += c.a * w;
                    }
                }
                if (pa <= 0.0001f)
                    canvasPixels[y * canvasWidth + x] = Color.clear;
                else
                    canvasPixels[y * canvasWidth + x] = new Color(pr / pa, pg / pa, pb / pa, pa);
            }
        }

        Texture2D outTex = new Texture2D(canvasWidth, canvasHeight, TextureFormat.RGBA32, false, !srgb);
        outTex.SetPixels(canvasPixels);
        outTex.alphaIsTransparency = true;
        outTex.Apply();

        result = outTex;
        Vector2 hs = new Vector2(hotspotNorm.x * smallWidth, hotspotNorm.y * smallHeight) - centerSmall;
        hotspotPx = centerCanvas + new Vector2(cos * hs.x - sin * hs.y, sin * hs.x + cos * hs.y);
    }
}
