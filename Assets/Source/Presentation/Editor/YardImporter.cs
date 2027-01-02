using System;
using SpaceJunkyard.Presentation.Yard;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using static SpaceJunkyard.Presentation.Editor.DefinitionChecks;
using Object = UnityEngine.Object;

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
        private const string Overhead = "Assets/Art/Clay/" + YardBake.Overhead;
        private const string Apply = "Use baked yard";
        private const float Limit = 200;
        private const float Close = 0.001f;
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
            material.SetTexture(YardDock.OverheadShareId, yard.Overhead == null ? null : OverheadShare(material));
            var (light, way) = LightOnShip(yard);
            material.SetVector(YardDock.OverheadLightId, light);
            material.SetVector(YardDock.OverheadWayId, way);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        // The light from above on the ship, then where it comes from and how soft it is. Nothing without one.
        internal static (Vector4 Light, Vector4 Way) LightOnShip(YardDefinition yard)
        {
            if (yard.Overhead == null)
            {
                return default;
            }
            var hue = Vector(Array.Find(yard.Lights, color => color.Name == yard.Overhead.Light).Color, Limit, nameof(yard.Lights));
            var light = YardOverheadLight.OnShip(yard, hue);
            return (new float4(light.Light, 0), new float4(light.Way, light.Spread));
        }

        // The pictures and the ship only fit together if both have the light of the same yard.
        internal static string LightOnShipProblem(YardDefinition yard)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(Dock);
            var (light, way) = LightOnShip(yard);
            var fits = Vector4.Distance(material.GetVector(YardDock.OverheadLightId), light) < Close &&
                Vector4.Distance(material.GetVector(YardDock.OverheadWayId), way) < Close;
            return fits ? null : $"{Dock} does not have the yard's light from above; bake the yard again.";
        }

        // It comes with the map of the key lamp and is stored like it.
        private static Texture2D OverheadShare(Material material)
        {
            var like = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(material.GetTexture(YardDock.LampShareId)));
            var target = (TextureImporter)AssetImporter.GetAtPath(Overhead);
            Expect(target != null, $"Bake {Overhead} first.");
            var mark = target.userData;
            EditorUtility.CopySerialized(like, target);
            target.userData = mark;
            target.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(Overhead);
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
