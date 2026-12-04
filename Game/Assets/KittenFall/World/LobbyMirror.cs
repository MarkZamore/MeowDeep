using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MeowDeep
{
    [DefaultExecutionOrder(500)]
    [DisallowMultipleComponent]
    public sealed class LobbyMirror : MonoBehaviour
    {
        const float ViewDistance = 6f, UpdateInterval = .125f;
        const int TextureSize = 256;
        public Renderer glass;
        public Vector2 size;
        public Shader shader;

        readonly Plane[] frustum = new Plane[6];
        readonly UniversalRenderPipeline.SingleCameraRequest request = new UniversalRenderPipeline.SingleCameraRequest();
        Camera reflected;
        RenderTexture texture;
        Material reflection, original;
        float nextUpdate;

        void LateUpdate()
        {
            var viewer = ActorStage.PlayerCamera;
            if (!glass || !shader || size.x <= 0 || size.y <= 0 || !viewer || !viewer.isActiveAndEnabled ||
                viewer.gameObject.scene != gameObject.scene)
            {
                RestoreGlass();
                return;
            }
            var offset = viewer.transform.position - transform.position;
            float depth = Vector3.Dot(offset, transform.forward);
            if (depth <= .025f || offset.sqrMagnitude > ViewDistance * ViewDistance)
            {
                RestoreGlass();
                return;
            }
            GeometryUtility.CalculateFrustumPlanes(viewer, frustum);
            if (!GeometryUtility.TestPlanesAABB(frustum, glass.bounds))
            {
                RestoreGlass();
                return;
            }
            if (Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + UpdateInterval;

            if (!reflected) CreateCamera();
            if (!RenderPipeline.SupportsRenderRequest(reflected, request)) return;
            var right = transform.right;
            var up = transform.up;
            var eye = viewer.transform.position - 2 * depth * transform.forward;
            reflected.transform.SetPositionAndRotation(eye, transform.rotation);
            var center = transform.position - eye;
            float x = Vector3.Dot(center, right), y = Vector3.Dot(center, up);
            float near = depth + .008f, k = near / depth;
            reflected.nearClipPlane = near;
            reflected.farClipPlane = depth + 24;
            reflected.projectionMatrix = Matrix4x4.Frustum((x - size.x / 2) * k, (x + size.x / 2) * k,
                (y - size.y / 2) * k, (y + size.y / 2) * k, near, reflected.farClipPlane);
            reflected.cullingMask = viewer.cullingMask;
            var session = Expedition.I;
            var cat = session ? session.State.Find(session.LocalId) : null;
            var body = cat != null ? ActorStage.Body(cat) : null;
            bool hidden = glass.forceRenderingOff;
            try
            {
                glass.forceRenderingOff = true;
                if (body) body.ShowFirstPersonBodyInMirror(true);
                RenderPipeline.SubmitRenderRequest(reflected, request);
            }
            finally
            {
                if (body) body.ShowFirstPersonBodyInMirror(false);
                glass.forceRenderingOff = hidden;
            }
            glass.sharedMaterial = reflection;
        }

        void CreateCamera()
        {
            var go = new GameObject("Wardrobe reflection camera") { hideFlags = HideFlags.HideAndDontSave };
            reflected = go.AddComponent<Camera>();
            reflected.enabled = false;
            reflected.clearFlags = CameraClearFlags.SolidColor;
            reflected.backgroundColor = new Color(.16f, .085f, .04f);
            reflected.allowHDR = reflected.allowMSAA = false;
            reflected.useOcclusionCulling = false;
            var data = reflected.GetUniversalAdditionalCameraData();
            data.renderShadows = data.renderPostProcessing = false;
            data.requiresColorOption = data.requiresDepthOption = CameraOverrideOption.Off;
            float scale = TextureSize / Mathf.Max(size.x, size.y);
            texture = new RenderTexture(Mathf.Max(1, Mathf.RoundToInt(size.x * scale)),
                Mathf.Max(1, Mathf.RoundToInt(size.y * scale)), 16, RenderTextureFormat.ARGB32)
                { name = "Wardrobe reflection", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            request.destination = texture;
            original = glass.sharedMaterial;
            reflection = new Material(shader) { mainTexture = texture };
            reflection.SetVector("_MirrorU", TextureAxis(transform.right / size.x));
            reflection.SetVector("_MirrorV", TextureAxis(transform.up / size.y));
        }

        Vector4 TextureAxis(Vector3 axis) =>
            new Vector4(axis.x, axis.y, axis.z, .5f - Vector3.Dot(axis, transform.position));

        void RestoreGlass()
        {
            if (glass && reflection && glass.sharedMaterial == reflection) glass.sharedMaterial = original;
            nextUpdate = 0;
        }

        void OnDisable()
        {
            RestoreGlass();
            if (reflected) Destroy(reflected.gameObject);
            if (reflection) Destroy(reflection);
            if (texture) { texture.Release(); Destroy(texture); }
            reflected = null;
            reflection = null;
            texture = null;
            request.destination = null;
        }
    }
}
