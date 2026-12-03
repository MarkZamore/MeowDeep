using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class LobbyMirrorTests
    {
        [UnityTest]
        public IEnumerator WardrobeReflectsTheFirstPersonCatOnlyWhenViewedUpClose()
        {
            var session = Expedition.I;
            ScreenCinema.Cancel();
            session.Leave();
            yield return null;
            session.Solo();
            float deadline = Time.realtimeSinceStartup + 25;
            LobbyMirror mirror;
            while (!(mirror = Object.FindFirstObjectByType<LobbyMirror>()) || !ActorStage.PlayerCamera || session.State.transitioning)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline);
                yield return null;
            }
            yield return null;
            var member = session.State.Find(session.LocalId);
            var body = ActorStage.Body(member);
            var viewer = ActorStage.PlayerCamera;
            var stage = Object.FindFirstObjectByType<ActorStage>();
            var original = mirror.glass.sharedMaterial;
            stage.enabled = false;
            try
            {
                var approach = WorldMap.Current.color;
                approach.z = mirror.transform.position.z;
                member.position = approach;
                member.yaw = 90;
                body.Present(member, true, true);
                viewer.transform.position = member.position + Vector3.up * ActorTuning.StandingEye;
                viewer.transform.LookAt(mirror.transform);
                yield return new WaitForSecondsRealtime(.3f);
                var texture = mirror.glass.sharedMaterial.mainTexture as RenderTexture;
                Assert.IsNotNull(texture);
                Assert.AreEqual(256, Mathf.Max(texture.width, texture.height));
                var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.AreEqual(ShadowCastingMode.ShadowsOnly, skin.shadowCastingMode);
                Color32[] withCat = Pixels(texture);
                var surfaces = body.GetComponentsInChildren<Renderer>();
                foreach (var surface in surfaces) surface.forceRenderingOff = true;
                yield return new WaitForSecondsRealtime(.3f);
                var empty = Pixels(texture);
                int changed = 0;
                for (int i = 0; i < empty.Length; i++)
                    if (Mathf.Abs(empty[i].r - withCat[i].r) > 8) changed++;
                Assert.Greater(changed, empty.Length / 100, "The local cat must be visible in the mirror.");
                foreach (var surface in surfaces) surface.forceRenderingOff = false;
                viewer.transform.Rotate(0, 180, 0);
                yield return new WaitForSecondsRealtime(.3f);
                Assert.AreEqual(original, mirror.glass.sharedMaterial);
                viewer.transform.position = mirror.transform.position + mirror.transform.forward * 7;
                viewer.transform.LookAt(mirror.transform);
                yield return new WaitForSecondsRealtime(.3f);
                Assert.AreEqual(original, mirror.glass.sharedMaterial);
            }
            finally
            {
                stage.enabled = true;
                session.Leave();
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator WardrobeTurnsTheDrawnCatTowardsItsCamera()
        {
            var session = Expedition.I;
            ScreenCinema.Cancel();
            session.Leave();
            yield return null;
            session.Solo();
            float deadline = Time.realtimeSinceStartup + 25;
            while (!WorldMap.Current || WorldMap.Current.floor != 0 || !ActorStage.PlayerCamera || session.State.transitioning)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline);
                yield return null;
            }
            try
            {
                var member = session.State.Find(session.LocalId);
                var wardrobe = WorldMap.Current.color;
                // Walk onto the tile facing the wardrobe, away from the camera on the room side.
                float towardsWardrobe = Quaternion.LookRotation(new Vector3(wardrobe.x, 0, wardrobe.z)).eulerAngles.y;
                ActorStage.Face(towardsWardrobe);
                member.yaw = towardsWardrobe;
                member.position = wardrobe + Vector3.up * .05f;
                member.velocity = Vector3.zero;
                while (!GameScreen.WardrobeOpen)
                {
                    Assert.Less(Time.realtimeSinceStartup, deadline + 10);
                    yield return null;
                }
                yield return new WaitForSeconds(.6f);
                var body = ActorStage.Body(member);
                var toCamera = ActorStage.PlayerCamera.transform.position - body.transform.position;
                toCamera.y = 0;
                Assert.Greater(Vector3.Dot(body.transform.forward, toCamera.normalized), .9f, "The cat must face the wardrobe camera.");
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(member.yaw, towardsWardrobe)), Is.LessThan(1f),
                    "Only the drawn body turns: the cat still faces the wardrobe.");
                session.ChooseColor(4);
                Assert.AreEqual(4, member.color);
            }
            finally { session.Leave(); }
            yield return null;
        }

        static Color32[] Pixels(RenderTexture source)
        {
            var previous = RenderTexture.active;
            var image = new Texture2D(source.width, source.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = source;
                image.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                image.Apply();
                return image.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(image);
            }
        }
    }
}
