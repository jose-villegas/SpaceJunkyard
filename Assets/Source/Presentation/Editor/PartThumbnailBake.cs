using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SpaceJunkyard.World.Ships;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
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
        // Twice the largest size the tray shows them at on a desktop screen.
        internal const int Pixels = 192;
        internal const string Folder = "Assets/UI/Parts";
        private const string ListPath = "Assets/UI/Resources/" + PartThumbnails.ResourceName + ".asset";
        private const string CatalogPath = "Assets/Ships/Modules.asset";
        // How much of the square the part fills along its longer side.
        private const float Fill = 0.88f;
        // Rendered this many times larger, then averaged, for smooth edges.
        private const int Supersampling = 2;
        // Raise when the way of rendering changes while every input stays the same.
        private const int Version = 1;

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
                    var picture = studio.Photograph(id, Pixels * Supersampling, fill, Supersampling);
                    File.WriteAllBytes($"{Folder}/{id}.png", picture.EncodeToPNG());
                    Object.DestroyImmediate(picture);
                    pictures.Add(new PartThumbnail { Id = id, Size = 1, Source = Source(id, studio, fill) });
                }
            }
            for (var i = 0; i < pictures.Count; i++)
            {
                var picture = pictures[i];
                picture.Picture = ImportSprite($"{Folder}/{picture.Id}.png");
                pictures[i] = picture;
            }
            SaveList(pictures.ToArray());
            Debug.Log($"Baked {pictures.Count} part thumbnails into {Folder}.");
        }

        // What each picture would be rendered from now, by module ID.
        internal static Dictionary<string, string> CurrentSources()
        {
            using var studio = new ThumbnailStudio();
            return Fills(studio).ToDictionary(item => item.Id, item => Source(item.Id, studio, item.Fill));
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

        // Everything a picture depends on: the shape and paint of the clay or the prefab, the files of their materials
        // and shaders, the light and the angle of the yard, and the size and framing of the picture.
        internal static string Source(string id, ThumbnailStudio studio, float fill)
        {
            var text = new StringBuilder(
                FormattableString.Invariant($"{Version} {Pixels} {fill:F3} {Supersampling}\n"));
            text.Append(studio.Describe());
            if (ShipClay.Alone(Part(id)) is { } field)
            {
                AppendField(text, field);
                AppendFiles(text, AssetDatabase.GetAssetPath(studio.Clay));
            }
            else
            {
                var root = ShipClay.WingRoot(studio.Wings);
                text.Append(FormattableString.Invariant($"{root.x:F4} {root.y:F4} {root.z:F4}\n"));
                AppendFiles(text, AssetDatabase.GetAssetPath(studio.Wings));
            }
            using var sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString())).Select(b => b.ToString("x2")));
        }

        internal static ShipPart Part(string id)
        {
            return new ShipPart { Id = id, Position = Vector3.zero, Rotation = Quaternion.identity, Join = ClayJoin.Soft };
        }

        private static ShipCatalog Catalog()
        {
            return AssetDatabase.LoadAssetAtPath<ShipCatalog>(CatalogPath);
        }

        // Samples the distance and the paint coordinates on a grid around the piece. A finer or coarser mesh of the same
        // clay looks the same and keeps the picture.
        private static void AppendField(StringBuilder text, ClayField field)
        {
            const int steps = 16;
            var reach = (Vector3)field.Pieces[0].Extents() + Vector3.one * 0.1f;
            for (var i = 0; i < steps * steps * steps; i++)
            {
                var grid = new Vector3(i % steps, i / steps % steps, i / (steps * steps)) / (steps - 1);
                var point = Vector3.Scale(grid * 2 - Vector3.one, reach);
                var paint = field.PaintCoordinates(point);
                text.Append(Mathf.RoundToInt(field.Distance(point) * 1000)).Append(' ')
                    .Append(Mathf.RoundToInt(paint.x * 1000)).Append(' ').Append(Mathf.RoundToInt(paint.y * 1000)).Append(' ')
                    .Append(Mathf.RoundToInt(paint.z * 1000)).Append(' ').Append(Mathf.RoundToInt(paint.w * 1000)).Append('\n');
            }
        }

        // The asset and what it uses, with the files that its shaders include. Scripts only add behaviour.
        private static void AppendFiles(StringBuilder text, string asset)
        {
            var files = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var path in AssetDatabase.GetDependencies(asset, true))
            {
                if (!path.EndsWith(".cs", StringComparison.Ordinal))
                {
                    AddWithIncludes(files, path);
                }
            }
            foreach (var path in files)
            {
                text.Append(path).Append('\n').Append(Contents(path)).Append('\n');
            }
        }

        private static void AddWithIncludes(ISet<string> files, string path)
        {
            if (!files.Add(path) || !(path.EndsWith(".shader") || path.EndsWith(".hlsl")))
            {
                return;
            }
            foreach (Match include in Regex.Matches(File.ReadAllText(path), "#include(?:_with_pragmas)?\\s+\"([^\"]+)\""))
            {
                var name = include.Groups[1].Value;
                // Package files change with the package version, which the project pins.
                if (!name.StartsWith("Packages/", StringComparison.Ordinal))
                {
                    AddWithIncludes(files, Path.Combine(Path.GetDirectoryName(path) ?? "", name).Replace('\\', '/'));
                }
            }
        }

        // Text the same on every checkout, whatever its line endings.
        private static string Contents(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Contains((byte)0))
            {
                using var sha = SHA256.Create();
                return Convert.ToBase64String(sha.ComputeHash(bytes));
            }
            return Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n");
        }

        private static Sprite ImportSprite(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.maxTextureSize = 256;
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

    // The light, camera angle, clay material and wings of the yard, on an empty stage of their own.
    internal sealed class ThumbnailStudio : IDisposable
    {
        private const string YardPath = "Assets/Scenes/Shipyard.unity";

        private readonly Scene _stage;
        private readonly Light _light;
        private readonly Camera _camera;

        internal Material Clay { get; }
        internal GameObject Wings { get; }

        internal ThumbnailStudio()
        {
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
                _light = Copy(objects.SelectMany(item => item.GetComponentsInChildren<Light>()).Single());
                _camera = Copy(shipyard.GetComponent<Camera>());
                var angles = shipyard.transform.eulerAngles;
                // The yard keeps only the pitch and the turn of its camera.
                _camera.transform.rotation = Quaternion.Euler(angles.x, angles.y, 0);
                _camera.scene = _stage;
            }
            finally
            {
                if (opened)
                {
                    EditorSceneManager.CloseScene(yard, true);
                }
            }
        }

        public void Dispose()
        {
            EditorSceneManager.ClosePreviewScene(_stage);
        }

        // The settings of the light and the camera that change how a part looks.
        internal string Describe()
        {
            var color = _light.color;
            var light = _light.transform.rotation.eulerAngles;
            var view = _camera.transform.rotation.eulerAngles;
            return FormattableString.Invariant(
                $"{color.r:F3} {color.g:F3} {color.b:F3} {_light.intensity:F3} {light.x:F2} {light.y:F2} {light.z:F2} ") +
                FormattableString.Invariant(
                    $"{_light.shadows} {_light.shadowStrength:F3} {view.x:F2} {view.y:F2} {_camera.allowHDR}\n");
        }

        internal void SetLight(float intensity)
        {
            _light.intensity = intensity;
        }

        // The longer side of the part as the camera of the yard sees it.
        internal float Side(string id)
        {
            var (across, along) = Spans(id);
            return Mathf.Max(across.y - across.x, along.y - along.x);
        }

        // The part on its own in the middle of a transparent square, seen from the same angle as every other one.
        internal Texture2D Photograph(string id, int size, float fill, int supersampling)
        {
            var subject = Place(id);
            try
            {
                var clay = subject.GetComponent<MeshFilter>() != null;
                var (across, along) = clay ? Spans(id) : Seen(subject);
                var rotation = _camera.transform.rotation;
                var middle = rotation * new Vector3((across.x + across.y) / 2, (along.x + along.y) / 2, 0);
                _camera.orthographic = true;
                _camera.orthographicSize = Mathf.Max(across.y - across.x, along.y - along.x) / 2 / fill;
                _camera.transform.position = middle - rotation * Vector3.forward * 20;
                var dark = Shoot(Color.black, size);
                var grey = Shoot(Color.grey, size);
                return Matte(dark, grey, size, supersampling);
            }
            finally
            {
                Object.DestroyImmediate(subject);
            }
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

        private GameObject Place(string id)
        {
            var subject = new GameObject(id);
            SceneManager.MoveGameObjectToScene(subject, _stage);
            if (ShipClay.Alone(PartThumbnailBake.Part(id)) is { } field)
            {
                var mesh = new Mesh { name = id, indexFormat = IndexFormat.UInt32 };
                using (var surface = new ClaySurface())
                {
                    surface.Finish(mesh, field, true);
                }
                mesh.RecalculateBounds();
                subject.AddComponent<MeshFilter>().sharedMesh = mesh;
                subject.AddComponent<MeshRenderer>().sharedMaterial = Clay;
            }
            else
            {
                ShowNearWing(ShipClay.HangWings(Wings, subject.transform).GetChild(0));
            }
            return subject;
        }

        // The pair is far wider than any clay part and would leave each panel too small to read, so only the wing
        // nearer the camera is shown.
        private void ShowNearWing(Transform wings)
        {
            var forward = _camera.transform.forward;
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
            var inverse = Quaternion.Inverse(_camera.transform.rotation);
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
            var rotation = _camera.transform.rotation;
            return (ShipClay.Span(part, rotation * Vector3.right), ShipClay.Span(part, rotation * Vector3.up));
        }

        private Color[] Shoot(Color background, int size)
        {
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = background;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(size, size,
                GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.D32_SFloat_S8_UInt));
            var active = RenderTexture.active;
            var image = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            try
            {
                RenderPipeline.SubmitRenderRequest(_camera, new RenderPipeline.StandardRequest { destination = target });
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
