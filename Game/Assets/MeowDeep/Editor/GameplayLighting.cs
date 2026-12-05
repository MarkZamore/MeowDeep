using System.IO;
using Meowdeep.LevelAssets;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MeowDeep.EditorTools
{
    internal static class GameplayLighting
    {
        internal const string ProfilePath = "Assets/Settings/GameplayLighting.asset";
        internal const string DungeonProfilePath = "Assets/Settings/DungeonLighting.asset";
        const float LobbyAmbientMultiplier = .1f;
        const float PointLightIntensityMultiplier = 1.2f;
        internal const float VoiceRoomAmbientMultiplier = .08f;

        internal static float FloorAmbientMultiplier(int floor) => floor switch
        {
            1 => .22f,
            2 => .16f,
            3 => .28f,
            4 => .22f,
            5 => .19f,
            _ => LobbyAmbientMultiplier
        };

        internal static void Configure(Transform parent, Camera camera, Volume existingVolume = null,
            float ambientMultiplier = LobbyAmbientMultiplier, string profilePath = ProfilePath)
        {
            RenderSettings.ambientIntensity = ambientMultiplier;
            RenderSettings.reflectionIntensity = .4f;
            // Unity exposes the ambient intensity slider for Skybox only. For Color and
            // Gradient the diffuse probe comes from the color fields, so dim them in linear space.
            switch (RenderSettings.ambientMode)
            {
                case AmbientMode.Flat:
                    RenderSettings.ambientLight = ScaleAmbient(RenderSettings.ambientLight, ambientMultiplier);
                    break;
                case AmbientMode.Trilight:
                    RenderSettings.ambientSkyColor = ScaleAmbient(RenderSettings.ambientSkyColor, ambientMultiplier);
                    RenderSettings.ambientEquatorColor = ScaleAmbient(RenderSettings.ambientEquatorColor, ambientMultiplier);
                    RenderSettings.ambientGroundColor = ScaleAmbient(RenderSettings.ambientGroundColor, ambientMultiplier);
                    break;
            }

            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            if (existingVolume) return;

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (!profile) throw new FileNotFoundException("Missing the gameplay lighting profile.", profilePath);
            var volume = new GameObject("Global Volume").AddComponent<Volume>();
            volume.transform.SetParent(parent, false);
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        static Color ScaleAmbient(Color color, float multiplier)
        {
            var value = (color.linear * multiplier).gamma;
            value.a = color.a;
            return value;
        }

        internal static void ConfigurePointLights(Transform root, bool bluePalette = false, float rangeMultiplier = 1.875f)
        {
            foreach (var light in root.GetComponentsInChildren<Light>(true))
            {
                if (light.type != LightType.Point) continue;
                light.range *= rangeMultiplier;
                if (bluePalette)
                {
                    Color.RGBToHSV(light.color, out float hue, out float saturation, out float value);
                    // Recolor the green and cyan fixtures while keeping the room's warm accents.
                    if (hue >= .17f && hue <= .55f && saturation >= .12f)
                    {
                        var color = Color.HSVToRGB(Mathf.Lerp(hue, .62f, .9f), saturation, value);
                        color.a = light.color.a;
                        light.color = color;
                    }
                }
                if (PrefabUtility.IsPartOfPrefabInstance(light))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(light);
            }

            IncreasePointLightIntensity(root);
        }

        internal static void IncreasePointLightIntensity(Transform root)
        {
            foreach (var light in root.GetComponentsInChildren<Light>(true))
            {
                if (light.type != LightType.Point) continue;
                light.intensity *= PointLightIntensityMultiplier;
                if (PrefabUtility.IsPartOfPrefabInstance(light))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(light);
            }

            foreach (var floor in root.GetComponentsInChildren<DungeonFloor>(true))
            {
                if (floor.torches == null) continue;
                bool updated = false;
                foreach (var torch in floor.torches)
                {
                    if (torch?.light == null || torch.light.type != LightType.Point || torch.intensities == null)
                        continue;

                    // Runtime flicker replaces Light.intensity with these samples.
                    var samples = new float[torch.intensities.Length];
                    for (int i = 0; i < samples.Length; i++)
                        samples[i] = torch.intensities[i] * PointLightIntensityMultiplier;
                    torch.intensities = samples;
                    torch.referenceIntensity *= PointLightIntensityMultiplier;
                    updated = true;
                }
                if (updated && PrefabUtility.IsPartOfPrefabInstance(floor))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(floor);
            }
        }
    }
}
