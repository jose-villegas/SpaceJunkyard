using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SpaceJunkyard.World.Ships;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.Editor
{
    // Photographs every module of the catalog alone, with the clay mesher, material, paint and light of the yard, for the
    // tray. Nothing is rendered at runtime.
    internal static class PartThumbnailBake
    {
        internal const string HowToRebake = "Rebake with the menu SpaceJunkyard > Bake part thumbnails, or with the editor " +
            "closed: Unity.exe -batchmode -quit -projectPath . -executeMethod " +
            "SpaceJunkyard.Presentation.Editor.PartThumbnailBake.Bake";
        // At least twice the size the tray shows them at on a 1600 by 900 screen.
        internal const int Pixels = 256;
        internal const string Folder = "Assets/UI/Parts";
        private const string ListPath = "Assets/UI/Resources/" + PartThumbnails.ResourceName + ".asset";
        private const string CatalogPath = "Assets/Ships/Modules.asset";
        // How much of the square the part fills along its longer side.
        private const float Fill = 0.88f;
        // Rendered this many times larger, then averaged, for smooth edges.
        private const int Supersampling = 2;
        // Raise when the way of rendering changes while every input stays the same.
        private const int Version = 2;

        [MenuItem("SpaceJunkyard/Bake part thumbnails")]
        internal static void Bake()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("Leave Play Mode before baking the part thumbnails.");
            }
            Directory.CreateDirectory(Folder);
            var pictures = new List<PartThumbnail>();
            using (var studio = new ThumbnailStudio())
            {
                foreach (var (id, fill) in Fills(studio))
                {
                    using var subject = studio.Place(id);
                    var source = Source(studio, subject, fill);
                    var picture = studio.Photograph(subject, Pixels * Supersampling, fill, Supersampling);
                    var png = picture.EncodeToPNG();
                    Object.DestroyImmediate(picture);
                    File.WriteAllBytes(PicturePath(id), png);
                    pictures.Add(new PartThumbnail
                    {
                        Id = id, Size = 1, Source = source, PicturePath = PicturePath(id), Output = Fingerprint.Digest(png)
                    });
                }
            }
            for (var i = 0; i < pictures.Count; i++)
            {
                var picture = pictures[i];
                picture.Picture = ImportSprite(picture.PicturePath);
                pictures[i] = picture;
            }
            SaveList(pictures.ToArray());
            Debug.Log($"Baked {pictures.Count} part thumbnails into {Folder}.");
        }

        internal static string PicturePath(string id)
        {
            return $"{Folder}/{id}.png";
        }

        // What each picture would be rendered from now, by module ID.
        internal static Dictionary<string, string> CurrentSources()
        {
            using var studio = new ThumbnailStudio();
            return Fills(studio).ToDictionary(item => item.Id, item => Source(studio, item.Id, item.Fill));
        }

        // Why a record does not hold the picture of its part as it would be baked now. Nothing if it does.
        internal static List<string> Problems(PartThumbnail record, string source)
        {
            var problems = new List<string>();
            var expected = PicturePath(record.Id);
            if (record.Source != source)
            {
                problems.Add($"The picture of {record.Id} is stale: what it is rendered from changed since the bake.");
            }
            if (record.PicturePath != expected)
            {
                problems.Add($"{record.Id} names {record.PicturePath}, not {expected}.");
            }
            var shown = record.Picture != null ? AssetDatabase.GetAssetPath(record.Picture) : "nothing";
            if (shown != expected)
            {
                problems.Add($"{record.Id} shows {shown}, not {expected}.");
            }
            if (!File.Exists(expected) || Fingerprint.Digest(File.ReadAllBytes(expected)) != record.Output)
            {
                problems.Add($"{expected} is not the file the bake wrote for {record.Id}.");
            }
            return problems;
        }

        // How much of its picture each module fills. Clay parts keep their order of size, softened by a square root so
        // that the smallest still reads. The wings are far wider than any clay and fill theirs on their own.
        internal static List<(string Id, float Fill)> Fills(ThumbnailStudio studio)
        {
            var sides = new List<(string Id, float Side, bool Clay)>();
            foreach (var module in Catalog().Modules)
            {
                if (!module.Root)
                {
                    sides.Add((module.Id, studio.Side(module.Id), ShipClay.Alone(Part(module.Id)) != null));
                }
            }
            var largest = sides.Where(item => item.Clay).Max(item => item.Side);
            return sides.ConvertAll(item => (item.Id, item.Clay ? Fill * Mathf.Sqrt(item.Side / largest) : Fill));
        }

        internal static string Source(ThumbnailStudio studio, string id, float fill)
        {
            using var subject = studio.Place(id);
            return Source(studio, subject, fill);
        }

        // Everything the photograph is made of: the meshes and paint on the stage, their materials, shaders and textures
        // as imported, the light, the camera and the render pipeline, and the size and framing of the picture.
        internal static string Source(ThumbnailStudio studio, ThumbnailSubject subject, float fill)
        {
            return Fingerprint.Digest(Encoding.UTF8.GetBytes(Describe(studio, subject, fill)));
        }

        // What the source is a hash of, readable when two of them differ.
        internal static string Describe(ThumbnailStudio studio, ThumbnailSubject subject, float fill)
        {
            var text = new StringBuilder(FormattableString.Invariant($"{Version} {Pixels} {Supersampling} {fill:F4}\n"));
            studio.Describe(text);
            subject.Describe(text);
            return text.ToString();
        }

        internal static ShipPart Part(string id)
        {
            return new ShipPart { Id = id, Position = Vector3.zero, Rotation = Quaternion.identity, Join = ClayJoin.Soft };
        }

        private static ShipCatalog Catalog()
        {
            return AssetDatabase.LoadAssetAtPath<ShipCatalog>(CatalogPath);
        }

        private static Sprite ImportSprite(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.maxTextureSize = Pixels;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void SaveList(PartThumbnail[] pictures)
        {
            var list = AssetDatabase.LoadAssetAtPath<PartThumbnails>(ListPath);
            if (list == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ListPath) ?? "");
                list = ScriptableObject.CreateInstance<PartThumbnails>();
                AssetDatabase.CreateAsset(list, ListPath);
            }
            list.Pictures = pictures;
            EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssets();
        }
    }

    // One part on the stage for as long as it is photographed: its object, and the mesh and surface made for it.
    internal sealed class ThumbnailSubject : IDisposable
    {
        private readonly Mesh _mesh;
        private readonly ClaySurface _surface;

        internal string Id { get; }
        internal GameObject Root { get; }
        internal bool Clay => _mesh != null;

        internal ThumbnailSubject(string id, GameObject root, Mesh mesh = null, ClaySurface surface = null)
        {
            Id = id;
            Root = root;
            _mesh = mesh;
            _surface = surface;
        }

        public void Dispose()
        {
            _surface?.Dispose();
            Object.DestroyImmediate(Root);
            if (_mesh != null)
            {
                Object.DestroyImmediate(_mesh);
            }
        }

        // Each renderer that shows, where it sits, what it draws and with what.
        internal void Describe(StringBuilder text)
        {
            var block = new MaterialPropertyBlock();
            foreach (var renderer in Root.GetComponentsInChildren<Renderer>().Where(item => item.enabled))
            {
                text.Append(Fingerprint.PathOf(renderer.transform, Root.transform)).Append('\n');
                Fingerprint.Matrix(text, Root.transform.worldToLocalMatrix * renderer.localToWorldMatrix);
                Fingerprint.Settings(text, renderer);
                if (renderer.TryGetComponent<MeshFilter>(out var filter))
                {
                    Fingerprint.Mesh(text, filter.sharedMesh);
                }
                renderer.GetPropertyBlock(block);
                foreach (var material in renderer.sharedMaterials)
                {
                    Fingerprint.Files(text, AssetDatabase.GetAssetPath(material));
                    // Paint a renderer carries for itself, such as the poses of the clay pieces.
                    foreach (var name in material.GetTexturePropertyNames().Where(block.HasTexture))
                    {
                        text.Append(name).Append('\n');
                        Fingerprint.Texture(text, block.GetTexture(name));
                    }
                }
            }
        }
    }

    // The light, camera angle, clay material and wings of the yard, on an empty stage of their own.
    internal sealed class ThumbnailStudio : IDisposable
    {
        // Pictures are rendered and checked at this quality level, whichever one the editor shows, and the editor's
        // own is put back afterwards.
        internal const string Quality = "PC";
        private const string YardPath = "Assets/Scenes/Shipyard.unity";
        // Set for each photograph, so they say nothing about how it looks.
        private static readonly HashSet<string> Framing = new(StringComparer.Ordinal)
        {
            "m_ClearFlags", "m_BackGroundColor", "orthographic", "orthographic size", "m_TargetTexture"
        };

        private readonly Scene _stage;
        private readonly int _level;

        internal Material Clay { get; }
        internal GameObject Wings { get; }
        internal Light Light { get; }
        internal Camera Camera { get; }

        internal ThumbnailStudio()
        {
            var canonical = Array.IndexOf(QualitySettings.names, Quality);
            if (canonical < 0)
            {
                throw new InvalidOperationException($"Part thumbnails are baked at the {Quality} quality level, which is gone.");
            }
            var yard = SceneManager.GetSceneByPath(YardPath);
            var opened = !yard.isLoaded;
            if (opened)
            {
                yard = EditorSceneManager.OpenScene(YardPath, OpenSceneMode.Additive);
            }
            try
            {
                var objects = yard.GetRootGameObjects();
                var shipyard = objects.Select(item => item.GetComponent<Shipyard>()).Single(item => item != null);
                var fields = new SerializedObject(shipyard);
                var shell = (MeshFilter)fields.FindProperty("_shell").objectReferenceValue;
                Clay = shell.GetComponent<MeshRenderer>().sharedMaterial;
                Wings = (GameObject)fields.FindProperty("_wingsPrefab").objectReferenceValue;
                _stage = EditorSceneManager.NewPreviewScene();
                Light = Copy(objects.SelectMany(item => item.GetComponentsInChildren<Light>()).Single());
                // URP gives a light its extra data on the first render otherwise, which would change the source.
                Light.GetUniversalAdditionalLightData();
                Camera = Copy(shipyard.GetComponent<Camera>());
                var angles = shipyard.transform.eulerAngles;
                // The yard keeps only the pitch and the turn of its camera.
                Camera.transform.rotation = Quaternion.Euler(angles.x, angles.y, 0);
                Camera.scene = _stage;
            }
            catch
            {
                // A studio that fails to open leaves no stage behind.
                if (_stage.IsValid())
                {
                    EditorSceneManager.ClosePreviewScene(_stage);
                }
                throw;
            }
            finally
            {
                if (opened)
                {
                    EditorSceneManager.CloseScene(yard, true);
                }
            }
            // Last, so a studio that fails to open leaves the editor's level alone.
            _level = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(canonical, false);
        }

        public void Dispose()
        {
            try
            {
                EditorSceneManager.ClosePreviewScene(_stage);
            }
            finally
            {
                QualitySettings.SetQualityLevel(_level, false);
            }
        }

        // The light, the camera and the pipeline that renders for them, as they are now.
        internal void Describe(StringBuilder text)
        {
            foreach (var component in Light.GetComponents<Component>().Concat(Camera.GetComponents<Component>()))
            {
                if (component is not Transform)
                {
                    Fingerprint.Settings(text, component, Framing);
                }
            }
            Fingerprint.Matrix(text, Matrix4x4.Rotate(Light.transform.rotation));
            Fingerprint.Matrix(text, Matrix4x4.Rotate(Camera.transform.rotation));
            Fingerprint.Pipeline(text);
        }

        // The longer side of the part as the camera of the yard sees it.
        internal float Side(string id)
        {
            var (across, along) = Spans(id);
            return Mathf.Max(across.y - across.x, along.y - along.x);
        }

        // The part on its own, ready to be photographed and described. Dispose of it afterwards.
        internal ThumbnailSubject Place(string id)
        {
            var root = new GameObject(id);
            SceneManager.MoveGameObjectToScene(root, _stage);
            if (ShipClay.Alone(PartThumbnailBake.Part(id)) is not { } field)
            {
                ShowNearWing(ShipClay.HangWings(Wings, root.transform).GetChild(0));
                return new ThumbnailSubject(id, root);
            }
            // The renderer first, for a surface that hands it what it paints with, and the mesh keeps the bounds the
            // surface gives it.
            var filter = root.AddComponent<MeshFilter>();
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Clay;
            var mesh = new Mesh { name = id, hideFlags = HideFlags.DontSave };
            filter.sharedMesh = mesh;
            // Finished, it shows the lighter mesh, as the yard does once a ship is left alone.
            var surface = new ClaySurface(renderer);
            // Owned before it is built, so a build that fails still lets go of them.
            var subject = new ThumbnailSubject(id, root, mesh, surface);
            try
            {
                surface.Finish(mesh, field, true);
            }
            catch
            {
                subject.Dispose();
                throw;
            }
            return subject;
        }

        // The part on its own in the middle of a transparent square, seen from the same angle as every other one.
        internal Texture2D Photograph(ThumbnailSubject subject, int size, float fill, int supersampling)
        {
            var (across, along) = subject.Clay ? Spans(subject.Id) : Seen(subject.Root);
            var rotation = Camera.transform.rotation;
            var middle = rotation * new Vector3((across.x + across.y) / 2, (along.x + along.y) / 2, 0);
            Camera.orthographic = true;
            Camera.orthographicSize = Mathf.Max(across.y - across.x, along.y - along.x) / 2 / fill;
            Camera.transform.position = middle - rotation * Vector3.forward * 20;
            var dark = Shoot(Color.black, size);
            var grey = Shoot(Color.grey, size);
            return Matte(dark, grey, size, supersampling);
        }

        private T Copy<T>(T original) where T : Component
        {
            var copy = new GameObject(original.name).AddComponent<T>();
            EditorUtility.CopySerialized(original, copy);
            copy.transform.SetPositionAndRotation(original.transform.position, original.transform.rotation);
            // URP keeps shadows, post-processing and antialiasing on an extra component.
            foreach (var extra in original.GetComponents<MonoBehaviour>())
            {
                if (extra.GetType().Namespace == "UnityEngine.Rendering.Universal")
                {
                    var added = copy.gameObject.GetComponent(extra.GetType());
                    if (!added)
                    {
                        added = copy.gameObject.AddComponent(extra.GetType());
                    }
                    EditorUtility.CopySerialized(extra, added);
                }
            }
            SceneManager.MoveGameObjectToScene(copy.gameObject, _stage);
            return copy;
        }

        // The pair is far wider than any clay part and would leave each panel too small to read, so only the wing
        // nearer the camera is shown.
        private void ShowNearWing(Transform wings)
        {
            var forward = Camera.transform.forward;
            var sides = Enumerable.Range(0, wings.childCount).Select(wings.GetChild)
                .Where(side => side.GetComponentInChildren<MeshRenderer>() != null).ToList();
            var near = sides.OrderBy(side => Vector3.Dot(side.GetComponentInChildren<MeshRenderer>().bounds.center,
                forward)).First();
            foreach (var side in sides)
            {
                side.gameObject.SetActive(side == near);
            }
        }

        // From the meshes that show, as the camera of the yard sees them.
        private (Vector2 Across, Vector2 Along) Seen(GameObject subject)
        {
            var inverse = Quaternion.Inverse(Camera.transform.rotation);
            var low = Vector3.positiveInfinity;
            var high = Vector3.negativeInfinity;
            foreach (var filter in subject.GetComponentsInChildren<MeshFilter>())
            {
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    var seen = inverse * filter.transform.TransformPoint(vertex);
                    low = Vector3.Min(low, seen);
                    high = Vector3.Max(high, seen);
                }
            }
            return (new Vector2(low.x, high.x), new Vector2(low.y, high.y));
        }

        // Measured from the shape itself, so a finer or coarser mesh frames the same.
        private (Vector2 Across, Vector2 Along) Spans(string id)
        {
            var part = PartThumbnailBake.Part(id);
            var rotation = Camera.transform.rotation;
            return (ShipClay.Span(part, rotation * Vector3.right), ShipClay.Span(part, rotation * Vector3.up));
        }

        private Color[] Shoot(Color background, int size)
        {
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = background;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(size, size,
                GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.D32_SFloat_S8_UInt));
            var active = RenderTexture.active;
            var image = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            try
            {
                RenderPipeline.SubmitRenderRequest(Camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                image.Apply();
                return image.GetPixels();
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
            }
        }

        // The same part in front of two backgrounds. How much of the background shows through is its transparency, and
        // whatever post-processing the yard applies stays in the colour.
        private static Texture2D Matte(Color[] dark, Color[] grey, int size, int supersampling)
        {
            var pixels = size / supersampling;
            var picture = new Texture2D(pixels, pixels, TextureFormat.RGBA32, false);
            var behind = dark[0];
            var step = grey[0] - dark[0];
            for (var y = 0; y < pixels; y++)
            {
                for (var x = 0; x < pixels; x++)
                {
                    var color = Color.clear;
                    for (var i = 0; i < supersampling * supersampling; i++)
                    {
                        var at = (y * supersampling + i / supersampling) * size + x * supersampling + i % supersampling;
                        color += Cover(dark[at], grey[at], behind, step);
                    }
                    color /= supersampling * supersampling;
                    picture.SetPixel(x, y, Straight(color));
                }
            }
            picture.Apply();
            return picture;
        }

        // Premultiplied linear colour and coverage of one sample.
        private static Color Cover(Color dark, Color grey, Color behind, Color step)
        {
            var through = ((grey.r - dark.r) / step.r + (grey.g - dark.g) / step.g + (grey.b - dark.b) / step.b) / 3;
            var alpha = Mathf.Clamp01(1 - through);
            var color = dark - behind * (1 - alpha);
            return new Color(Mathf.Max(0, color.r), Mathf.Max(0, color.g), Mathf.Max(0, color.b), alpha);
        }

        private static Color Straight(Color premultiplied)
        {
            if (premultiplied.a < 1f / 255)
            {
                return Color.clear;
            }
            var linear = premultiplied / premultiplied.a;
            return new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(linear.r)), Mathf.LinearToGammaSpace(Mathf.Clamp01(linear.g)),
                Mathf.LinearToGammaSpace(Mathf.Clamp01(linear.b)), premultiplied.a);
        }
    }
}
