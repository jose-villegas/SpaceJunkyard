using System;
using System.IO;
using UnityEditor.AssetImporters;

namespace SpaceJunkyard.Presentation.Editor
{
    // Bakes a part definition when it is imported, so the game never reads one while it plays. The version goes up with the bake,
    // and when BakedPart changes, its name and place included: otherwise old imports stay.
    [ScriptedImporter(2, "part")]
    internal sealed class PartImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            try
            {
                if (new FileInfo(context.assetPath).Length > PartDefinition.MostBytes)
                {
                    throw new FormatException($"The part definition is longer than {PartDefinition.MostBytes / 1024} KB.");
                }
                var definition = PartDefinition.Read(File.ReadAllText(context.assetPath));
                var part = PartBake.Bake(definition);
                part.name = definition.Id;
                context.AddObjectToAsset("part", part);
                context.SetMainObject(part);
            }
            catch (FormatException e)
            {
                context.LogImportError($"{context.assetPath}: {e.Message}");
            }
        }
    }
}
