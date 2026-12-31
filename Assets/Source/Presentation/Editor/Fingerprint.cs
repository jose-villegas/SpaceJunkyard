using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace SpaceJunkyard.Presentation.Editor
{
    // Writes down what a baked picture is made of, the same way in every culture and on every checkout.
    internal static class Fingerprint
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        internal static string Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2", Invariant)));
        }

        // Every serialized setting of an object, by name. Assets are named by GUID, scene objects only by kind.
        internal static void Settings(StringBuilder text, Object target, ISet<string> skip = null)
        {
            if (target == null)
            {
                text.Append("none\n");
                return;
            }
            text.Append(target.GetType().FullName).Append('\n');
            using var fields = new SerializedObject(target);
            var property = fields.GetIterator();
            var enter = true;
            while (property.Next(enter))
            {
                // Skipped with everything inside it.
                if (skip != null && skip.Contains(property.propertyPath))
                {
                    enter = false;
                    continue;
                }
                // A reference is written once, by what it names. Its own file and path IDs differ from run to run. A
                // string is written whole, not letter by letter.
                enter = property.propertyType != SerializedPropertyType.ObjectReference &&
                    property.propertyType != SerializedPropertyType.String;
                if (Value(property) is { } value)
                {
                    text.Append(property.propertyPath).Append('=').Append(value).Append('\n');
                }
            }
        }

        // The bytes a mesh is drawn from, in whatever layout its mesher chose.
        internal static void Mesh(StringBuilder text, Mesh mesh)
        {
            foreach (var attribute in mesh.GetVertexAttributes())
            {
                text.Append(FormattableString.Invariant(
                    $"{attribute.attribute} {attribute.format} {attribute.dimension} {attribute.stream}\n"));
            }
            using var all = UnityEngine.Mesh.AcquireReadOnlyMeshData(mesh);
            var data = all[0];
            text.Append(FormattableString.Invariant($"{data.vertexCount} {data.indexFormat} {data.subMeshCount}\n"));
            for (var stream = 0; stream < data.vertexBufferCount; stream++)
            {
                text.Append(Digest(data.GetVertexData<byte>(stream).ToArray())).Append('\n');
            }
            text.Append(Digest(data.GetIndexData<byte>().ToArray())).Append('\n');
            for (var i = 0; i < data.subMeshCount; i++)
            {
                var part = data.GetSubMesh(i);
                text.Append(FormattableString.Invariant(
                    $"{part.topology} {part.indexStart} {part.indexCount} {part.baseVertex} {part.firstVertex} {part.vertexCount}\n"));
            }
        }

        // An imported texture by its file and import settings; one made at runtime by its pixels.
        internal static void Texture(StringBuilder text, Texture texture)
        {
            if (texture == null)
            {
                text.Append("none\n");
            }
            else if (EditorUtility.IsPersistent(texture))
            {
                Files(text, AssetDatabase.GetAssetPath(texture));
            }
            else if (texture is Texture2D made)
            {
                text.Append(FormattableString.Invariant($"{made.width} {made.height} {made.format} {made.filterMode}\n"))
                    .Append(Digest(made.GetRawTextureData())).Append('\n');
            }
            else
            {
                throw new NotSupportedException($"A {texture.GetType().Name} on a part cannot be described yet.");
            }
        }

        // An asset and everything it uses, with the files its shaders include and how its textures are imported.
        // Scripts only add behaviour. Package files change with the package version, written down with the pipeline.
        internal static void Files(StringBuilder text, string asset)
        {
            var files = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var path in AssetDatabase.GetDependencies(asset, true))
            {
                if (!path.EndsWith(".cs", StringComparison.Ordinal) && !path.StartsWith("Packages/", StringComparison.Ordinal))
                {
                    AddWithIncludes(files, path);
                }
            }
            foreach (var path in files)
            {
                text.Append(path).Append('\n').Append(Contents(path)).Append('\n');
                if (AssetImporter.GetAtPath(path) is TextureImporter importer)
                {
                    Settings(text, importer);
                }
            }
        }

        // The pipeline and its settings as the editor renders with them now, with the version of the package.
        internal static void Pipeline(StringBuilder text)
        {
            var pipeline = GraphicsSettings.currentRenderPipeline;
            text.Append(PackageInfo.FindForAssembly(pipeline.GetType().Assembly)?.version ?? "no package").Append('\n');
            Settings(text, pipeline);
            using var fields = new SerializedObject(pipeline);
            var renderers = fields.FindProperty("m_RendererDataList");
            for (var i = 0; renderers != null && i < renderers.arraySize; i++)
            {
                var renderer = renderers.GetArrayElementAtIndex(i).objectReferenceValue;
                Settings(text, renderer);
                if (renderer != null)
                {
                    using var data = new SerializedObject(renderer);
                    // The shader files behind it too, such as the curve.
                    if (data.FindProperty("postProcessData")?.objectReferenceValue is { } effects)
                    {
                        Files(text, AssetDatabase.GetAssetPath(effects));
                    }
                    var features = data.FindProperty("m_RendererFeatures");
                    for (var j = 0; features != null && j < features.arraySize; j++)
                    {
                        Settings(text, features.GetArrayElementAtIndex(j).objectReferenceValue);
                    }
                }
            }
            // No volume stands on the stage, so post-processing comes from the default profile and then the one of
            // the quality level, which the pipeline asset names.
            foreach (var guid in AssetDatabase.FindAssets("t:RenderPipelineGlobalSettings"))
            {
                var settings = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                Settings(text, settings);
                Profiles(text, settings);
            }
            Profiles(text, pipeline);
        }

        // Every volume profile an asset names, with each of its effects.
        private static void Profiles(StringBuilder text, Object owner)
        {
            foreach (var profile in Referenced<VolumeProfile>(owner))
            {
                Settings(text, profile);
                foreach (var effect in profile.components)
                {
                    Settings(text, effect);
                }
            }
        }

        internal static void Matrix(StringBuilder text, Matrix4x4 matrix)
        {
            for (var i = 0; i < 16; i++)
            {
                text.Append(matrix[i].ToString("F5", Invariant)).Append(' ');
            }
            text.Append('\n');
        }

        internal static string PathOf(Transform item, Transform root)
        {
            var path = item.name;
            for (var parent = item.parent; parent != null && parent != root; parent = parent.parent)
            {
                path = parent.name + "/" + path;
            }
            return path;
        }

        private static IEnumerable<T> Referenced<T>(Object owner) where T : Object
        {
            using var fields = new SerializedObject(owner);
            var property = fields.GetIterator();
            var found = new List<T>();
            while (property.Next(true))
            {
                if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue is T item &&
                    !found.Contains(item))
                {
                    found.Add(item);
                }
            }
            return found;
        }

        private static string Value(SerializedProperty property)
        {
            return property.propertyType switch
            {
                SerializedPropertyType.Integer => property.longValue.ToString(Invariant),
                SerializedPropertyType.Boolean => property.boolValue ? "1" : "0",
                SerializedPropertyType.Float => property.doubleValue.ToString("R", Invariant),
                SerializedPropertyType.String => property.stringValue,
                SerializedPropertyType.Enum => property.intValue.ToString(Invariant),
                SerializedPropertyType.LayerMask => property.intValue.ToString(Invariant),
                SerializedPropertyType.ArraySize => property.intValue.ToString(Invariant),
                SerializedPropertyType.Character => property.intValue.ToString(Invariant),
                SerializedPropertyType.Color => FormattableString.Invariant(
                    $"{property.colorValue.r:R} {property.colorValue.g:R} {property.colorValue.b:R} {property.colorValue.a:R}"),
                SerializedPropertyType.ObjectReference => Reference(property.objectReferenceValue),
                SerializedPropertyType.ManagedReference => property.managedReferenceFullTypename,
                _ => null
            };
        }

        private static string Reference(Object item)
        {
            if (item == null)
            {
                return "none";
            }
            if (EditorUtility.IsPersistent(item) && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(item, out var guid, out long id))
            {
                return guid + ":" + id.ToString(Invariant);
            }
            // Its own settings are written where they matter.
            return "scene " + item.GetType().Name;
        }

        private static void AddWithIncludes(ISet<string> files, string path)
        {
            if (!files.Add(path) || !(path.EndsWith(".shader", StringComparison.Ordinal) ||
                    path.EndsWith(".hlsl", StringComparison.Ordinal)))
            {
                return;
            }
            foreach (Match include in Regex.Matches(File.ReadAllText(path), "#include(?:_with_pragmas)?\\s+\"([^\"]+)\""))
            {
                var name = include.Groups[1].Value;
                // Package files change with the package version, written down with the pipeline.
                if (!name.StartsWith("Packages/", StringComparison.Ordinal))
                {
                    AddWithIncludes(files, Path.Combine(Path.GetDirectoryName(path) ?? "", name).Replace('\\', '/'));
                }
            }
        }

        // A hash of the file, with text the same on every checkout whatever its line endings.
        internal static string Contents(string path)
        {
            var bytes = File.ReadAllBytes(path);
            return bytes.Contains((byte)0) ? Digest(bytes) : Digest(Encoding.UTF8.GetBytes(
                Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n")));
        }
    }
}
