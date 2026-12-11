using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace WildPoly.AnimatedAnimals
{
    /// <summary>
    /// Unified pointer input for both the legacy Input Manager and the new Input System.
    /// </summary>
    public static class PointerInput
    {
        public static Vector2 Position
        {
            get
            {
                TryGetPointerPosition(out var position);
                return position;
            }
        }

        public static bool WasPressedThisFrame => GetWasPressedThisFrame();

        public static bool WasReleasedThisFrame => GetWasReleasedThisFrame();

        public static bool IsPressed => GetIsPressed();

        public static float ScrollDelta => GetScrollDelta();

        public static bool TryGetPointerPosition(out Vector2 position)
        {
#if ENABLE_INPUT_SYSTEM
            var touchscreen = Touchscreen.current;
            if (touchscreen != null)
            {
                if (touchscreen.primaryTouch.press.isPressed)
                {
                    position = touchscreen.primaryTouch.position.ReadValue();
                    return true;
                }

                for (var i = 0; i < touchscreen.touches.Count; i++)
                {
                    var touch = touchscreen.touches[i];
                    if (touch.press.isPressed)
                    {
                        position = touch.position.ReadValue();
                        return true;
                    }
                }

                if (Mouse.current == null)
                {
                    position = default;
                    return false;
                }
            }

            if (Mouse.current != null)
            {
                position = Mouse.current.position.ReadValue();
                return true;
            }

            position = default;
            return false;
#else
            if (Input.touchCount > 0)
            {
                position = Input.GetTouch(0).position;
                return true;
            }

            position = Input.mousePosition;
            return true;
#endif
        }

        static bool GetWasPressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            return WasTouchscreenPressedThisFrame() ||
                   (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
#else
            if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began)
                return true;

            return Input.GetMouseButtonDown(0);
#endif
        }

        static bool GetWasReleasedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            return WasTouchscreenReleasedThisFrame() ||
                   (Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame);
#else
            if (Input.touchCount > 0)
            {
                var phase = Input.GetTouch(0).phase;
                if (phase == TouchPhase.Ended || phase == TouchPhase.Canceled)
                    return true;
            }

            return Input.GetMouseButtonUp(0);
#endif
        }

        static bool GetIsPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return IsTouchscreenPressed() ||
                   (Mouse.current != null && Mouse.current.leftButton.isPressed);
#else
            if (Input.touchCount > 0)
            {
                var phase = Input.GetTouch(0).phase;
                if (phase == TouchPhase.Began || phase == TouchPhase.Moved || phase == TouchPhase.Stationary)
                    return true;
            }

            return Input.GetMouseButton(0);
#endif
        }

        static float GetScrollDelta()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                var scroll = Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0f)
                    return scroll;
            }

            return GetPinchZoomDelta();
#else
            return Input.GetAxis("Mouse ScrollWheel");
#endif
        }

#if ENABLE_INPUT_SYSTEM
        sealed class PinchZoomState
        {
            public float LastDistance = -1f;
        }

        static readonly PinchZoomState PinchZoom = new PinchZoomState();

        static bool IsTouchscreenPressed()
        {
            var touchscreen = Touchscreen.current;
            if (touchscreen == null)
                return false;

            if (touchscreen.primaryTouch.press.isPressed)
                return true;

            for (var i = 0; i < touchscreen.touches.Count; i++)
            {
                if (touchscreen.touches[i].press.isPressed)
                    return true;
            }

            return false;
        }

        static bool WasTouchscreenPressedThisFrame()
        {
            var touchscreen = Touchscreen.current;
            if (touchscreen == null)
                return false;

            if (touchscreen.primaryTouch.press.wasPressedThisFrame)
                return true;

            for (var i = 0; i < touchscreen.touches.Count; i++)
            {
                if (touchscreen.touches[i].press.wasPressedThisFrame)
                    return true;
            }

            return false;
        }

        static bool WasTouchscreenReleasedThisFrame()
        {
            var touchscreen = Touchscreen.current;
            if (touchscreen == null)
                return false;

            if (touchscreen.primaryTouch.press.wasReleasedThisFrame)
                return true;

            for (var i = 0; i < touchscreen.touches.Count; i++)
            {
                if (touchscreen.touches[i].press.wasReleasedThisFrame)
                    return true;
            }

            return false;
        }

        static float GetPinchZoomDelta()
        {
            var touchscreen = Touchscreen.current;
            if (touchscreen == null || touchscreen.touches.Count < 2)
            {
                PinchZoom.LastDistance = -1f;
                return 0f;
            }

            var touch0 = touchscreen.touches[0];
            var touch1 = touchscreen.touches[1];
            if (!touch0.press.isPressed || !touch1.press.isPressed)
            {
                PinchZoom.LastDistance = -1f;
                return 0f;
            }

            var distance = Vector2.Distance(
                touch0.position.ReadValue(),
                touch1.position.ReadValue());

            if (PinchZoom.LastDistance < 0f)
            {
                PinchZoom.LastDistance = distance;
                return 0f;
            }

            var delta = (PinchZoom.LastDistance - distance) * 0.01f;
            PinchZoom.LastDistance = distance;
            return delta;
        }
#endif
    }
}
