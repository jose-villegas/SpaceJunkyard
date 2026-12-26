using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SpaceJunkyard.Tests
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
            Assert.AreEqual(PictureQuality.ShadowsOf(asset), Quality.Shadows.Value);
            Assert.AreEqual(PictureQuality.GlowOf(asset.volumeProfile), Quality.Glow.Value);
            Assert.AreEqual(platform == "PC", Quality.YardEdges.Value);
            Assert.AreSame(asset, Pipeline, "Nothing is touched");
            Assert.IsTrue(asset.volumeProfile.TryGet(out Bloom bloom));
            Assert.AreEqual(bloom.maxIterations.value, PictureQuality.GlowSteps(Quality.Glow.Value));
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
            Quality.Shadows.Choose(1024);
            Quality.Glow.Choose(GlowSize.Quarter);
            var copy = Pipeline;
            Assert.AreNotSame(asset, copy);
            Assert.IsFalse(EditorUtility.IsPersistent(copy) || EditorUtility.IsPersistent(copy.volumeProfile));
            Assert.AreEqual(0.5f, copy.renderScale);
            Assert.AreEqual(1024, PictureQuality.ShadowsOf(copy));
            Assert.AreEqual(GlowSize.Quarter, PictureQuality.GlowOf(copy.volumeProfile));

            Quality.Shadows.Choose(0);
            Quality.Glow.Choose(GlowSize.Off);
            Assert.AreSame(copy, Pipeline, "One copy is enough");
            Assert.AreEqual(0, PictureQuality.ShadowsOf(copy));
            Assert.AreEqual(GlowSize.Off, PictureQuality.GlowOf(copy.volumeProfile));

            Quality.Use(null);
            Assert.AreEqual(asset.renderScale, copy.renderScale);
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
            CollectionAssert.AreEqual(new[] { 0 }, Quality.Shadows.Values);
            Quality.Shadows.Choose(2048);
            Assert.AreEqual(0, Quality.Shadows.Value);

            Stand("PC");
            Assert.AreEqual(2048, Quality.Shadows.Value);
            Assert.Greater(Quality.Shadows.Values.Length, 1);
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
            Assert.AreEqual(1, dial.Picked);
            dial.Clear();
            Assert.AreEqual(-1, dial.Picked);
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
            Assert.AreEqual(-1, Quality.Scale.Picked);
            Assert.AreEqual(low, Quality.Scale.Value);
        }

        // The pipeline takes a scale this close to 1 for 1.
        [Test]
        public void EveryStepOfTheScaleIsSeen()
        {
            Assert.IsTrue(Quality.Scale.Values.All(scale => scale == 1 || Mathf.Abs(scale - 1) > 0.05f));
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
        // size of touch controls and the safe area, a picture's format, and the level that part pictures are baked at.
        [TestCase(@"QualitySettings", "PartThumbnailBake.cs", "PictureQuality.cs", "Quality.cs")]
        [TestCase(@"isMobilePlatform", "ClayWorkshop.cs", "Quality.cs", "SafeArea.cs", "UiSize.cs")]
        [TestCase(@"SystemInfo", "ShipPicture.cs")]
        [TestCase(@"(renderScale|shadowDistance|mainLightShadowmapResolution|volumeProfile)", "PictureQuality.cs")]
        [TestCase(@"antialiasing", "ClayWorkshop.cs", "PartThumbnailBake.cs", "ShipPicture.cs", "Shipyard.cs")]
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
}
