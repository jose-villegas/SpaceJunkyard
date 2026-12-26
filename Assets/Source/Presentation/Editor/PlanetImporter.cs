using UnityEditor.AssetImporters;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // The version goes up with the bake, and when BakedPlanet changes, its name and place included: otherwise old imports stay.
    [ScriptedImporter(1, "planet")]
    internal sealed class PlanetImporter : DefinitionImporter
    {
        private protected override string What => "planet";

        private protected override int MostBytes => PlanetDefinition.MostBytes;

        private protected override Object[] Bake(string text, string file)
        {
            var definition = PlanetDefinition.Read(text);
            ExpectId(definition.Id, file);
            var planet = PlanetBake.Bake(definition);
            return new Object[] { planet, planet.Ground, planet.Clouds, planet.Map };
        }
    }
}
