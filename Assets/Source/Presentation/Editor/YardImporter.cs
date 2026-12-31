using SpaceJunkyard.Presentation.Yard;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using static SpaceJunkyard.Presentation.Editor.DefinitionChecks;

namespace SpaceJunkyard.Presentation.Editor
{
    // Refuses a yard that cannot be read. YardCheck looks at how it fits its parts, which may not be imported yet here. The game
    // shows the picture of a yard and never needs the file.
    [ScriptedImporter(4, YardDefinition.What)]
    internal sealed class YardImporter : DefinitionImporter
    {
        internal const string Bay = "Assets/Yards/yard.bay.yard";
        private const string Dock = "Assets/Art/Clay/Dock.mat";
        private const string Around = "Assets/Art/Clay/Dock around.png";
        private const string Apply = "Use baked yard";
        private const float Limit = 200;
        private static readonly string[] Platforms = { "Standalone", "Android", "iOS", "WebGL" };

        private protected override string What => YardDefinition.What;

        private protected override int MostBytes => YardDefinition.MostBytes;

        private protected override Object[] Bake(string text, string file, AssetImportContext context)
        {
            var yard = YardDefinition.Read(text);
            ExpectId(yard.Id, file);
            YardCheck.BuildArea(yard);
            BoundsOf(yard);
            return new Object[] { new TextAsset(text) };
        }

        [MenuItem("Tools/Yard/Use baked pictures")]
        private static void UsePictures()
        {
            PartBuildCheck.Check();
            var yard = YardDefinition.Read(AssetDatabase.LoadAssetAtPath<TextAsset>(Bay).text);
            ApplyPictures(yard);
        }

        internal static void ApplyPictures(YardDefinition yard)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(Dock);
            var source = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(material.mainTexture));
            var target = (TextureImporter)AssetImporter.GetAtPath(Around);
            Expect(target != null, $"Bake {Around} first.");
            var settings = new TextureImporterSettings();
            source.ReadTextureSettings(settings);
            target.SetTextureSettings(settings);
            target.SetPlatformTextureSettings(source.GetDefaultPlatformTextureSettings());
            target.mipmapLimitGroupName = source.mipmapLimitGroupName;
            foreach (var platform in Platforms)
            {
                target.SetPlatformTextureSettings(source.GetPlatformTextureSettings(platform));
            }
            target.SaveAndReimport();
            Undo.RecordObject(material, Apply);
            material.SetVector(YardDock.BoundsId, BoundsOf(yard));
            material.SetTexture(YardDock.AroundId, AssetDatabase.LoadAssetAtPath<Texture2D>(Around));
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        internal static Vector4 BoundsOf(YardDefinition yard)
        {
            var picture = yard.Picture;
            Expect(picture?.Middle?.Length == 2 && picture.Size?.Length == 2, "Picture needs a Middle and a Size of two numbers each.");
            var x = Within(picture.Middle[0], -Limit, Limit, nameof(picture.Middle));
            var y = Within(picture.Middle[1], -Limit, Limit, nameof(picture.Middle));
            var width = Within(picture.Size[0], YardDock.Size.x + 2 * Mathf.Abs(x), Limit, nameof(picture.Size));
            var height = Within(picture.Size[1], YardDock.Size.y + 2 * Mathf.Abs(y), Limit, nameof(picture.Size));
            return new Vector4(x, y, width, height);
        }
    }
}
