using System;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // The materials of a planet, with the colours of its definition.
    internal static class PlanetMaterials
    {
        internal const string ShaderPath = "Assets/Art/Clay/Planet.shader";
        private const string ImpressionsPath = "Assets/Art/Clay/Impressions.png";
        // Fingerprints as large against the planet as on the drawings: one tile is about eleven units of the world.
        private const float TilesPerUnit = 0.09f;

        internal static (Material Ground, Material Clouds) Make(PlanetColors colors, BakedPlanet planet, AssetImportContext context)
        {
            // Both may be imported in the same run, and the materials need them finished.
            context.DependsOnArtifact(ShaderPath);
            context.DependsOnArtifact(ImpressionsPath);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            var impressions = AssetDatabase.LoadAssetAtPath<Texture2D>(ImpressionsPath);
            if (shader == null || impressions == null)
            {
                throw new FormatException("The shader of the planets or the fingerprints are missing.");
            }
            return (Paint("Ground material", false), Paint("Clouds material", true));

            Material Paint(string name, bool clouds)
            {
                var material = new Material(shader) { name = name };
                material.SetTexture("_Impressions", impressions);
                material.SetFloat("_Scale", TilesPerUnit * 2 * planet.Radius);
                Set("_Air", colors.Air, (float)colors.AirThick);
                Set("_Cloud", colors.Cloud);
                if (clouds)
                {
                    material.SetFloat("_Clouds", 1);
                    material.EnableKeyword("_CLOUDS");
                    return material;
                }
                material.SetTexture("_Map", planet.Map);
                Set("_Sea", colors.Sea);
                Set("_Shallow", colors.Shallow);
                Set("_Sand", colors.Sand);
                Set("_Land", colors.Land);
                Set("_Wood", colors.Wood);
                Set("_Dry", colors.Dry);
                Set("_Rock", colors.Rock);
                Set("_Snow", colors.Snow);
                Set("_Ice", colors.Ice);
                Set("_DayLine", colors.DayLine);
                return material;

                void Set(string property, double[] color, float last = 0)
                {
                    material.SetVector(property, new Vector4((float)color[0], (float)color[1], (float)color[2], last));
                }
            }
        }
    }
}
