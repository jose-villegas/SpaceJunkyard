using UnityEditor.AssetImporters;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // The version goes up with the bake, and when BakedPart changes, its name and place included: otherwise old imports stay.
    [ScriptedImporter(4, "part")]
    internal sealed class PartImporter : DefinitionImporter
    {
        private protected override string What => "part";

        private protected override int MostBytes => PartDefinition.MostBytes;

        private protected override Object[] Bake(string text, string file)
        {
            var definition = PartDefinition.Read(text);
            ExpectId(definition.Id, file);
            return new Object[] { PartBake.Bake(definition) };
        }
    }
}
