using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class ProductChecks
    {
        [Test] public void MenuAndPlayerUseTheSameCaseSensitiveName()
        {
            Assert.AreEqual("MeowDeep", GameIdentity.Name);
            Assert.AreEqual(GameIdentity.Name, PlayerSettings.productName);
            Assert.AreEqual(GameIdentity.Name, Application.productName);
            Assert.True(PlayerSettings.runInBackground);
        }

        static bool UnexpectedDash(string line, int i)
        {
            if (line[i] == '-') return false;
            int code = char.ConvertToUtf32(line, i);
            return CharUnicodeInfo.GetUnicodeCategory(line, i) == UnicodeCategory.DashPunctuation ||
                code == 0xAD || code == 0x2043 || code == 0x2053 || code == 0x207B ||
                code == 0x208B || code == 0x2212;
        }

        [Test] public void AuthoredTextUsesOneHyphen()
        {
            var project = Directory.GetParent(Application.dataPath).FullName;
            var root = Directory.GetParent(project).FullName;
            var files = new List<string>
            {
                Path.Combine(root, "AGENTS.md"), Path.Combine(project, "ProjectSettings", "ProjectSettings.asset")
            };
            var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { ".cs", ".json", ".md", ".txt", ".csv", ".unity", ".prefab", ".asset", ".uxml", ".uss", ".shader" };
            foreach (var name in new[] {"KittenFall", "Rooms", "Environment", "Characters", "Artifacts", "Materials"})
            {
                string directory = Path.Combine(Application.dataPath, name);
                if (!Directory.Exists(directory)) continue;
                foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                    if (extensions.Contains(Path.GetExtension(file))) files.Add(file);
            }
            var errors = new List<string>();
            foreach (var file in files)
            {
                using (var reader = File.OpenText(file))
                {
                    // Unity also stores baked binary data with the .asset extension.
                    if (Path.GetExtension(file) == ".asset" && reader.Peek() != '%') continue;
                    int number = 0;
                    for (string line; (line = reader.ReadLine()) != null;)
                    {
                        number++;
                        for (int i = 0; i < line.Length; i++)
                        {
                            if (UnexpectedDash(line, i))
                                errors.Add($"{file}:{number} U+{char.ConvertToUtf32(line, i):X4}");
                            if (char.IsHighSurrogate(line[i])) i++;
                        }
                    }
                }
            }
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }
    }
}
