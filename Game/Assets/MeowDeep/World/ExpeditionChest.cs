using UnityEngine;

namespace MeowDeep
{
    public sealed class ExpeditionChest : MonoBehaviour
    {
        static readonly Vector3 KeyOffset = Vector3.left * .20f;
        public Transform lid, contents;
        public Vector3 hingeAxis = Vector3.right;
        GameObject keyView, gearView;
        string shownGear;
        ParticleSystem keySparks;
        Material sparkMaterial;
        bool showedState, wasOpen, revealPending;

        GameObject DisplayItem(string kind, Vector3 offset)
        {
            var prefab = Resources.Load<GameObject>("MeowDeep/" + LootKinds.Find(kind).visual);
            var item = Instantiate(prefab, contents, false);
            item.transform.localPosition = offset;
            item.transform.localRotation = Quaternion.Euler(0, 18f, 0);
            item.transform.localScale *= .62f * LootKinds.ItemScale;
            return item;
        }

        internal void RevealMimic() => gameObject.SetActive(false);

        internal void Show(WorldState state, int index)
        {
            bool opened = ChestRules.Opened(state, index);
            int key = ChestRules.KeyAt(state, index);
            bool showKey = opened && KeyRules.KeyShown(state, key, true);
            if (showedState && opened && !wasOpen)
            {
                revealPending = key >= 0 && index != state.mimicChestIndex;
                // The latches and the lid; a mimic makes its own entrance instead.
                if (index != state.mimicChestIndex) Soundscape.ChestOpen(transform.position);
            }
            if (!opened) revealPending = false;
            showedState = true;
            wasOpen = opened;
            bool visible = !(opened && index == state.mimicChestIndex);
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
            if (!visible) return;
            var rotation = opened ? Quaternion.AngleAxis(100f, hingeAxis) : Quaternion.identity;
            lid.localRotation = Quaternion.RotateTowards(lid.localRotation, rotation, 240f * Time.deltaTime);
            if (showKey && !keyView) keyView = DisplayItem(LootKinds.GateKey, KeyOffset);
            if (keyView && keyView.activeSelf != showKey) keyView.SetActive(showKey);
            if (revealPending && Quaternion.Angle(lid.localRotation, Quaternion.identity) >= 40f)
            {
                revealPending = false;
                RevealKey();
            }
            string gear = ChestRules.AvailableGear(state, index);
            if (gear != shownGear)
            {
                if (gearView) { gearView.SetActive(false); Destroy(gearView); }
                gearView = gear == null ? null : DisplayItem(gear, Vector3.right * .20f + Vector3.up * .12f);
                shownGear = gear;
            }
        }

        void RevealKey()
        {
            if (!keySparks)
            {
                keySparks = GoldSparks.Create(transform, "Key reveal", false, out sparkMaterial);
                var fade = keySparks.colorOverLifetime;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.9f, .4f), new GradientAlphaKey(0f, 1f) });
                fade.color = gradient;
                fade.enabled = true;
                var force = keySparks.forceOverLifetime;
                force.y = -.72f;
                force.enabled = true;
                keySparks.gameObject.SetActive(true);
            }
            keySparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            keySparks.Play();
            var origin = contents.TransformPoint(KeyOffset) + Vector3.up * .11f;
            Soundscape.KeyFound(origin);
            for (int i = 0; i < 10; i++)
            {
                float angle = i * 2.39996f;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var spark = new ParticleSystem.EmitParams
                {
                    position = origin + outward * .045f,
                    velocity = outward * (.32f + .09f * (i % 3)) + Vector3.up * (.55f + .12f * (i % 4)),
                    startSize = .043f + .009f * (i % 3), startColor = GoldSparks.Gold,
                    rotation = i * 31f
                };
                keySparks.Emit(spark, 1);
            }
        }

        void OnDestroy()
        {
            if (sparkMaterial) Destroy(sparkMaterial);
        }
    }
}
