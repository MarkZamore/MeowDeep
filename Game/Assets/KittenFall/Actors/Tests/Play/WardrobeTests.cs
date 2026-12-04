using System.Collections;
using System.Reflection;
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
                int side = Mathf.Max(texture.width, texture.height);
                CollectionAssert.Contains(LobbyMirror.Sizes, side, "The texture is one of the quality steps.");
                Assert.That(side, Is.LessThanOrEqualTo(LobbyMirror.Sizes[LobbyMirror.Step]), "The quality step caps the texture.");
                Assert.AreEqual(side, mirror.TextureSide);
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

        // The spawn point nearest to the rug among those beyond the radius that keeps the colour panel open.
        static Vector3 OffTheRug(WorldMap map)
        {
            var best = Vector3.zero;
            float nearest = float.PositiveInfinity;
            foreach (var spawn in map.spawns)
            {
                var flat = spawn - map.color;
                flat.y = 0;
                if (flat.magnitude > 2.2f && flat.magnitude < nearest)
                {
                    nearest = flat.magnitude;
                    best = spawn;
                }
            }
            Assert.That(nearest, Is.LessThan(float.PositiveInfinity), "No spawn point lies beyond the rug.");
            return best;
        }

        [UnityTest]
        public IEnumerator TheRugShowsTheColourPanelWhileTheCatStaysInFirstPerson()
        {
            var session = Expedition.I;
            yield return EnterLobby(session);
            float deadline = Time.realtimeSinceStartup + 10f;
            try
            {
                var member = session.State.Find(session.LocalId);
                var map = WorldMap.Current;
                var wardrobe = map.color;
                member.position = wardrobe + Vector3.up * .05f;
                member.velocity = Vector3.zero;
                while (!GameScreen.WardrobeOpen)
                {
                    Assert.Less(Time.realtimeSinceStartup, deadline);
                    yield return null;
                }
                yield return new WaitForSeconds(.4f);
                Assert.That(Vector3.Distance(ActorStage.PlayerCamera.transform.position, CrewMotion.Eyes(member)), Is.LessThan(1f),
                    "The view stays at the cat's face: no wardrobe camera.");
                Assert.False(GameScreen.BlocksInput, "The cat keeps walking and looking round while the panel is open.");
                session.ChooseColor(4);
                Assert.AreEqual(4, member.color);
                Assert.True(GameScreen.WardrobeOpen, "Choosing a colour keeps the panel open.");

                // "Готово" hides the panel while the cat still stands on the rug.
                var screen = Object.FindFirstObjectByType<GameScreen>();
                typeof(GameScreen).GetMethod("Back", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(screen, null);
                for (int i = 0; i < 10; i++) yield return null;
                Assert.AreEqual("Play", GameScreen.CurrentPage, "The dismissed panel stays hidden on the rug.");

                // Walking off the rug, looking away from the wardrobe, closes the panel.
                var off = OffTheRug(map);
                var away = off - wardrobe;
                away.y = 0;
                float yaw = Quaternion.LookRotation(away).eulerAngles.y;
                ActorStage.Face(yaw);
                member.yaw = yaw;
                member.pitch = 0;
                member.position = off;
                member.velocity = Vector3.zero;
                deadline = Time.realtimeSinceStartup + 5f;
                while (GameScreen.WardrobeOpen)
                {
                    Assert.Less(Time.realtimeSinceStartup, deadline, "Leaving the rug closes the panel.");
                    yield return null;
                }
                Assert.AreEqual("Play", GameScreen.CurrentPage);
                Assert.AreEqual(4, member.color, "The chosen colour stays.");

                for (int i = 0; i < 10; i++) yield return null;
                Assert.AreEqual("Play", GameScreen.CurrentPage);

                // Back on the rug the panel shows again, and walking off closes it.
                member.position = wardrobe + Vector3.up * .05f;
                member.velocity = Vector3.zero;
                deadline = Time.realtimeSinceStartup + 5f;
                while (!GameScreen.WardrobeOpen)
                {
                    Assert.Less(Time.realtimeSinceStartup, deadline, "Stepping back on the rug shows the panel again.");
                    yield return null;
                }
                member.position = off;
                member.velocity = Vector3.zero;
                deadline = Time.realtimeSinceStartup + 5f;
                while (GameScreen.WardrobeOpen)
                {
                    Assert.Less(Time.realtimeSinceStartup, deadline, "Leaving the rug closes the panel.");
                    yield return null;
                }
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
