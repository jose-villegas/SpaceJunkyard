using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // The version goes up when the import of an old file would come out different: with the Planet files here,
    // DefinitionText, DefinitionFields and ClayField.Melt, and when BakedPlanet changes, its name and place included.
    [ScriptedImporter(2, "planet")]
    internal sealed class PlanetImporter : DefinitionImporter
    {
        private protected override string What => "planet";

        private protected override int MostBytes => PlanetDefinition.MostBytes;

        private protected override Object[] Bake(string text, string file, AssetImportContext context)
        {
            var definition = PlanetDefinition.Read(text);
            ExpectId(definition.Id, file);
            var planet = PlanetBake.Bake(definition);
            Seal(planet.Ground);
            Seal(planet.Clouds);
            Seal(planet.Map);
            (planet.GroundMaterial, planet.CloudsMaterial) = PlanetMaterials.Make(definition.Colors, planet, context);
            return new Object[] { planet, planet.Ground, planet.Clouds, planet.Map, planet.GroundMaterial, planet.CloudsMaterial };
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
