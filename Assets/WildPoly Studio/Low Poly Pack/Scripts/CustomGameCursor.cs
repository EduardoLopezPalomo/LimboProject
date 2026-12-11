using UnityEngine;

namespace WildPoly.AnimatedAnimals
{
    public class CustomGameCursor : MonoBehaviour
    {
        [SerializeField] Texture2D normalCursorTexture;
        [SerializeField] Texture2D pressedCursorTexture;
        [SerializeField] Vector2 hotspot;
        [SerializeField] float maxCursorHeight = 48f;
        [SerializeField] CursorMode cursorMode = CursorMode.Auto;

        Texture2D normalCursorRuntime;
        Texture2D pressedCursorRuntime;
        Vector2 normalHotspotRuntime;
        Vector2 pressedHotspotRuntime;
        bool isPressed;

        void OnEnable()
        {
            isPressed = false;
            normalCursorRuntime = PrepareCursorTexture(normalCursorTexture, out normalHotspotRuntime);
            pressedCursorRuntime = PrepareCursorTexture(pressedCursorTexture, out pressedHotspotRuntime);
            ApplyCursor(false);
        }

        void OnDisable()
        {
            ResetCursor();
            DestroyRuntimeTextures();
        }

        void Update()
        {
            var pressed = PointerInput.IsPressed;
            if (pressed == isPressed)
                return;

            isPressed = pressed;
            ApplyCursor(isPressed);
        }

        void ApplyCursor(bool pressed)
        {
            var texture = pressed ? pressedCursorRuntime : normalCursorRuntime;
            var activeHotspot = pressed ? pressedHotspotRuntime : normalHotspotRuntime;

            if (texture == null)
            {
                texture = normalCursorRuntime ?? pressedCursorRuntime;
                activeHotspot = normalHotspotRuntime != Vector2.zero
                    ? normalHotspotRuntime
                    : pressedHotspotRuntime;
            }

            if (texture == null)
                return;

            Cursor.visible = true;
            Cursor.SetCursor(texture, activeHotspot, cursorMode);
        }

        void ResetCursor()
        {
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        }

        void DestroyRuntimeTextures()
        {
            if (normalCursorRuntime != null && normalCursorRuntime != normalCursorTexture)
                Destroy(normalCursorRuntime);

            if (pressedCursorRuntime != null && pressedCursorRuntime != pressedCursorTexture)
                Destroy(pressedCursorRuntime);

            normalCursorRuntime = null;
            pressedCursorRuntime = null;
            normalHotspotRuntime = Vector2.zero;
            pressedHotspotRuntime = Vector2.zero;
        }

        Texture2D PrepareCursorTexture(Texture2D source, out Vector2 scaledHotspot)
        {
            scaledHotspot = Vector2.zero;
            if (source == null)
                return null;

            var readable = CreateCpuReadableCopy(source);
            if (readable == null)
                return null;

            var ownsReadable = readable != source;
            var scale = maxCursorHeight > 0f ? maxCursorHeight / readable.height : 1f;

            if (scale < 1f)
            {
                var width = Mathf.Max(1, Mathf.RoundToInt(readable.width * scale));
                var height = Mathf.Max(1, Mathf.RoundToInt(readable.height * scale));
                var resized = ResizeTexture(readable, width, height);

                if (ownsReadable)
                    Destroy(readable);

                scaledHotspot = hotspot * scale;
                return resized;
            }

            scaledHotspot = hotspot;
            return readable;
        }

        static Texture2D ResizeTexture(Texture2D source, int width, int height)
        {
            var renderTexture = RenderTexture.GetTemporary(
                width,
                height,
                0,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB);

            Graphics.Blit(source, renderTexture);

            var resized = CopyRenderTextureToTexture2D(renderTexture, width, height);
            ReleaseTemporaryRenderTexture(renderTexture);

            return resized;
        }

        static Texture2D CreateCpuReadableCopy(Texture2D source)
        {
            if (source == null)
                return null;

            if (source.isReadable)
                return source;

            var renderTexture = RenderTexture.GetTemporary(
                source.width,
                source.height,
                0,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB);

            Graphics.Blit(source, renderTexture);

            var readable = CopyRenderTextureToTexture2D(renderTexture, source.width, source.height);
            ReleaseTemporaryRenderTexture(renderTexture);

            return readable;
        }

        static Texture2D CopyRenderTextureToTexture2D(RenderTexture renderTexture, int width, int height)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = renderTexture;

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();

            RenderTexture.active = previous;
            return texture;
        }

        static void ReleaseTemporaryRenderTexture(RenderTexture renderTexture)
        {
            if (RenderTexture.active == renderTexture)
                RenderTexture.active = null;

            RenderTexture.ReleaseTemporary(renderTexture);
        }
    }
}
