using UnityEditor.AssetImporters;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // Refuses a yard that cannot be read. YardCheck looks at how it fits its parts, which may not be imported yet here. The game
    // shows the picture of a yard and never needs the file.
    [ScriptedImporter(1, YardDefinition.What)]
    internal sealed class YardImporter : DefinitionImporter
    {
        private protected override string What => YardDefinition.What;

        private protected override int MostBytes => YardDefinition.MostBytes;

        private protected override Object[] Bake(string text, string file)
        {
            ExpectId(YardDefinition.Read(text).Id, file);
            return new Object[] { new TextAsset(text) };
        }
    }
}
