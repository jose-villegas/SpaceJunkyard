using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.Editor
{
    internal static class SignsAtlasBake
    {
        private const string Source = "Assets/UI/Icons/Signs.ttf";
        private const string Target = "Assets/UI/Resources/Fonts & Materials/Signs.asset";
        private const int PointSize = 36;
        private const int Padding = 4;
        private const int AtlasSize = 256;
        private const int PrivateUseStart = 0xE000;
        private const int PrivateUseCount = 0x1900;
        private const string ClearOnBuild = "m_ClearDynamicDataOnBuild";

        [MenuItem("SpaceJunkyard/Bake signs atlas")]
        private static void Bake()
        {
            var source = AssetDatabase.LoadAssetAtPath<Font>(Source);
            var target = AssetDatabase.LoadAssetAtPath<FontAsset>(Target);
            if (source == null || target == null || target.atlasTextures?.Length != 1 || target.material == null)
            {
                throw new InvalidOperationException("The Signs font and its original atlas and material must be present.");
            }

            if (FontEngine.LoadFontFace(File.ReadAllBytes(Source), PointSize) != FontEngineError.Success)
            {
                throw new InvalidOperationException("Could not read the glyphs in Signs.ttf.");
            }
            var signs = Enumerable.Range(PrivateUseStart, PrivateUseCount).Select(code => (uint)code)
                .Where(code => FontEngine.TryGetGlyphIndex(code, out var glyph) && glyph != 0).ToArray();
            var bake = FontAsset.CreateFontAsset(source, PointSize, Padding, GlyphRenderMode.SDFAA,
                AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, enableMultiAtlasSupport: false);
            var image = bake.atlasTexture;
            var material = bake.material;
            try
            {
                if (signs.Length == 0 || !bake.TryAddCharacters(signs, out _))
                {
                    throw new InvalidOperationException("The Signs glyphs do not fit in the atlas.");
                }

                // Keep the main asset and both subassets so existing UI references retain their IDs.
                var existingImage = target.atlasTexture;
                var existingMaterial = target.material;
                image.name = existingImage.name;
                bake.name = target.name;
                EditorUtility.CopySerialized(image, existingImage);
                bake.atlasTextures = new[] { existingImage };
                bake.material = existingMaterial;
                EditorUtility.CopySerialized(bake, target);
                target.ReadFontAssetDefinition();
                using var settings = new SerializedObject(target);
                settings.FindProperty(ClearOnBuild).boolValue = false;
                settings.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(existingImage);
                EditorUtility.SetDirty(target);
                AssetDatabase.SaveAssetIfDirty(target);
            }
            finally
            {
                Object.DestroyImmediate(bake);
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(material);
            }
        }
    }
}
