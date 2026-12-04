using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MeowDeep
{
    // The wardrobe mirror. A second camera renders the hall into the glass, only while the player looks at the glass
    // from close by. The mirror adapts to the machine with quality steps: each step caps the texture size and the
    // update rate. Within that cap the texture follows the size of the glass on screen, so a glass seen from afar
    // costs little and a glass right in front of the cat is sharp. A drop of the frame rate below 48 FPS takes a step
    // down at once; a long run of smooth frames takes a step up again, but not back to a step that just dropped
    // frames. While neither the view nor the cat moves, the reflection renders at a low rate.
    [DefaultExecutionOrder(500)]
    [DisallowMultipleComponent]
    public sealed class LobbyMirror : MonoBehaviour
    {
        const float ViewDistance = 6f, StillRate = 12f, Oversample = 1.1f;
        // Longest side of the texture and renders per second for each quality step.
        internal static readonly int[] Sizes = { 192, 256, 384, 512, 768, 1024 };
        static readonly float[] Rates = { 12f, 15f, 24f, 30f, 45f, 60f };

        public Renderer glass;
        public Vector2 size;
        public Shader shader;

        // The quality step is shared by every mirror and survives scene loads: it describes the machine.
        static int step = -1, ceiling;
        static float frameTime, smoothTime, nextChange, calmSince;

        readonly Plane[] frustum = new Plane[6];
        readonly UniversalRenderPipeline.SingleCameraRequest request = new UniversalRenderPipeline.SingleCameraRequest();
        Camera reflected;
        RenderTexture texture;
        Material reflection, original;
        float nextUpdate, movedAt, shrinkSince = -1f;
        Vector3 lastEye;
        Quaternion lastLook;

        internal static int Step => step;
        internal int TextureSide => texture ? Mathf.Max(texture.width, texture.height) : 0;

        // A first guess from the graphics card. The frame rate corrects it within seconds.
        static int StartStep()
        {
            int memory = SystemInfo.graphicsMemorySize;
            int guess = memory >= 6000 ? 4 : memory >= 3000 ? 3 : memory >= 1500 ? 2 : 1;
            if (SystemInfo.processorCount <= 2) guess = Mathf.Min(guess, 1);
            return guess;
        }

        static void Govern()
        {
            if (step < 0)
            {
                step = StartStep();
                ceiling = Sizes.Length - 1;
                calmSince = Time.unscaledTime;
            }
            float dt = Time.unscaledDeltaTime;
            // Loading hitches are not the mirror's fault.
            if (dt <= 0f || dt > .25f) return;
            frameTime = frameTime <= 0f ? dt : Mathf.Lerp(frameTime, dt, .05f);
            float now = Time.unscaledTime;
            if (now < nextChange) return;
            if (frameTime > 1f / 48f)
            {
                if (step > 0)
                {
                    ceiling = step - 1;
                    step--;
                }
                calmSince = now;
                smoothTime = 0f;
                nextChange = now + 1.5f;
                return;
            }
            if (frameTime < 1f / 57f)
            {
                smoothTime += dt;
                if (smoothTime > 4f && step < ceiling)
                {
                    step++;
                    smoothTime = 0f;
                    nextChange = now + 1.5f;
                }
            }
            else smoothTime = 0f;
            // A step that dropped frames may be tried again after half a minute without drops.
            if (ceiling < Sizes.Length - 1 && now - calmSince > 30f)
            {
                ceiling++;
                calmSince = now;
            }
        }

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
            Govern();
            float now = Time.unscaledTime;
            var eye = viewer.transform.position;
            var look = viewer.transform.rotation;
            if ((eye - lastEye).sqrMagnitude > .005f * .005f || Quaternion.Angle(look, lastLook) > .25f) movedAt = now;
            lastEye = eye;
            lastLook = look;
            int span = ScreenSpan(viewer);
            int wanted = SideFor(span);
            float rate = Rates[step];
            if (now - movedAt > .3f || span < 140) rate = Mathf.Min(rate, StillRate);
            bool resize = Resizes(wanted, now);
            if (now < nextUpdate && !resize) return;
            nextUpdate = now + 1f / rate;

            if (!reflected) CreateCamera();
            if (resize || !texture) Allocate(wanted);
            if (!RenderPipeline.SupportsRenderRequest(reflected, request)) return;
            var right = transform.right;
            var up = transform.up;
            var mirrored = eye - 2 * depth * transform.forward;
            reflected.transform.SetPositionAndRotation(mirrored, transform.rotation);
            var center = transform.position - mirrored;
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

        // The longest side of the glass on screen, in pixels.
        int ScreenSpan(Camera viewer)
        {
            var right = transform.right * (size.x * .5f);
            var up = transform.up * (size.y * .5f);
            float left = float.PositiveInfinity, bottom = float.PositiveInfinity;
            float rightmost = float.NegativeInfinity, top = float.NegativeInfinity;
            int screen = Mathf.Max(Screen.width, Screen.height);
            for (int i = 0; i < 4; i++)
            {
                var corner = transform.position + right * (i % 2 == 0 ? -1 : 1) + up * (i < 2 ? -1 : 1);
                var point = viewer.WorldToScreenPoint(corner);
                // A corner behind the eye: the glass fills the view.
                if (point.z <= 0f) return screen;
                left = Mathf.Min(left, point.x);
                rightmost = Mathf.Max(rightmost, point.x);
                bottom = Mathf.Min(bottom, point.y);
                top = Mathf.Max(top, point.y);
            }
            return Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(rightmost - left, top - bottom)), 0, screen);
        }

        // The smallest texture that covers the glass on screen, within the cap of the quality step.
        static int SideFor(int span)
        {
            float need = span * Oversample;
            for (int i = 0; i < step; i++)
                if (Sizes[i] >= need) return Sizes[i];
            return Sizes[step];
        }

        // A larger texture is made at once; a smaller one only after the glass has stayed small for a second.
        bool Resizes(int wanted, float now)
        {
            int current = TextureSide;
            if (current == 0 || wanted > current) return true;
            if (wanted == current)
            {
                shrinkSince = -1f;
                return false;
            }
            if (shrinkSince < 0f) shrinkSince = now;
            return now - shrinkSince > 1f;
        }

        void Allocate(int side)
        {
            shrinkSince = -1f;
            float scale = side / Mathf.Max(size.x, size.y);
            int width = Mathf.Max(1, Mathf.RoundToInt(size.x * scale)), height = Mathf.Max(1, Mathf.RoundToInt(size.y * scale));
            if (texture && texture.width == width && texture.height == height) return;
            if (texture)
            {
                texture.Release();
                Destroy(texture);
            }
            texture = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32)
                { name = "Wardrobe reflection", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            request.destination = texture;
            if (reflection) reflection.mainTexture = texture;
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
