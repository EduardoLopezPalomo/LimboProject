using UnityEngine;

namespace WildPoly.AnimatedAnimals
{
    /// <summary>
    /// Dolly zoom toward the podium ground (spawn point), so small animals stay framed.
    /// </summary>
    public class CameraControl : MonoBehaviour
    {
        public Camera cam;
        [Tooltip("Ground / spawn point to zoom toward. If empty, uses PodiumPreview.spawnTransform.")]
        public Transform focusTarget;
        public Vector3 focusOffset = Vector3.zero;

        public float zoomSpeed = 8f;
        public float zoomDistance = 0.5f;
        [Tooltip("Closest distance from focus to camera.")]
        public float minDistance = 2.2f;
        [Tooltip("Farthest distance from focus to camera.")]
        public float maxDistance = 12f;

        private float currentDistance;
        private float targetDistance;
        private Vector3 directionFromFocus = Vector3.forward;
        private Vector3 cameraLocalOffset;
        private PodiumPreview podiumPreview;
        private bool initialized;

        private void Start()
        {
            Initialize();
        }

        private void Initialize()
        {
            if (cam == null)
                cam = GetComponentInChildren<Camera>();

            if (cam == null)
                return;

            cameraLocalOffset = cam.transform.localPosition;
            var focus = GetFocusWorld();
            var camWorld = transform.TransformPoint(cameraLocalOffset);
            var toCam = camWorld - focus;
            var dist = toCam.magnitude;
            if (dist < 0.001f)
            {
                directionFromFocus = Vector3.Normalize(new Vector3(1f, 0.3f, 1f));
                dist = 6.5f;
            }
            else
            {
                directionFromFocus = toCam / dist;
            }

            currentDistance = Mathf.Clamp(dist, minDistance, maxDistance);
            targetDistance = currentDistance;
            initialized = true;
            ApplyRigPosition(currentDistance);
        }

        private void Update()
        {
            if (!initialized)
                Initialize();
            if (!initialized)
                return;

            Zoom();
        }

        private void Zoom()
        {
            var scrollDelta = PointerInput.ScrollDelta;
            if (scrollDelta > 0f)
                targetDistance = Mathf.Max(minDistance, targetDistance - zoomDistance);
            else if (scrollDelta < 0f)
                targetDistance = Mathf.Min(maxDistance, targetDistance + zoomDistance);

            currentDistance = Mathf.Lerp(currentDistance, targetDistance, Time.deltaTime * zoomSpeed);
            ApplyRigPosition(currentDistance);
        }

        private void ApplyRigPosition(float distance)
        {
            var focus = GetFocusWorld();
            transform.position =
                focus + directionFromFocus * distance - transform.rotation * cameraLocalOffset;
        }

        private Vector3 GetFocusWorld()
        {
            if (focusTarget != null)
                return focusTarget.position + focusOffset;

            if (podiumPreview == null)
                podiumPreview = FindAnyObjectByType<PodiumPreview>();

            if (podiumPreview != null && podiumPreview.spawnTransform != null)
                return podiumPreview.spawnTransform.position + focusOffset;

            return focusOffset;
        }
    }
}
