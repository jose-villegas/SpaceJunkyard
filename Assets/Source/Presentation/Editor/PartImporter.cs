using UnityEditor.AssetImporters;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // The version goes up when the import of an old file would come out different: with PartBake, PartDefinition,
    // DefinitionText, DefinitionFields, ClayMass and ClayField.Melt, and when BakedPart changes, its name and place included.
    [ScriptedImporter(10, "part")]
    internal sealed class PartImporter : DefinitionImporter
    {
        private protected override string What => "part";

        private protected override int MostBytes => PartDefinition.MostBytes;

        private protected override Object[] Bake(string text, string file, AssetImportContext context)
        {
            var definition = PartDefinition.Read(text);
            ExpectId(definition.Id, file);
            return new Object[] { PartBake.Bake(definition) };
        }
    }
}
