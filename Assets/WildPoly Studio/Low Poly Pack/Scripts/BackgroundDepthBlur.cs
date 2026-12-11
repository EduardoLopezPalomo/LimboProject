using UnityEngine;

namespace WildPoly.AnimatedAnimals
{
    [RequireComponent(typeof(Camera))]
    [ExecuteAlways]
    public class BackgroundDepthBlur : MonoBehaviour
    {
        const string DepthBlurPassName = "DepthBlur";

        public Transform focusPoint;
        public float focusDistance = 8f;
        public float focusRange = 2.5f;
        [Range(0f, 3f)] public float blurAmount = 1.4f;
        public Shader blurShader;

        private Camera targetCamera;
        private Material blurMaterial;
        private int depthBlurPass = -1;

        private void OnEnable()
        {
            targetCamera = GetComponent<Camera>();
            targetCamera.depthTextureMode |= DepthTextureMode.Depth;
            DestroyBlurMaterial();
            EnsureMaterial();
            EnsureFocusPoint();
        }

        private void OnDisable()
        {
            DestroyBlurMaterial();
        }

        private void Update()
        {
            if (focusPoint != null)
            {
                focusDistance = Vector3.Dot(
                    focusPoint.position - transform.position,
                    transform.forward);
            }
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (blurAmount <= 0f || blurMaterial == null)
            {
                Graphics.Blit(source, destination);
                return;
            }

            blurMaterial.SetFloat("_FocusDistance", focusDistance);
            blurMaterial.SetFloat("_FocusRange", focusRange);
            blurMaterial.SetFloat("_BlurAmount", blurAmount);

            if (depthBlurPass < 0)
                depthBlurPass = blurMaterial.FindPass(DepthBlurPassName);

            if (depthBlurPass >= 0)
                Graphics.Blit(source, destination, blurMaterial, depthBlurPass);
            else
                Graphics.Blit(source, destination);
        }

        private void EnsureMaterial()
        {
            if (blurShader == null)
                blurShader = Shader.Find("Hidden/WildPoly Studio/BackgroundDepthBlur");

            if (blurShader == null)
                return;

            blurMaterial = new Material(blurShader);
            depthBlurPass = blurMaterial.FindPass(DepthBlurPassName);
        }

        private void DestroyBlurMaterial()
        {
            if (blurMaterial == null)
                return;

            if (Application.isPlaying)
                Destroy(blurMaterial);
            else
                DestroyImmediate(blurMaterial);

            blurMaterial = null;
            depthBlurPass = -1;
        }

        private void EnsureFocusPoint()
        {
            if (focusPoint != null)
                return;

            var podiumPreview = FindAnyObjectByType<PodiumPreview>();
            if (podiumPreview != null)
                focusPoint = podiumPreview.spawnTransform;
        }
    }
}
