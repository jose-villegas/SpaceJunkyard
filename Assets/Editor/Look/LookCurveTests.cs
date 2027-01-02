using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceJunkyard.Tests.Look
{
    // Reads the table the pipeline looks colours up in, as each quality level's renderer would fill it.
    public class LookCurveTests
    {
        private const int Size = 32;

        [TestCase("PC")]
        [TestCase("Mobile")]
        public void PaperKeepsRoomForLightsAboveIt(string quality)
        {
            var table = Table(quality);
            // The curve says 231. Between the steps of the table it is a little less.
            Assert.AreEqual(229, Shown(Look(table, Color.white)).r, 1, "White paper in full light");
            var before = -1f;
            foreach (var light in new[] { 0, 0.02f, 0.05f, 0.14f, 0.3f, 0.6f, 1, 1.6f, 3, 6, 12, 22, 32 })
            {
                var seen = Look(table, new Color(light, light, light)).r;
                Assert.Greater(seen, before, $"Light of {light} is brighter than less light");
                Assert.Less(seen, 1, $"Light of {light} is not cut off");
                before = seen;
            }
        }

        [Test]
        public void OnlyRealLightsRunToWhite()
        {
            var table = Table("PC");
            var warning = Look(table, new Color(1.6f, 0.08f, 0.05f));
            Assert.Less(warning.g, 0.3f * warning.r, "A red warning stays red");
            var clay = Look(table, new Color(3, 1.2f, 0.4f));
            Assert.Less(clay.b, 0.6f * clay.r, "Lit orange clay stays orange");
            var flare = Shown(Look(table, new Color(32, 16, 5)));
            Assert.Greater(Mathf.Min(flare.g, flare.b), 235, "A great light is nearly white");
        }

        // As the user chose it: nearly white in the middle, golden at the edge.
        [TestCase("PC", "_BaseColor", 246, 214)]
        [TestCase("PC", "_EdgeColor", 224, 140)]
        [TestCase("Mobile", "_BaseColor", 246, 214)]
        [TestCase("Mobile", "_EdgeColor", 224, 140)]
        public void TheSunIsWarm(string quality, string part, int green, int blue)
        {
            var sun = Shown(Look(Table(quality), AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Clay/Sun.mat").GetColor(part)));
            Assert.Greater(sun.r, 248);
            Assert.AreEqual(green, sun.g, 4);
            Assert.AreEqual(blue, sun.b, 6);
        }

        [TestCase("PC")]
        [TestCase("Mobile")]
        public void ThePictureGoesThroughTheTable(string quality)
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>($"Assets/Settings/{quality}_RPAsset.asset");
            Assert.IsTrue(pipeline.supportsHDR);
            Assert.AreEqual(ColorGradingMode.HighDynamicRange, pipeline.colorGradingMode,
                "The pipeline would cut the light off and use its own curve");
        }

        [Test]
        public void EverySceneOfTheGameLeavesTheLookToTheQualityLevel()
        {
            var scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled && scene.path.StartsWith("Assets/Scenes/", System.StringComparison.Ordinal))
                .Select(scene => scene.path).ToArray();
            Assert.IsNotEmpty(scenes, "No game scenes in the build.");
            foreach (var path in scenes)
            {
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    var roots = scene.GetRootGameObjects();
                    var cameras = roots.SelectMany(root => root.GetComponentsInChildren<UniversalAdditionalCameraData>(true)).ToArray();
                    Assert.IsNotEmpty(cameras, path);
                    Assert.IsTrue(cameras.All(camera => camera.renderPostProcessing), $"{path}: a camera skips the curve");
                    Assert.IsEmpty(roots.SelectMany(root => root.GetComponentsInChildren<Volume>(true)), path);
                }
                finally
                {
                    EditorSceneManager.ClosePreviewScene(scene);
                }
            }
        }

        [TestCase("PC")]
        [TestCase("Mobile")]
        public void OnlyRealLightsGlow(string quality)
        {
            Assert.IsTrue(Profile(quality).TryGet(out Bloom bloom));
            Assert.IsTrue(bloom.IsActive() && bloom.threshold.overrideState);
            // The pipeline takes the setting as gamma, not as light.
            Assert.AreEqual(5, Mathf.GammaToLinearSpace(bloom.threshold.value), 0.05f, "Lit clay reaches 3, big stars 12");
        }

        [Test]
        public void PhonesGlowLikeTheDesktop()
        {
            var (desktop, phone) = (Profile("PC"), Profile("Mobile"));
            Assert.IsTrue(desktop.TryGet(out Bloom bloom) & phone.TryGet(out Bloom small));
            Assert.AreEqual(bloom.threshold.value, small.threshold.value);
            Assert.AreEqual(bloom.intensity.value, small.intensity.value);
            Assert.AreEqual(bloom.scatter.value, small.scatter.value);
            Assert.AreEqual(bloom.tint.value, small.tint.value);
            Assert.IsTrue(desktop.TryGet(out Vignette corners) & phone.TryGet(out Vignette same));
            Assert.AreEqual(corners.intensity.value, same.intensity.value);
            Assert.AreEqual(corners.smoothness.value, same.smoothness.value);
        }

        [Test]
        public void HdrScreensStayOffUntilTheTableKnowsThem()
        {
            Assert.IsFalse(PlayerSettings.allowHDRDisplaySupport, "The table gives 0 to 1, an HDR screen wants nits");
        }

        // Dithering takes the picture to sRGB and back. The pipeline's fast way there makes 1 of a dark 5, and 5 of a 10.
        [TestCase("PC", AntialiasingMode.None)]
        [TestCase("Mobile", AntialiasingMode.None)]
        [TestCase("Mobile", AntialiasingMode.FastApproximateAntialiasing)]
        public void DitheringKeepsTheDarks(string quality, AntialiasingMode antialiasing)
        {
            var level = QualitySettings.GetQualityLevel();
            var eye = new GameObject("Eye", typeof(Camera), typeof(UniversalAdditionalCameraData));
            var target = RenderTexture.GetTemporary(64, 64, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                QualitySettings.SetQualityLevel(System.Array.IndexOf(QualitySettings.names, quality), false);
                if (antialiasing == AntialiasingMode.FastApproximateAntialiasing)
                {
                    var pipeline = (UniversalRenderPipelineAsset)QualitySettings.renderPipeline;
                    Assert.AreEqual(0.8f, pipeline.renderScale);
                    Assert.AreEqual(UpscalingFilterSelection.Linear, pipeline.upscalingFilter);
                }
                var camera = eye.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.cullingMask = 0;
                camera.targetTexture = target;
                var data = eye.GetComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = true;
                data.antialiasing = antialiasing;
                foreach (var shade in new[] { 10, 20, 40 })
                {
                    camera.backgroundColor = new Color32((byte)shade, (byte)shade, (byte)shade, 255);
                    var plain = Greens(camera, data, false);
                    var dithered = Greens(camera, data, true);
                    Assert.Greater(plain.Average(), 2, $"A shade of {shade} is seen");
                    CollectionAssert.AreNotEqual(plain, dithered, "The camera dithers");
                    Assert.AreEqual(plain.Average(), dithered.Average(), 0.6, $"A shade of {shade}");
                }
            }
            finally
            {
                QualitySettings.SetQualityLevel(level, false);
                Object.DestroyImmediate(eye);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        // Of 255, as a screen would get them.
        private static int[] Greens(Camera camera, UniversalAdditionalCameraData data, bool dithering)
        {
            data.dithering = dithering;
            camera.Render();
            var target = camera.targetTexture;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                return picture.GetPixels32().Select(pixel => (int)pixel.g).ToArray();
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(picture);
            }
        }

        private static VolumeProfile Profile(string quality)
        {
            return AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>($"Assets/Settings/{quality}_RPAsset.asset").volumeProfile;
        }

        private static Color[] Table(string quality)
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>($"Assets/Settings/{quality}_Renderer.asset");
            var shader = renderer.postProcessData.shaders.lutBuilderHdrPS;
            Assert.AreEqual("Hidden/SpaceJunkyard/Look Table", shader.name, quality);
            var material = new Material(shader);
            var target = RenderTexture.GetTemporary(Size * Size, Size, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var picture = new Texture2D(Size * Size, Size, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            try
            {
                material.SetVector("_Lut_Params", new Vector4(Size, 0.5f / (Size * Size), 0.5f / Size, Size / (Size - 1f)));
                using (var commands = new CommandBuffer())
                {
                    commands.SetRenderTarget(target);
                    Blitter.BlitTexture(commands, Vector2.one, material, 0);
                    Graphics.ExecuteCommandBuffer(commands);
                }
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, Size * Size, Size), 0, 0);
                return picture.GetPixels();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(picture);
                Object.DestroyImmediate(material);
            }
        }

        // Between the eight nearest entries, as the last pass of the pipeline reads it.
        private static Color Look(Color[] table, Color light)
        {
            var at = (Size - 1) * new Vector3(Place(light.r), Place(light.g), Place(light.b));
            var low = Vector3Int.Min(Vector3Int.FloorToInt(at), (Size - 2) * Vector3Int.one);
            var part = at - low;
            var seen = Color.clear;
            for (var corner = 0; corner < 8; corner++)
            {
                var step = new Vector3Int(corner & 1, (corner >> 1) & 1, corner >> 2);
                var weight = 1f;
                for (var axis = 0; axis < 3; axis++)
                {
                    weight *= step[axis] == 1 ? part[axis] : 1 - part[axis];
                }
                var entry = low + step;
                seen += weight * table[entry.y * Size * Size + entry.z * Size + entry.x];
            }
            return seen;
        }

        // Alexa LogC, in which the pipeline spaces the entries.
        private static float Place(float light)
        {
            return Mathf.Clamp01(0.244161f * Mathf.Log10(5.555556f * light + 0.047996f) + 0.386036f);
        }

        private static Color32 Shown(Color seen)
        {
            return new Color(seen.r, seen.g, seen.b).gamma;
        }
    }
}
