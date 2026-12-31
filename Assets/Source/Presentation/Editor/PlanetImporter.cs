using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // The version goes up when the import of an old file would come out different: with the Planet files here,
    // DefinitionText, DefinitionFields and ClayField.Melt, and when BakedPlanet changes, its name and place included.
    [ScriptedImporter(4, "planet")]
    internal sealed class PlanetImporter : DefinitionImporter
    {
        private protected override string What => "planet";

        private protected override int MostBytes => PlanetDefinition.MostBytes;

        private protected override Object[] Bake(string text, string file, AssetImportContext context)
        {
            var definition = PlanetDefinition.Read(text);
            ExpectId(definition.Id, file);
            var (shader, impressions) = PlanetMaterials.Find(context);
            return Make(definition, shader, impressions, context.selectedBuildTarget);
        }

        internal static Object[] Make(PlanetDefinition definition, Shader shader, Texture2D impressions, BuildTarget platform)
        {
            // First, because nobody would throw away what is baked if this stopped the import after it.
            DefinitionChecks.Expect(shader != null, $"The shader of the planets is missing: {PlanetMaterials.ShaderPath}.");
            DefinitionChecks.Expect(impressions != null, $"The fingerprints are missing: {PlanetMaterials.ImpressionsPath}.");
            var planet = PlanetBake.Bake(definition);
            EditorUtility.CompressCubemapTexture(planet.Map, Format(platform), TextureCompressionQuality.Normal);
            Seal(planet.Ground);
            Seal(planet.Clouds);
            Seal(planet.Map);
            (planet.GroundMaterial, planet.CloudsMaterial) = PlanetMaterials.Make(definition.Colors, planet, shader, impressions);
            return new Object[] { planet, planet.Ground, planet.Clouds, planet.Map, planet.GroundMaterial, planet.CloudsMaterial };
        }

        internal static TextureFormat Format(BuildTarget platform)
        {
            return platform is BuildTarget.Android or BuildTarget.iOS ? TextureFormat.ASTC_6x6 : TextureFormat.BC7;
        }

        // The game only draws them, so they need no second copy in memory. Unity's own ways to say so would throw the values
        // away before the import has saved them.
        private static void Seal(Object made)
        {
            using var saved = new SerializedObject(made);
            saved.FindProperty("m_IsReadable").boolValue = false;
            saved.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
