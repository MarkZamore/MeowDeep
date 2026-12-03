using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MeowDeep
{
    [DefaultExecutionOrder(500)]
    public sealed class LobbyMirror : MonoBehaviour
    {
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
            if (Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + .125f;
            var viewer = ActorStage.PlayerCamera;
            if (!viewer || !viewer.isActiveAndEnabled || !glass) return;
            var offset = viewer.transform.position - transform.position;
            float depth = Vector3.Dot(offset, transform.forward);
            GeometryUtility.CalculateFrustumPlanes(viewer, frustum);
            if (depth <= .025f || offset.sqrMagnitude > 36f || !GeometryUtility.TestPlanesAABB(frustum, glass.bounds))
            {
                if (reflection && glass.sharedMaterial == reflection) glass.sharedMaterial = original;
                return;
            }

            if (!reflected) CreateCamera();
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
            float scale = 256f / Mathf.Max(size.x, size.y);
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

        void OnDisable()
        {
            if (glass && reflection) glass.sharedMaterial = original;
            if (reflected) Destroy(reflected.gameObject);
            if (reflection) Destroy(reflection);
            if (texture) { texture.Release(); Destroy(texture); }
            reflected = null;
        }
    }
}
