using System;
using System.Collections;
using NUnit.Framework;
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
        public IEnumerator OnlyDesktopsSmoothTheEdgesInTheYard([Values("PC", "Mobile")] string platform)
        {
            yield return new EnterPlayMode();
            var previous = QualitySettings.GetQualityLevel();
            try
            {
                QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, platform));
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return EnterYard();
                Assert.AreEqual(platform == "PC" ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None,
                    _camera.GetComponent<UniversalAdditionalCameraData>().antialiasing);
            }
            finally
            {
                QualitySettings.SetQualityLevel(previous);
            }
        }
    }
}
