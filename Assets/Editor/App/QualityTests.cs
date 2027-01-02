using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests.App
{
    public class QualityTests
    {
        private int _level;

        private static UniversalRenderPipelineAsset Pipeline => (UniversalRenderPipelineAsset)QualitySettings.renderPipeline;

        [SetUp]
        public void Remember()
        {
            _level = QualitySettings.GetQualityLevel();
        }

        [TearDown]
        public void PutBack()
        {
            Quality.Use(null);
            PictureQuality.Release();
            QualitySettings.SetQualityLevel(_level, false);
        }

        // What a device draws unless somebody chooses. The other levels are free to change.
        [TestCase("PC")]
        [TestCase("Mobile")]
        public void ADeviceLeftAloneDrawsWhatTheProjectSettingsHold(string platform)
        {
            var asset = Stand(platform);
            Quality.Use(null);
            Assert.AreEqual(asset.renderScale, Quality.Scale.Value, 1e-4f);
            Assert.AreEqual(PictureQuality.ShadowsOf(asset), Quality.YardShadows.Value);
            Assert.AreEqual(PictureQuality.GlowOf(asset.volumeProfile), Quality.Glow.Value);
            Assert.AreEqual(platform == "PC" ? EdgeSmoothing.SMAA : EdgeSmoothing.FXAA, Quality.SmoothEdges.Value);
            Assert.AreSame(asset, Pipeline, "Nothing is touched");
            Assert.IsTrue(asset.volumeProfile.TryGet(out Bloom bloom));
            Assert.AreEqual(bloom.maxIterations.value, PictureQuality.GlowSteps(Quality.Glow.Value));
        }

        [Test]
        public void MobileSmoothsEdgesAtMediumAndHigh()
        {
            Stand("Mobile");
            CollectionAssert.AreEqual(new[] { "Off", "FXAA", "SMAA" }, Quality.SmoothEdges.Steps);
            Assert.AreEqual(Changes.Live, Quality.SmoothEdges.When);
            Quality.Use(PictureLevel.Low);
            Assert.AreEqual(EdgeSmoothing.Off, Quality.SmoothEdges.Value);
            Quality.Use(PictureLevel.Medium);
            Assert.AreEqual(EdgeSmoothing.FXAA, Quality.SmoothEdges.Value);
            Quality.Use(PictureLevel.High);
            Assert.AreEqual(EdgeSmoothing.FXAA, Quality.SmoothEdges.Value);
        }

        [TestCase("PC")]
        [TestCase("Mobile")]
        public void EveryLevelHasAStepOfEveryDial(string platform)
        {
            Stand(platform);
            foreach (PictureLevel level in Enum.GetValues(typeof(PictureLevel)))
            {
                Quality.Use(level);
                foreach (var dial in Quality.Dials)
                {
                    Assert.GreaterOrEqual(dial.Step, 0, $"{dial.Key} at {level}");
                }
            }
        }

        // Changes to the asset itself would end up in the project.
        [Test]
        public void DialsTurnACopyAndLeaveTheProjectSettingsAlone()
        {
            var asset = Stand("PC");
            var before = Written(asset);
            Quality.Scale.Choose(0.5f);
            Quality.YardShadows.Choose(1024);
            Quality.Glow.Choose(GlowSize.Quarter);
            var copy = Pipeline;
            Assert.AreNotSame(asset, copy);
            Assert.IsFalse(EditorUtility.IsPersistent(copy) || EditorUtility.IsPersistent(copy.volumeProfile));
            Assert.AreEqual(0.5f, copy.renderScale);
            Assert.AreEqual(UpscalingFilterSelection.Linear, copy.upscalingFilter, "Hard squares, which no build shows");
            Assert.AreEqual(1024, PictureQuality.ShadowsOf(copy));
            Assert.AreEqual(GlowSize.Quarter, PictureQuality.GlowOf(copy.volumeProfile));

            Quality.YardShadows.Choose(0);
            Quality.Glow.Choose(GlowSize.Off);
            Assert.AreSame(copy, Pipeline, "One copy is enough");
            Assert.AreEqual(0, PictureQuality.ShadowsOf(copy));
            Assert.AreEqual(GlowSize.Off, PictureQuality.GlowOf(copy.volumeProfile));

            Quality.Use(null);
            Assert.AreEqual(asset.renderScale, copy.renderScale);
            Assert.AreEqual(asset.upscalingFilter, copy.upscalingFilter);
            Assert.AreEqual(PictureQuality.ShadowsOf(asset), PictureQuality.ShadowsOf(copy));
            Assert.AreEqual(asset.shadowDistance, copy.shadowDistance);
            Assert.AreEqual(GlowSize.Half, PictureQuality.GlowOf(copy.volumeProfile));

            CollectionAssert.AreEqual(before, Written(asset));
            PictureQuality.Release();
            Assert.AreSame(asset, Pipeline);
            Assert.IsTrue(copy == null, "The copy is gone");
        }

        [Test]
        public void TheProjectSettingsComeBackAlsoAfterAChangeOfPlatform()
        {
            var desktop = Stand("PC");
            Quality.Scale.Choose(0.5f);
            var phone = Stand("Mobile");
            Quality.Scale.Choose(0.6f);
            Assert.AreNotSame(phone, Pipeline);
            Assert.AreEqual(0.6f, Pipeline.renderScale);
            PictureQuality.Release();
            Assert.AreSame(phone, Pipeline);
            Assert.AreSame(desktop, Stand("PC"));
        }

        // Shadows switched on in a build without their shaders would silently stay away.
        [Test]
        public void OnlyWhatTheBuildHoldsCanBeChosen()
        {
            Stand("Mobile");
            Assert.IsFalse(PictureQuality.HasShadows);
            CollectionAssert.AreEqual(new[] { 0 }, Quality.YardShadows.Values);
            Quality.YardShadows.Choose(2048);
            Assert.AreEqual(0, Quality.YardShadows.Value);

            Stand("PC");
            Assert.AreEqual(2048, Quality.YardShadows.Value);
            Assert.Greater(Quality.YardShadows.Values.Length, 1);
        }

        [TestCase("PC", PictureLevel.High, PictureLevel.Ultra)]
        [TestCase("Mobile", PictureLevel.Medium, PictureLevel.High)]
        public void OnlyDesktopsReachUltra(string platform, object own, object highest)
        {
            Stand(platform);
            Assert.AreEqual(own, Quality.Level);
            Quality.Use(PictureLevel.Ultra);
            Assert.AreEqual(highest, Quality.Level);
        }

        [Test]
        public void ADialFollowsItsLevelUntilAStepIsChosen()
        {
            Stand("PC");
            var dial = new Dial<int>("test", "Test", Changes.Live, phone: new(1, 2, 3), desktop: new(4, 5, 6, 7),
                Enumerable.Range(1, 7).ToArray());
            CollectionAssert.AreEqual(new[] { 4, 5, 6, 7 }, AtEachLevel(dial));
            dial.Choose(2);
            CollectionAssert.AreEqual(new[] { 2, 2, 2, 2 }, AtEachLevel(dial));
            Assert.AreEqual("2", dial.Picked);
            dial.Clear();
            Assert.IsNull(dial.Picked);
            Stand("Mobile");
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 3 }, AtEachLevel(dial));
        }

        [Test]
        public void ALevelTakesTheDialsBack()
        {
            Stand("PC");
            Quality.Use(PictureLevel.Low);
            var low = Quality.Scale.Value;
            Quality.Scale.Choose(1.5f);
            Quality.Use(PictureLevel.Low);
            Assert.IsNull(Quality.Scale.Picked);
            Assert.AreEqual(low, Quality.Scale.Value);
        }

        // The menu's lists are made once, and what the device can draw may change after that.
        [Test]
        public void AStepThatIsNotOfferedPicksNothing()
        {
            Stand("PC");
            var largest = Quality.YardShadows.Steps.Last();
            Stand("Mobile");
            Quality.YardShadows.Pick(largest);
            Assert.IsNull(Quality.YardShadows.Picked);
            Assert.AreEqual(0, Quality.YardShadows.Value);
            Stand("PC");
            Quality.YardShadows.Pick(largest);
            Assert.AreEqual(largest, Quality.YardShadows.Picked);
        }

        [Test]
        public void OnlyALineKnowsWhatItsZeroMeans()
        {
            Stand("PC");
            var halvings = new Dial<int>("test", "Test", Changes.Live, phone: 1, desktop: 0, new[] { 1, 0 });
            CollectionAssert.AreEqual(new[] { "1", "0" }, halvings.Steps);
            Assert.AreEqual("Off", Quality.YardShadows.Steps[0]);
        }

        // The pipeline takes a scale this close to 1 for 1.
        [Test]
        public void EveryStepOfTheScaleIsSeen()
        {
            Assert.IsTrue(Quality.Scale.Values.All(scale => scale == 1 || Mathf.Abs(scale - 1) > 0.05f));
        }

        // Around a lamp in the dark. The scenes of the game often have nothing bright enough to glow.
        [TestCase("PC")]
        [TestCase("Mobile")]
        public void EveryStepOfTheGlowIsSeen(string platform)
        {
            const int layer = 31;
            Stand(platform);
            var eye = new GameObject("Eye", typeof(Camera), typeof(UniversalAdditionalCameraData));
            var lamp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var paint = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            // The pipeline draws in the format of its target, and in 8 bits no light is brighter than paper.
            var target = RenderTexture.GetTemporary(256, 256, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            try
            {
                paint.SetVector("_BaseColor", new Vector4(40, 40, 40, 1));
                lamp.GetComponent<Renderer>().sharedMaterial = paint;
                lamp.layer = layer;
                lamp.transform.position = 5 * Vector3.forward;
                var camera = eye.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.cullingMask = 1 << layer;
                camera.targetTexture = target;
                eye.GetComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
                var pictures = Quality.Glow.Values.ToDictionary(glow => glow, glow =>
                {
                    Quality.Glow.Choose(glow);
                    return Greens(camera);
                });
                var dark = pictures[GlowSize.Off];
                Assert.Greater(dark.Max(), 0.9f, "The lamp is brighter than paper, which is 0.8");
                foreach (var glow in new[] { GlowSize.Quarter, GlowSize.Half })
                {
                    var lit = pictures[glow].Zip(dark, (seen, before) => seen - before).Count(more => more > 0.01f);
                    Assert.Greater(lit, 100, $"Glow: {glow}");
                }
                CollectionAssert.AreNotEqual(pictures[GlowSize.Quarter], pictures[GlowSize.Half]);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(eye);
                UnityEngine.Object.DestroyImmediate(lamp);
                UnityEngine.Object.DestroyImmediate(paint);
                RenderTexture.ReleaseTemporary(target);
            }
        }

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
        [TestCase("PC")]
        [TestCase("Mobile")]
        public void EveryDialHasItsRowInTheMenu(string platform)
        {
            Stand(platform);
            CollectionAssert.AreEqual(Quality.Dials.Select(dial => dial.Key).Prepend("quality.level"),
                QualityCheats.Rows().Select(row => row.Id));
            CollectionAssert.AllItemsAreUnique(Quality.Dials.Select(dial => dial.Key));
            Assert.IsTrue(Quality.Dials.All(dial => dial.Steps.Length > 0));
        }
#endif

        // A second place that decides by the device would not follow the levels. What is listed asks for something else: the
        // x of a message, the size of touch controls and the safe area, a picture's format, whether the graphics card can draw
        // the engine flames at all, which way its depth runs, which card bakes the yard, and the level that part pictures
        // are baked at.
        [TestCase(@"QualitySettings", "PartThumbnailBake.cs", "PictureQuality.cs", "Quality.cs")]
        [TestCase(@"isMobilePlatform", "ClayWorkshop.cs", "PopUp.cs", "Quality.cs", "SafeArea.cs", "UiSize.cs")]
        [TestCase(@"SystemInfo", "EngineFlameSystem.cs", "ShipPicture.cs", "YardBake.cs", "YardDock.cs", "YardGpuCard.cs", "YardImporterEditor.cs")]
        [TestCase(@"(renderScale|shadowDistance|mainLightShadowmapResolution|volumeProfile)", "PictureQuality.cs")]
        [TestCase(@"antialiasing", "PartThumbnailBake.cs", "PictureQuality.cs", "ShipPicture.cs")]
        public void NothingElseDecidesAboutQuality(string word, params string[] files)
        {
            CollectionAssert.AreEquivalent(files, Naming("Assets/Source", word));
        }

        [Test]
        public void TheSimulationKnowsNoQuality()
        {
            CollectionAssert.IsEmpty(Naming("Assets/Source/World", "(Quality|PictureQuality|PictureLevel|Dial)"));
        }

        private static string[] Naming(string folder, string word)
        {
            return Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
                .Where(path => Regex.IsMatch(File.ReadAllText(path), $@"\b{word}\b")).Select(Path.GetFileName).ToArray();
        }

        private static int[] AtEachLevel(Dial<int> dial)
        {
            return Enum.GetValues(typeof(PictureLevel)).Cast<PictureLevel>().Select(level =>
            {
                Quality.Use(level);
                return dial.Value;
            }).ToArray();
        }

        private static float[] Greens(Camera camera)
        {
            camera.Render();
            var target = camera.targetTexture;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                return picture.GetPixels().Select(pixel => pixel.g).ToArray();
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(picture);
            }
        }

        private static UniversalRenderPipelineAsset Stand(string platform)
        {
            QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, platform), false);
            return Pipeline;
        }

        private static string[] Written(UniversalRenderPipelineAsset asset)
        {
            return asset.volumeProfile.components.Cast<UnityEngine.Object>().Append(asset).Append(asset.volumeProfile)
                .Select(EditorJsonUtility.ToJson).ToArray();
        }
    }

    // Neither may leave a copy in the project's settings, where saving the project would write it down as nothing.
    public class QualityLeavesNoTraceTests
    {
        [UnityTearDown]
        public IEnumerator Leave()
        {
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
            // First what was chosen, or the next test would begin with it.
            Quality.Use(null);
            PictureQuality.Release();
        }

        [UnityTest]
        public IEnumerator FlightAndLauncherTakeTheCurrentSettingAndFollowChanges(
            [Values("Assets/Scenes/SampleScene.unity", "Assets/Scenes/Launcher.unity")] string path)
        {
            yield return new EnterPlayMode();
            Quality.SmoothEdges.Choose(EdgeSmoothing.Off);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            var camera = Camera.main.GetComponent<UniversalAdditionalCameraData>();
            Assert.IsTrue(camera.renderPostProcessing);
            Assert.AreEqual(AntialiasingMode.None, camera.antialiasing);

            var picture = new GameObject("Picture camera", typeof(Camera), typeof(UniversalAdditionalCameraData));
            picture.SetActive(false);
            Quality.SmoothEdges.Choose(EdgeSmoothing.FXAA);
            Assert.AreEqual(AntialiasingMode.FastApproximateAntialiasing, camera.antialiasing);
            Quality.SmoothEdges.Choose(EdgeSmoothing.SMAA);
            Assert.AreEqual(AntialiasingMode.SubpixelMorphologicalAntiAliasing, camera.antialiasing);
            Assert.AreEqual(AntialiasingMode.None, picture.GetComponent<UniversalAdditionalCameraData>().antialiasing);
        }

        [UnityTest]
        public IEnumerator WhenTheGameEnds()
        {
            yield return new EnterPlayMode();
            Quality.Scale.Choose(0.5f);
            Assert.AreEqual(1, Copies());
            yield return null;
            yield return new ExitPlayMode();
            AssertClean();
        }

        [UnityTest]
        public IEnumerator WhenScriptsChange()
        {
            Quality.Scale.Choose(0.5f);
            Assert.AreEqual(1, Copies());
            EditorUtility.RequestScriptReload();
            yield return new WaitForDomainReload();
            AssertClean();
        }

        private static void AssertClean()
        {
            Assert.IsTrue(EditorUtility.IsPersistent(QualitySettings.renderPipeline), "The project's own pipeline is back");
            Assert.AreEqual(0, Copies());
            Assert.IsFalse(Resources.FindObjectsOfTypeAll<Bloom>().Any(bloom => bloom.name.EndsWith("(Clone)")));
        }

        private static int Copies()
        {
            return Resources.FindObjectsOfTypeAll<UniversalRenderPipelineAsset>().Count(pipeline => !EditorUtility.IsPersistent(pipeline));
        }
    }
}
