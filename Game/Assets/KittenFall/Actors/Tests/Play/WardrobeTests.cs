using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class WardrobeTests
    {
        static IEnumerator EnterLobby(Expedition session)
        {
            ScreenCinema.Cancel();
            session.Leave();
            yield return null;
            session.Solo();
            float deadline = Time.realtimeSinceStartup + 25;
            while (!WorldMap.Current || WorldMap.Current.gameObject.scene.name != "Lobby" || !ActorStage.PlayerCamera ||
                session.State.transitioning || ScreenCinema.BlocksInput || GameScreen.CurrentPage != "Play")
            {
                Assert.Less(Time.realtimeSinceStartup, deadline);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator WardrobeMirrorRendersTheLocalCatWhenViewedUpClose()
        {
            var session = Expedition.I;
            yield return EnterLobby(session);
            Assert.AreEqual("Lobby", WorldMap.Current.gameObject.scene.name);
            var mirror = WorldMap.Current.GetComponentInChildren<LobbyMirror>();
            Assert.NotNull(mirror);
            Assert.AreEqual("SM_MirrorGlass", mirror.glass.name);
            var original = mirror.glass.sharedMaterial;
            var actor = session.State.Find(session.LocalId);
            var body = ActorStage.Body(actor);
            var stage = Object.FindFirstObjectByType<ActorStage>();
            var viewer = ActorStage.PlayerCamera;
            var surfaces = body.GetComponentsInChildren<Renderer>();
            stage.enabled = false;
            try
            {
                var approach = WorldMap.Current.color;
                approach.z = mirror.transform.position.z;
                actor.position = approach;
                actor.yaw = 90;
                body.Present(actor, true, true);
                viewer.transform.position = approach + Vector3.up * ActorTuning.StandingEye;
                viewer.transform.LookAt(mirror.transform);
                yield return new WaitForSecondsRealtime(.35f);
                var texture = mirror.glass.sharedMaterial.mainTexture as RenderTexture;
                Assert.NotNull(texture, "The glass must display the live reflection.");
                Assert.AreEqual(256, Mathf.Max(texture.width, texture.height));
                var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.AreEqual(ShadowCastingMode.ShadowsOnly, skin.shadowCastingMode);
                var reflection = ReadPixels(texture);

                foreach (var surface in surfaces) surface.forceRenderingOff = true;
                yield return new WaitForSecondsRealtime(.35f);
                var empty = ReadPixels(texture);
                int changed = 0;
                for (int i = 0; i < empty.Length; i++)
                    if (Mathf.Abs(empty[i].r - reflection[i].r) > 8) changed++;
                Assert.Greater(changed, empty.Length / 100, "The reflection must show the local cat.");

                viewer.transform.Rotate(0, 180, 0);
                yield return null;
                Assert.AreSame(original, mirror.glass.sharedMaterial);
                viewer.transform.position = mirror.transform.position + mirror.transform.forward * 7;
                viewer.transform.LookAt(mirror.transform);
                yield return new WaitForSecondsRealtime(.2f);
                Assert.AreSame(original, mirror.glass.sharedMaterial);
            }
            finally
            {
                foreach (var surface in surfaces) surface.forceRenderingOff = false;
                stage.enabled = true;
                session.Leave();
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator WardrobeTurnsTheDrawnCatTowardsItsCamera()
        {
            var session = Expedition.I;
            yield return EnterLobby(session);
            float deadline = Time.realtimeSinceStartup + 10f;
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
                    Assert.Less(Time.realtimeSinceStartup, deadline);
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

        static Color32[] ReadPixels(RenderTexture source)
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
