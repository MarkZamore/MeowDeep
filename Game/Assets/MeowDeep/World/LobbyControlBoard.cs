using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeowDeep
{
    // A standing board beside the rug in the guild hall, turned to the spawn pads so it is the first thing a cat sees
    // on arrival. The walls by the door already carry the artist's banners and clock. It lists the basic controls
    // with the player's own bindings and follows them when they change in the settings.
    public sealed class LobbyControlBoard : MonoBehaviour
    {
        internal const string ObjectName = "Control hints";
        // Clear of the walk from the pads to the door, the shop counter and the run desk, in front of the east shelf.
        internal static readonly Vector3 Stand = new Vector3(1.95f, 0f, -3.2f);
        // The printed key cartouches on GuildEasel are in the canvas's 1024-unit artwork space.
        const float Width = 1.34f, Height = 1.37f, Middle = 1.31f, Tilt = 8f;
        static readonly string[] Actions = { "move", "navigationTrail", "drop", "jump", "reachLeft", "reachRight", "interact" };
        readonly TextMesh[] keys = new TextMesh[Actions.Length];
        string[] shownBindings;

        internal static LobbyControlBoard Install(WorldMap map)
        {
            var existing = map.transform.Find(ObjectName);
            if (existing) return existing.GetComponent<LobbyControlBoard>();
            var board = new GameObject(ObjectName).AddComponent<LobbyControlBoard>();
            board.transform.SetParent(map.transform, false);
            board.Mount(map);
            board.Build();
            return board;
        }

        // On the floor at Stand, the face turned to the first spawn pad.
        void Mount(WorldMap map)
        {
            var feet = Stand;
            if (Physics.Raycast(Stand + Vector3.up * 2f, Vector3.down, out var floor, 3f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore)) feet = floor.point;
            var pad = map.spawns.Length > 0 ? map.spawns[0] : Vector3.zero;
            var away = ActorTuning.Horizontal(feet - pad);
            transform.SetPositionAndRotation(feet, Quaternion.LookRotation(away.sqrMagnitude > .01f ? away : Vector3.back));
        }

        void Build()
        {
            var modelRoot = new GameObject("Easel").transform;
            modelRoot.SetParent(transform, false);
            modelRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var easel = Instantiate(Resources.Load<GameObject>("MeowDeep/GuildEasel"), modelRoot, false);
            // The alcove is in the torch's shadow. Give the freestanding wood the warm bounce from the hall.
            var renderer = easel.GetComponentInChildren<MeshRenderer>();
            LightProbes.GetInterpolatedProbe(renderer.bounds.center, renderer, out var probe);
            probe.AddAmbientLight(new Color(.24f, .18f, .12f));
            var lighting = new MaterialPropertyBlock();
            lighting.CopySHCoefficientArraysFrom(new[] { probe });
            renderer.lightProbeUsage = LightProbeUsage.CustomProvided;
            renderer.SetPropertyBlock(lighting);

            var panel = new GameObject("Bindings").transform;
            panel.SetParent(transform, false);
            panel.localPosition = Vector3.up * Middle;
            panel.localRotation = Quaternion.Euler(Tilt, 0f, 0f);
            for (int i = 0; i < Actions.Length; i++)
            {
                float x = (202.5f / 1024f - .5f) * Width;
                float y = (.5f - (311 + 94 * i) / 1024f) * Height;
                keys[i] = Label(panel, Actions[i], new Vector3(x, y, -.034f));
            }
            var body = gameObject.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 1.03f, .21f);
            body.size = new Vector3(Width + .14f, 2.06f, .86f);
            Relabel();
        }

        void Update()
        {
            var bindings = GameSettings.Data.bindings;
            if (!bindings.AsSpan().SequenceEqual(shownBindings)) Relabel();
        }

        void Relabel()
        {
            shownBindings = (string[])GameSettings.Data.bindings.Clone();
            for (int i = 0; i < keys.Length; i++)
            {
                var line = keys[i];
                line.text = Actions[i] == "move" ? Short("forward") + Short("left") + Short("back") + Short("right") : Short(Actions[i]);
                line.characterSize = .085f * 10f / line.fontSize;
                const float room = .278f;
                float width = Measure(line);
                if (width > room) line.characterSize *= room / width;
            }
        }

        // Mouse buttons read as the Russian abbreviations players know: ЛКМ, ПКМ, СКМ.
        static string Short(string action)
        {
            string label = CrewControls.Label(action);
            return label switch
            {
                "Mouse 1" => "ЛКМ",
                "Mouse 2" => "ПКМ",
                "Mouse 3" => "СКМ",
                _ => label.StartsWith("Mouse ", StringComparison.Ordinal) ? "Мышь " + label.Substring(6) : label
            };
        }

        // The width of a line in the board's own units, from the font's advances.
        static float Measure(TextMesh line)
        {
            var font = line.font;
            if (!font || string.IsNullOrEmpty(line.text)) return 0f;
            font.RequestCharactersInTexture(line.text, line.fontSize, line.fontStyle);
            float advance = 0f;
            foreach (char letter in line.text)
                if (font.GetCharacterInfo(letter, out var info, line.fontSize, line.fontStyle)) advance += info.advance;
            // TextMesh draws one font pixel as a tenth of characterSize.
            return advance * line.characterSize * .1f;
        }

        static TextMesh Label(Transform parent, string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            var label = go.AddComponent<TextMesh>();
            label.font = GameTypography.Font;
            go.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.fontSize = 96;
            label.fontStyle = FontStyle.Bold;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.color = new Color32(9, 6, 4, 255);
            return label;
        }
    }
}
