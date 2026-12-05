using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace MeowDeep
{
    public static class CrewControls
    {
        // Append new actions at the end: saved settings keep their bindings by position.
        // The drop key also throws: a tap lets the item slip out of the paws, holding it charges a throw.
        public static readonly string[] Actions = { "forward","back","left","right","sprint","crouch","jump","interact","drop","radio","emote","reachLeft","reachRight","navigationTrail" };
        public static readonly string[] Captions = { "Вперёд","Назад","Влево","Вправо","Бег","Присед","Прыжок","Взаимодействие","Уронить / бросить","Рация","Эмоции","Левая лапа","Правая лапа","Навигационный след" };
        static readonly string[] DefaultKeys = { "W","S","A","D","LeftShift","LeftCtrl","Space","E","Q","V","B","Mouse1","Mouse2","T" };

        // Version 2: the throw moved from holding E to its own key, G, which used to open the emotes.
        // Version 3: the throw joined the drop key, so its separate binding at the end is gone.
        // Version 4 puts navigation after the paws.
        public const int Version = 4;

        // Brings bindings saved by an older version up to date before Repair fills in what is missing.
        public static string[] Upgrade(string[] source, int version)
        {
            if (source == null || version >= Version) return source;
            var keys = (string[])source.Clone();
            int emote = Array.IndexOf(Actions, "emote");
            // Version 1 opened the emotes with G; they move to their current default unless the player chose a key.
            if (version < 2 && emote < keys.Length && keys[emote] == "G") keys[emote] = null;
            // The former throw binding sat right after the paws.
            if (version < 3 && keys.Length >= Actions.Length) Array.Resize(ref keys, Actions.Length - 1);
            return keys;
        }

        public static string[] Repair(string[] source)
        {
            var keys = new string[Actions.Length];
            var used = new HashSet<string>();
            for (int i = 0; i < keys.Length; i++)
                if (source != null && i < source.Length && Valid(source[i]) && used.Add(source[i]))
                    keys[i] = source[i];
            for (int i = 0; i < keys.Length; i++)
            {
                if (keys[i] != null) continue;
                string next = used.Contains(DefaultKeys[i]) ? Array.Find(DefaultKeys, k => !used.Contains(k)) : DefaultKeys[i];
                keys[i] = next;
                used.Add(next);
            }
            return keys;
        }

        static bool Valid(string code) => !string.IsNullOrEmpty(code) &&
            (code.Length == 6 && code.StartsWith("Mouse", StringComparison.Ordinal) && code[5] >= '1' && code[5] <= '5' ||
             Enum.TryParse(code, out Key key) && Enum.IsDefined(typeof(Key),key) && key != Key.None && key != Key.Escape && code != "IMESelected");

        public static void Bind(string action, string code)
        {
            int index = Array.IndexOf(Actions, action);
            if (index < 0 || !Valid(code)) return;
            var keys = GameSettings.Data.bindings;
            int other = Array.IndexOf(keys, code);
            if (other >= 0) keys[other] = keys[index];
            keys[index] = code;
            GameSettings.Save();
        }

        static string KeyName(string action)
        {
            int index = Array.IndexOf(Actions, action);
            return index < 0 ? "" : GameSettings.Data.bindings[index];
        }

        public static string Label(string action)
        {
            string key = KeyName(action);
            return key.StartsWith("Mouse", StringComparison.Ordinal) ? "Mouse " + key[5] :
                key.Replace("LeftShift","Shift").Replace("LeftCtrl","Ctrl").Replace("LeftAlt","Alt");
        }

        static ButtonControl Button(string action)
        {
            string key = KeyName(action);
            var mouse = Mouse.current;
            switch (key)
            {
                case "Mouse1": return mouse?.leftButton;
                case "Mouse2": return mouse?.rightButton;
                case "Mouse3": return mouse?.middleButton;
                case "Mouse4": return mouse?.backButton;
                case "Mouse5": return mouse?.forwardButton;
                default: return Enum.TryParse(key, out Key value) && Keyboard.current != null ? Keyboard.current[value] : null;
            }
        }
        public static bool Held(string action) => Button(action)?.isPressed == true;
        public static bool Pressed(string action) => Button(action)?.wasPressedThisFrame == true;
        public static bool Released(string action) => Button(action)?.wasReleasedThisFrame == true;

        public static string Capture()
        {
            if (Keyboard.current != null)
                foreach (var key in Keyboard.current.allKeys)
                    if (key.wasPressedThisFrame && key.keyCode != Key.Escape) return key.keyCode.ToString();
            var m = Mouse.current;
            if (m == null) return null;
            if (m.backButton.wasPressedThisFrame) return "Mouse4";
            if (m.forwardButton.wasPressedThisFrame) return "Mouse5";
            if (m.leftButton.wasPressedThisFrame) return "Mouse1";
            if (m.rightButton.wasPressedThisFrame) return "Mouse2";
            return m.middleButton.wasPressedThisFrame ? "Mouse3" : null;
        }
    }
}
