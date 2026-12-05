using System;
using UnityEngine;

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
        internal const float Width = 1.5f, Step = .107f, KeyRoom = .5f, Gap = .05f, Margin = .07f, Middle = 1.42f, Tilt = 8f;
        internal static float Height => .42f + Lines.Length * Step;

        static readonly Color Wood = new Color(.15f, .1f, .065f), Trim = new Color(.47f, .34f, .18f),
            Gold = new Color(1f, .8f, .45f), Paper = new Color(.93f, .89f, .8f);

        // Each line: the key (an action name, or fixed text after an apostrophe) and what it does.
        internal static readonly (string key, string caption)[] Lines =
        {
            ("move", "Ходьба"),
            ("sprint", "Бег"),
            ("crouch", "Присесть, красться"),
            ("jump", "Прыжок"),
            ("paws", "Лапы: схватить, тащить"),
            ("'Лапа + мышь", "Открыть или закрыть дверь"),
            ("interact", "Сундук, прилавок, инкубатор"),
            ("drop", "Уронить, удержать - бросить"),
            ("'1 2 3, колесо", "Быстрые ячейки"),
            ("reachLeft", "Удар дубинкой, выпить зелье"),
            ("navigationTrail", "След лап к цели"),
            ("radio", "Рация и голосовые команды"),
            ("emote", "Эмоции (удерживать)"),
            ("'Enter / Esc", "Чат / пауза")
        };

        TextMesh[] keys = Array.Empty<TextMesh>();
        TextMesh[] captions = Array.Empty<TextMesh>();
        string[] keyActions = Array.Empty<string>();
        string shownBindings;

        internal static LobbyControlBoard Install(WorldMap map)
        {
            var existing = map.transform.Find(ObjectName);
            if (existing) return existing.GetComponent<LobbyControlBoard>();
            var board = new GameObject(ObjectName).AddComponent<LobbyControlBoard>();
            board.transform.SetParent(map.transform, false);
            board.Build();
            board.Mount(map);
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
            // The local +Z axis points away from the reader, so the text faces the pads and local +X is the reader's right.
            var panel = new GameObject("Panel").transform;
            panel.SetParent(transform, false);
            panel.localPosition = Vector3.up * Middle;
            panel.localRotation = Quaternion.Euler(Tilt, 0f, 0f);
            Slab(panel, "Board", Vector3.zero, new Vector3(Width, Height, .03f), Wood);
            const float trim = .045f;
            Slab(panel, "Trim top", new Vector3(0, Height * .5f, -.005f), new Vector3(Width + trim, trim, .045f), Trim);
            Slab(panel, "Trim bottom", new Vector3(0, -Height * .5f, -.005f), new Vector3(Width + trim, trim, .045f), Trim);
            Slab(panel, "Trim left", new Vector3(-Width * .5f, 0, -.005f), new Vector3(trim, Height + trim, .045f), Trim);
            Slab(panel, "Trim right", new Vector3(Width * .5f, 0, -.005f), new Vector3(trim, Height + trim, .045f), Trim);
            Slab(panel, "Rule", new Vector3(0, Height * .5f - .25f, -.017f), new Vector3(Width - .24f, .008f, .004f), Trim);
            // Two front legs under the panel's edges and a strut behind it, like a chalk board on its easel.
            float down = Middle / Mathf.Cos(Tilt * Mathf.Deg2Rad), up = Height * .5f + .1f;
            foreach (float side in new[] { -1f, 1f })
                Slab(panel, side < 0 ? "Leg left" : "Leg right", new Vector3(side * (Width * .5f - .12f), (up - down) * .5f, .035f),
                    new Vector3(.06f, up + down, .05f), Trim);
            var top = Vector3.up * Middle + panel.localRotation * new Vector3(0, Height * .5f - .05f, .04f);
            var foot = new Vector3(0, 0, .85f);
            var strut = Slab(transform, "Strut", (top + foot) * .5f, new Vector3(.05f, (top - foot).magnitude, .05f), Trim);
            strut.localRotation = Quaternion.FromToRotation(Vector3.up, top - foot);
            var body = gameObject.AddComponent<BoxCollider>();
            body.center = new Vector3(0, (Middle + Height * .5f) * .5f, .25f);
            body.size = new Vector3(Width + .05f, Middle + Height * .5f, .95f);

            Label(panel, "Title", new Vector3(0, Height * .5f - .14f, -.02f), "Управление", .12f, Gold, TextAnchor.MiddleCenter);
            keys = new TextMesh[Lines.Length];
            captions = new TextMesh[Lines.Length];
            keyActions = new string[Lines.Length];
            float left = -Width * .5f + Margin;
            for (int i = 0; i < Lines.Length; i++)
            {
                float y = Height * .5f - .34f - i * Step;
                keyActions[i] = Lines[i].key;
                keys[i] = Label(panel, "Key " + i, new Vector3(left + KeyRoom, y, -.02f), "", .068f, Gold, TextAnchor.MiddleRight);
                captions[i] = Label(panel, "Caption " + i, new Vector3(left + KeyRoom + Gap, y, -.02f), Lines[i].caption, .068f,
                    Paper, TextAnchor.MiddleLeft);
            }
            Relabel();
            Fit(captions, Width - 2f * Margin - KeyRoom - Gap);
        }

        void Update()
        {
            if (shownBindings != Signature()) Relabel();
        }

        static string Signature() => string.Join(",", GameSettings.Data.bindings ?? Array.Empty<string>());

        void Relabel()
        {
            shownBindings = Signature();
            for (int i = 0; i < keys.Length; i++) keys[i].text = KeyText(keyActions[i]);
            Fit(keys, KeyRoom);
        }

        internal static string KeyText(string key)
        {
            if (key.StartsWith("'", StringComparison.Ordinal)) return key.Substring(1);
            return key switch
            {
                "move" => Short("forward") + " " + Short("left") + " " + Short("back") + " " + Short("right"),
                "paws" => Short("reachLeft") + " / " + Short("reachRight"),
                _ => Short(key)
            };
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

        // Long lines shrink together so a column keeps one size of type. Keys grow back after a shorter binding.
        static void Fit(TextMesh[] lines, float room)
        {
            foreach (var line in lines) line.characterSize = .068f * 10f / line.fontSize;
            float widest = 0f;
            foreach (var line in lines) widest = Mathf.Max(widest, Measure(line));
            if (widest <= room || widest <= 0f) return;
            float shrink = room / widest;
            foreach (var line in lines) line.characterSize *= shrink;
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

        static Transform Slab(Transform parent, string name, Vector3 position, Vector3 size, Color color)
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = name;
            Destroy(slab.GetComponent<Collider>());
            slab.transform.SetParent(parent, false);
            slab.transform.localPosition = position;
            slab.transform.localScale = size;
            var renderer = slab.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Paint(color);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return slab.transform;
        }

        static Material wood, trim;

        static Material Paint(Color color)
        {
            ref var cached = ref color == Wood ? ref wood : ref trim;
            if (cached) return cached;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            cached = new Material(shader) { name = "Control board " + (color == Wood ? "wood" : "trim") };
            cached.SetColor("_BaseColor", color);
            cached.SetFloat("_Smoothness", color == Wood ? .18f : .45f);
            if (color != Wood) cached.SetFloat("_Metallic", .6f);
            return cached;
        }

        static TextMesh Label(Transform parent, string name, Vector3 position, string text, float lineHeight, Color color,
            TextAnchor anchor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            var label = go.AddComponent<TextMesh>();
            label.font = GameTypography.Font;
            go.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.text = text;
            label.fontSize = 96;
            label.characterSize = lineHeight * 10f / label.fontSize;
            label.anchor = anchor;
            label.alignment = anchor == TextAnchor.MiddleRight ? TextAlignment.Right :
                anchor == TextAnchor.MiddleLeft ? TextAlignment.Left : TextAlignment.Center;
            label.color = color;
            return label;
        }
    }
}
