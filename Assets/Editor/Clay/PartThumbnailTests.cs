using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Editor;
using SpaceJunkyard.Presentation.Yard;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests.Clay
{
    public class PartThumbnailTests
    {
        private const string Hold = "hold.standard";
        private const string Wing = "solar.wing";
        private const string Impressions = "Assets/Art/Clay/Impressions.png";
        private const string Unrelated = "Assets/UI/Lucide/wallet.png";
        // Both pipeline assets apply it after the default profile.
        private const string QualityProfile = "Assets/Settings/SampleSceneProfile.asset";
        // A scene without the yard's camera, light and clay.
        private const string NotAYard = "Assets/Scenes/SampleScene.unity";

        [Test]
        public void GeneratedFilesAreFresh()
        {
            CollectionAssert.IsEmpty(GeneratedFiles.Problems().ToArray());
            var pictures = PartThumbnails.Load();
            Assert.IsNotNull(pictures, PartThumbnailBake.HowToRebake);
            var sources = PartThumbnailBake.CurrentSources();
            CollectionAssert.AreEquivalent(sources.Keys, pictures.Pictures.Select(item => item.Id),
                $"Every module needs exactly one picture. {PartThumbnailBake.HowToRebake}");
            foreach (var (id, source) in sources)
            {
                var picture = pictures.Pictures.Single(item => item.Id == id);
                Assert.AreEqual(1, picture.Size, id);
                CollectionAssert.IsEmpty(PartThumbnailBake.Problems(picture, source), $"{id}: {PartThumbnailBake.HowToRebake}");
                Assert.AreEqual(PartThumbnailBake.Pixels, picture.Picture.texture.width, id);
                Assert.AreEqual(PartThumbnailBake.Pixels, picture.Picture.texture.height, id);
            }
        }

        [Test]
        public void PicturesShowThePartAloneOnATransparentSquare()
        {
            foreach (var file in Directory.GetFiles(PartThumbnailBake.Folder, "*.png"))
            {
                var image = new Texture2D(2, 2);
                try
                {
                    Assert.IsTrue(image.LoadImage(File.ReadAllBytes(file)), file);
                    var pixels = image.GetPixels32();
                    var last = PartThumbnailBake.Pixels - 1;
                    // Nothing, the shadow included, is cut off at the edge.
                    for (var i = 0; i <= last; i++)
                    {
                        foreach (var (x, y) in new[] { (i, 0), (i, last), (0, i), (last, i) })
                        {
                            Assert.AreEqual(0, pixels[y * PartThumbnailBake.Pixels + x].a, $"{file} at {x}, {y}");
                        }
                    }
                    var solid = pixels.Count(pixel => pixel.a == 255) / (float)pixels.Length;
                    // The thin wing covers the least.
                    Assert.Greater(solid, 0.05f, $"{file} shows too little of its part");
                    Assert.Less(solid, 0.8f, $"{file} has no room around its part");
                }
                finally
                {
                    Object.DestroyImmediate(image);
                }
            }
        }

        [Test]
        public void EveryPictureSitsOnASoftShadow()
        {
            foreach (var file in Directory.GetFiles(PartThumbnailBake.Folder, "*.png"))
            {
                var image = new Texture2D(2, 2);
                try
                {
                    Assert.IsTrue(image.LoadImage(File.ReadAllBytes(file)), file);
                    var pixels = image.GetPixels32();
                    var size = PartThumbnailBake.Pixels;
                    // Shadow alone is black and never solid. The part is solid.
                    var shadow = Enumerable.Range(0, pixels.Length).Where(i =>
                        pixels[i].a > 0 && pixels[i].a < 255 && Math.Max(pixels[i].r, Math.Max(pixels[i].g, pixels[i].b)) <= 8).ToList();
                    var part = Enumerable.Range(0, pixels.Length).Where(i => pixels[i].a == 255).ToList();
                    Assert.Greater(shadow.Count, pixels.Length / 100, $"{file} has no shadow");
                    Assert.Less(shadow.Average(i => i / size), part.Average(i => i / size), $"{file}: the shadow is not below the part");
                    Assert.Less(shadow.Max(i => pixels[i].a), 230, $"{file}: the shadow has a hard core");
                }
                finally
                {
                    Object.DestroyImmediate(image);
                }
            }
        }

        [Test]
        public void TheShadowsSettingsArePartOfEveryPicture()
        {
            using var studio = new ThumbnailStudio();
            var fill = PartThumbnailBake.Fills(studio).Single(item => item.Id == Hold).Fill;
            var before = PartThumbnailBake.Source(studio, Hold, fill);
            var strength = studio.ShadowStrength;
            var spread = studio.ShadowSpread;
            var softness = studio.ShadowSoftness;
            try
            {
                studio.ShadowStrength = strength / 2;
                Assert.AreNotEqual(before, PartThumbnailBake.Source(studio, Hold, fill), "A lighter shadow");
                studio.ShadowStrength = strength;
                studio.ShadowSpread = spread * 2;
                Assert.AreNotEqual(before, PartThumbnailBake.Source(studio, Hold, fill), "A wider shadow");
                studio.ShadowSpread = spread;
                studio.ShadowSoftness = softness * 2;
                Assert.AreNotEqual(before, PartThumbnailBake.Source(studio, Hold, fill), "A softer shadow");
            }
            finally
            {
                studio.ShadowStrength = strength;
                studio.ShadowSpread = spread;
                studio.ShadowSoftness = softness;
            }
            Assert.AreEqual(before, PartThumbnailBake.Source(studio, Hold, fill), "Put back");
        }

        [Test]
        public void AShadowOnlyDarkensWhatIsBehindIt()
        {
            using var studio = new ThumbnailStudio();
            var strength = studio.ShadowStrength;
            foreach (var (id, fill) in PartThumbnailBake.Fills(studio))
            {
                Color32[] bare;
                Color32[] shaded;
                using (var subject = studio.Place(id))
                {
                    try
                    {
                        studio.ShadowStrength = 0;
                        bare = Pixels(studio.Photograph(subject, 2 * PartThumbnailBake.Pixels, fill, 2));
                    }
                    finally
                    {
                        studio.ShadowStrength = strength;
                    }
                    shaded = Pixels(studio.Photograph(subject, 2 * PartThumbnailBake.Pixels, fill, 2));
                }
                var indices = Enumerable.Range(0, bare.Length).ToList();
                // Where nothing of the part shows, only black may appear.
                var halo = indices.Where(i => bare[i].a == 0 && shaded[i].a > 0 && Brightest(shaded[i]) > 2);
                CollectionAssert.IsEmpty(halo.Take(3).Select(i => $"{i % PartThumbnailBake.Pixels}, {i / PartThumbnailBake.Pixels}: {shaded[i]}"), id);
                var changed = indices.Where(i => bare[i].a == 255 && !bare[i].Equals(shaded[i]));
                CollectionAssert.IsEmpty(changed.Take(3).Select(i => $"{bare[i]} became {shaded[i]}"), $"{id}: the part's own colours");
            }
        }

        [Test]
        public void EveryShadowFadesOverManyPixels()
        {
            using var studio = new ThumbnailStudio();
            var size = PartThumbnailBake.Pixels;
            foreach (var (id, fill) in PartThumbnailBake.Fills(studio))
            {
                Color32[] pixels;
                using (var subject = studio.Place(id))
                {
                    pixels = Pixels(studio.Photograph(subject, 2 * size, fill, 2));
                }
                // Straight down from the lowest point of the part, rows counting up from the bottom.
                var lowest = Enumerable.Range(0, pixels.Length).Where(i => pixels[i].a == 255).Min(i => i / size);
                var x = Enumerable.Range(0, size).First(column => pixels[lowest * size + column].a == 255);
                var shadow = Enumerable.Range(0, lowest).Reverse().Select(y => pixels[y * size + x])
                    .SkipWhile(pixel => Brightest(pixel) > 8).TakeWhile(pixel => pixel.a > 0).Select(pixel => (int)pixel.a).ToList();
                Assert.GreaterOrEqual(shadow.Distinct().Count(), 6, $"{id}: the shadow ends at once ({string.Join(" ", shadow)})");
                var steepest = shadow.Zip(shadow.Skip(1).Append(0), (a, b) => Math.Abs(a - b)).Max();
                Assert.Less(steepest, 40, $"{id}: the shadow has a hard edge ({string.Join(" ", shadow)})");
            }
        }

        // What the bake would write for a part that only came as data.
        [Test]
        public void APartMadeOnlyOfDataHasAPicture()
        {
            DataParts.PutIn();
            try
            {
                using var studio = new ThumbnailStudio();
                var fills = PartThumbnailBake.Fills(studio);
                foreach (var id in DataParts.Ids)
                {
                    using var subject = studio.Place(id);
                    var pixels = Pixels(studio.Photograph(subject, 2 * PartThumbnailBake.Pixels, fills.Single(item => item.Id == id).Fill, 2));
                    var solid = pixels.Count(pixel => pixel.a == 255) / (float)pixels.Length;
                    Assert.That(solid, Is.InRange(0.05f, 0.8f), id);
                    Assert.AreEqual(0, pixels[0].a, id);
                }
            }
            finally
            {
                DataParts.TakeOut();
            }
        }

        [Test]
        public void AHiddenMeshChangesNothing()
        {
            using var studio = new ThumbnailStudio();
            var fill = PartThumbnailBake.Fills(studio).Single(item => item.Id == Wing).Fill;
            using var subject = studio.Place(Wing);
            var source = PartThumbnailBake.Source(studio, subject, fill);
            var before = Pixels(studio.Photograph(subject, PartThumbnailBake.Pixels, fill, 1));
            // Below the wing, where it would move the frame and cast a shadow if it counted.
            var hidden = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hidden.transform.SetParent(subject.Root.transform, false);
            hidden.transform.localPosition = Vector3.down * 3;
            hidden.transform.localScale = Vector3.one * 2;
            hidden.GetComponent<Renderer>().enabled = false;
            Assert.AreEqual(source, PartThumbnailBake.Source(studio, subject, fill), "Source");
            CollectionAssert.AreEqual(before, Pixels(studio.Photograph(subject, PartThumbnailBake.Pixels, fill, 1)),
                "Framing and shadow");
        }

        [Test]
        public void OneBrushTexelIsPartOfThePicture()
        {
            using var studio = new ThumbnailStudio();
            var fill = PartThumbnailBake.Fills(studio).Single(item => item.Id == Hold).Fill;
            using var subject = studio.Place(Hold);
            var before = PartThumbnailBake.Source(studio, subject, fill);
            var block = new MaterialPropertyBlock();
            subject.Root.GetComponent<Renderer>().GetPropertyBlock(block);
            var brushes = (Texture2D)block.GetTexture("_ClayBrushes");
            // The mesh stays as it is; only the paint changes.
            brushes.SetPixel(0, 0, brushes.GetPixel(0, 0) + new Color(0.01f, 0, 0, 0));
            brushes.Apply(false, false);
            Assert.AreNotEqual(before, PartThumbnailBake.Source(studio, subject, fill));
        }

        [Test]
        public void AStudioThatFailsToOpenLeavesNothingBehind()
        {
            var previews = EditorSceneManager.previewSceneCount;
            var scenes = SceneManager.sceneCount;
            var level = QualitySettings.GetQualityLevel();
            Assert.Catch(() => new ThumbnailStudio(NotAYard).Dispose());
            Assert.AreEqual(previews, EditorSceneManager.previewSceneCount, "Stages");
            Assert.AreEqual(scenes, SceneManager.sceneCount, "Scenes");
            Assert.AreEqual(level, QualitySettings.GetQualityLevel(), "Quality level");
        }

        [Test]
        public void EachRecordNamesItsOwnPictureFile()
        {
            var pictures = PartThumbnails.Load().Pictures;
            var sources = PartThumbnailBake.CurrentSources();
            var small = Array.FindIndex(pictures, item => item.Id == Hold);
            var large = Array.FindIndex(pictures, item => item.Id == "hold.large");
            var swapped = (PartThumbnail[])pictures.Clone();
            (swapped[small].Picture, swapped[large].Picture) = (pictures[large].Picture, pictures[small].Picture);
            CollectionAssert.IsNotEmpty(PartThumbnailBake.Problems(swapped[small], sources[Hold]), "The pictures swapped");
            CollectionAssert.IsNotEmpty(PartThumbnailBake.Problems(swapped[large], sources["hold.large"]));
            var copied = pictures[small];
            copied.Output = pictures[large].Output;
            CollectionAssert.IsNotEmpty(PartThumbnailBake.Problems(copied, sources[Hold]), "Another file's pixels");
            copied = pictures[small];
            copied.PicturePath = pictures[large].PicturePath;
            CollectionAssert.IsNotEmpty(PartThumbnailBake.Problems(copied, sources[Hold]), "Another file's name");
        }

        [Test]
        public void AnyChangeToWhatAPictureShowsMakesItStale()
        {
            using var studio = new ThumbnailStudio();
            var fill = PartThumbnailBake.Fills(studio).Single(item => item.Id == Hold).Fill;
            var before = PartThumbnailBake.Source(studio, Hold, fill);
            Assert.AreEqual(before, PartThumbnailBake.Source(studio, Hold, fill), "Repeatable");
            Assert.AreNotEqual(before, PartThumbnailBake.Source(studio, "hold.large", fill), "Another shape");
            Assert.AreNotEqual(before, PartThumbnailBake.Source(studio, Hold, fill * 1.05f), "Other framing");

            // Whatever the camera or the light do to the picture.
            Assert.AreNotEqual(before, Changed(studio, fill, () => studio.Light.shadows = LightShadows.None), "Light shadows");
            foreach (var setting in new[] { "m_RenderShadows", "m_RenderPostProcessing", "m_Antialiasing" })
            {
                Assert.AreNotEqual(before, Changed(studio, fill, () => SetCamera(studio, setting)), setting);
            }
            Assert.AreNotEqual(before, Changed(studio, fill, () => studio.Light.intensity = 1), "Light intensity");

            // The mesh as generated, not only the shape it was made from.
            using (var subject = studio.Place(Hold))
            {
                var mesh = subject.Root.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(before, PartThumbnailBake.Source(studio, subject, fill), "Placed alike");
                mesh.normals = mesh.normals.Select(normal => -normal).ToArray();
                Assert.AreNotEqual(before, PartThumbnailBake.Source(studio, subject, fill), "Normals");
            }

            // How the clay's texture is read.
            Assert.AreNotEqual(before, Imported(Impressions, importer => importer.sRGBTexture = !importer.sRGBTexture,
                () => PartThumbnailBake.Source(studio, Hold, fill)), "Colour space of the clay's impressions");

            // Not what the picture is made without, nor the photographs taken before it.
            using (var booster = studio.Place("drive.booster"))
            {
                Object.DestroyImmediate(studio.Photograph(booster, 64, fill, 1));
            }
            Assert.AreEqual(before, PartThumbnailBake.Source(studio, Hold, fill), "After another photograph");
            Assert.AreEqual(before, Changed(studio, fill, () => studio.Camera.backgroundColor = Color.magenta),
                "The bake sets its own backgrounds");
            Assert.AreEqual(before, Imported(Unrelated, importer => importer.mipmapEnabled = !importer.mipmapEnabled,
                () => PartThumbnailBake.Source(studio, Hold, fill)), "A texture the clay does not use");
            var culture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fi-FI");
                Assert.AreEqual(before, PartThumbnailBake.Source(studio, Hold, fill), "Decimal commas");
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
                Assert.AreEqual(before, PartThumbnailBake.Source(studio, Hold, fill), "Other digits and calendar");
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = culture;
            }
        }

        [Test]
        public void TheQualityLevelsVolumeProfileIsPartOfEveryPicture()
        {
            using var studio = new ThumbnailStudio();
            var fill = PartThumbnailBake.Fills(studio).Single(item => item.Id == Hold).Fill;
            var before = PartThumbnailBake.Source(studio, Hold, fill);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(QualityProfile);
            var effect = profile.components.Single(item => item.GetType().Name == "Bloom");
            var fields = new SerializedObject(effect);
            var strength = fields.FindProperty("intensity.m_Value");
            var original = strength.floatValue;
            // So the editor does not save the profile again on its way out.
            var dirty = EditorUtility.IsDirty(effect);
            try
            {
                strength.floatValue = original + 1;
                fields.ApplyModifiedPropertiesWithoutUndo();
                Assert.AreNotEqual(before, PartThumbnailBake.Source(studio, Hold, fill), "Another bloom");
            }
            finally
            {
                strength.floatValue = original;
                fields.ApplyModifiedPropertiesWithoutUndo();
                if (!dirty)
                {
                    EditorUtility.ClearDirty(effect);
                }
            }
            Assert.AreEqual(before, PartThumbnailBake.Source(studio, Hold, fill), "Put back");
        }

        [Test]
        public void TheCurveIsPartOfEveryPicture()
        {
            using var studio = new ThumbnailStudio();
            var fill = PartThumbnailBake.Fills(studio).Single(item => item.Id == Hold).Fill;
            using var subject = studio.Place(Hold);
            StringAssert.Contains("Assets/Art/Look/LookCurve.hlsl", PartThumbnailBake.Describe(studio, subject, fill));
        }

        [Test]
        public void TheEditorsQualityLevelDoesNotChangeTheVerdict()
        {
            var sources = PartThumbnailBake.CurrentSources();
            var level = QualitySettings.GetQualityLevel();
            var other = Array.FindIndex(QualitySettings.names, name => name != ThumbnailStudio.Quality);
            try
            {
                QualitySettings.SetQualityLevel(other, false);
                CollectionAssert.AreEquivalent(sources, PartThumbnailBake.CurrentSources(), QualitySettings.names[other]);
                Assert.AreEqual(other, QualitySettings.GetQualityLevel(), "The bake puts the editor's level back");
            }
            finally
            {
                QualitySettings.SetQualityLevel(level, false);
            }
        }

        [Test]
        public void PhotographsLeaveNoMeshesOrTexturesBehind()
        {
            using var studio = new ThumbnailStudio();
            var fills = PartThumbnailBake.Fills(studio);
            // The pipeline keeps one mesh of its own from its first render on a new stage.
            Bake(studio, fills);
            var meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            var textures = Resources.FindObjectsOfTypeAll<Texture2D>().Length;
            Bake(studio, fills);
            Bake(studio, fills);
            Assert.AreEqual(meshes, Resources.FindObjectsOfTypeAll<Mesh>().Length, "Repeated bakes keep no meshes");
            // Such as the brushes each clay surface paints with.
            Assert.AreEqual(textures, Resources.FindObjectsOfTypeAll<Texture2D>().Length, "Repeated bakes keep no textures");
        }

        private static void Bake(ThumbnailStudio studio, System.Collections.Generic.List<(string Id, float Fill)> fills)
        {
            foreach (var (id, fill) in fills)
            {
                using var subject = studio.Place(id);
                PartThumbnailBake.Source(studio, subject, fill);
                Object.DestroyImmediate(studio.Photograph(subject, 64, fill, 1));
            }
        }

        private static Color32[] Pixels(Texture2D picture)
        {
            try
            {
                return picture.GetPixels32();
            }
            finally
            {
                Object.DestroyImmediate(picture);
            }
        }

        private static int Brightest(Color32 pixel)
        {
            return Math.Max(pixel.r, Math.Max(pixel.g, pixel.b));
        }

        // The source after a change to the stage, with the stage put back.
        private static string Changed(ThumbnailStudio studio, float fill, Action change)
        {
            var light = EditorJsonUtility.ToJson(studio.Light);
            var camera = studio.Camera.gameObject.GetComponents<Component>().Select(EditorJsonUtility.ToJson).ToList();
            try
            {
                change();
                return PartThumbnailBake.Source(studio, Hold, fill);
            }
            finally
            {
                EditorJsonUtility.FromJsonOverwrite(light, studio.Light);
                var parts = studio.Camera.gameObject.GetComponents<Component>();
                for (var i = 0; i < parts.Length; i++)
                {
                    EditorJsonUtility.FromJsonOverwrite(camera[i], parts[i]);
                }
            }
        }

        // Flips a setting the yard camera's URP data holds.
        private static void SetCamera(ThumbnailStudio studio, string setting)
        {
            var data = studio.Camera.GetComponents<MonoBehaviour>()
                .Single(item => item.GetType().Name == "UniversalAdditionalCameraData");
            var fields = new SerializedObject(data);
            var property = fields.FindProperty(setting);
            Assert.IsNotNull(property, setting);
            if (property.propertyType == SerializedPropertyType.Boolean)
            {
                property.boolValue = !property.boolValue;
            }
            else
            {
                property.intValue = property.intValue == 0 ? 1 : 0;
            }
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        // The source with a texture imported another way, then imported as before.
        private static string Imported(string path, Action<TextureImporter> change, Func<string> source)
        {
            var meta = File.ReadAllText(path + ".meta");
            try
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                change(importer);
                importer.SaveAndReimport();
                return source();
            }
            finally
            {
                File.WriteAllText(path + ".meta", meta);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
        }
    }
}
