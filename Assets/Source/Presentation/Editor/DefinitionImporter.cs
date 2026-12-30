using System;
using System.IO;
using UnityEditor.AssetImporters;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.Editor
{
    // Bakes a definition when it is imported, so the game never reads one while it plays.
    internal abstract class DefinitionImporter : ScriptedImporter
    {
        private protected abstract string What { get; }

        private protected abstract int MostBytes { get; }

        public override void OnImportAsset(AssetImportContext context)
        {
            try
            {
                if (new FileInfo(context.assetPath).Length > MostBytes)
                {
                    throw DefinitionFields.TooLong(What, MostBytes);
                }
                var file = Path.GetFileNameWithoutExtension(context.assetPath);
                var baked = Bake(File.ReadAllText(context.assetPath), file, context);
                baked[0].name = file;
                context.AddObjectToAsset(What, baked[0]);
                context.SetMainObject(baked[0]);
                for (var i = 1; i < baked.Length; i++)
                {
                    context.AddObjectToAsset(baked[i].name, baked[i]);
                }
            }
            catch (FormatException e)
            {
                context.LogImportError($"{context.assetPath}: {e.Message}");
            }
        }

        // The asset itself, then whatever it keeps inside, each with a name of its own.
        private protected abstract Object[] Bake(string text, string file, AssetImportContext context);

        private protected static void ExpectId(string id, string file)
        {
            if (id != file)
            {
                throw new FormatException($"The Id {id} is not the name of the file. Saves and pictures go by both.");
            }
        }
    }
}
