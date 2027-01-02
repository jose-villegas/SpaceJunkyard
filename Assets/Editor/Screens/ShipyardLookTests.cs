using System;
using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        // Phones once drew the yard past the curve, and white clay burnt out.
        [UnityTest]
        public IEnumerator TheYardOnPhonesDrawsPaperBelowWhite()
        {
            yield return new EnterPlayMode();
            var previous = QualitySettings.GetQualityLevel();
            var target = RenderTexture.GetTemporary(64, 64, 24);
            var picture = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            try
            {
                QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, "Mobile"));
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return EnterYard();
                Assert.IsTrue(_camera.GetComponent<UniversalAdditionalCameraData>().renderPostProcessing);

                // Nothing but light of 1, as white paper in full light.
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = Color.white;
                _camera.cullingMask = 0;
                _camera.targetTexture = target;
                _camera.Render();
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(32, 32, 1, 1), 0, 0);
                Assert.AreEqual(229, ((Color32)picture.GetPixel(0, 0)).g, 2);
            }
            finally
            {
                RenderTexture.active = null;
                if (_camera != null)
                {
                    _camera.targetTexture = null;
                }
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(picture);
                QualitySettings.SetQualityLevel(previous);
            }
        }

        [UnityTest]
        public IEnumerator TheYardSmoothsEdgesLive([Values("PC", "Mobile")] string platform)
        {
            yield return new EnterPlayMode();
            var previous = QualitySettings.GetQualityLevel();
            try
            {
                QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, platform), false);
                Quality.Use(null);
                var expected = platform == "PC" ? EdgeSmoothing.SMAA : EdgeSmoothing.FXAA;
                Assert.AreEqual(expected, Quality.SmoothEdges.Value,
                    $"Default for {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
                yield return OpenYard();
                var camera = _camera.GetComponent<UniversalAdditionalCameraData>();
                Assert.AreEqual(platform == "PC" ? AntialiasingMode.SubpixelMorphologicalAntiAliasing :
                    AntialiasingMode.FastApproximateAntialiasing, camera.antialiasing);
                Quality.SmoothEdges.Choose(EdgeSmoothing.Off);
                Assert.AreEqual(AntialiasingMode.None, camera.antialiasing);
                Quality.SmoothEdges.Choose(EdgeSmoothing.FXAA);
                Assert.AreEqual(AntialiasingMode.FastApproximateAntialiasing, camera.antialiasing);
            }
            finally
            {
                QualitySettings.SetQualityLevel(previous);
                Quality.Use(null);
                PictureQuality.Release();
            }
        }
    }
}
