using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceJunkyard.Tests.Look
{
    // The light of space where it is one picture, before the curve. FlightSkyTests has the sky around a flight.
    public class SkyTests
    {
        private const int Wide = 2048;
        private const int High = 1024;

        private MeshRenderer _sky;

        [TestCase(SceneNames.Launcher, 10, 14)]
        [TestCase(SceneNames.Shipyard, 2.5f, 4)]
        public void SpaceIsDarkAndItsStarsAreBright(string scene, float least, float most)
        {
            var light = Light(Sky(scene));
            var strengths = light.Select(pixel => pixel.maxColorComponent).OrderBy(value => value).ToArray();
            Assert.Less(strengths[strengths.Length / 2], 0.03f, "Space without a star");
            Assert.That(strengths[^1], Is.InRange(least, most), "The brightest star");
            Assert.Less(strengths.Count(value => value > 1), 0.002f * strengths.Length, "Only stars are brighter than paper");
        }

        // Unity leaves a picture with mip levels raw on the desktop when its sides are not powers of two.
        [TestCase(SceneNames.Launcher)]
        [TestCase(SceneNames.Shipyard)]
        public void TheSkyIsCompressed(string scene)
        {
            var picture = Sky(scene).sharedMaterial.mainTexture;
            Assert.IsTrue(GraphicsFormatUtility.IsCompressedFormat(picture.graphicsFormat), $"{picture.name} is {picture.graphicsFormat}");
        }

        [TestCase("Habitat")]
        [TestCase("Solar Relay")]
        [TestCase("Fuel Depot")]
        public void StationWindowsAreLamps(string station)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Art/Clay/{station}.asset");
            Assert.AreEqual(3, mesh.uv.Max(data => data.y), 0.01f);
        }

        // Between two dark shades eight bits show a step.
        [TestCase(SceneNames.Launcher)]
        [TestCase(SceneNames.SampleScene)]
        [TestCase(SceneNames.Shipyard)]
        public void TheDarkSkyHasNoSteps(string scene)
        {
            var opened = EditorSceneManager.OpenPreviewScene($"Assets/Scenes/{scene}.unity");
            try
            {
                Assert.IsTrue(opened.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<UniversalAdditionalCameraData>(true))
                    .All(camera => camera.dithering));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(opened);
            }
        }

        private MeshRenderer Sky(string scene)
        {
            var opened = EditorSceneManager.OpenPreviewScene($"Assets/Scenes/{scene}.unity");
            var found = opened.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MeshRenderer>(true))
                .Single(part => part.name == "Deep field");
            _sky = Object.Instantiate(found);
            _sky.transform.SetParent(null);
            EditorSceneManager.ClosePreviewScene(opened);
            Assert.AreEqual("SpaceJunkyard/Sky", _sky.sharedMaterial.shader.name);
            return _sky;
        }

        [TearDown]
        public void TearDown()
        {
            if (_sky != null)
            {
                Object.DestroyImmediate(_sky.gameObject);
            }
        }

        private static Color[] Light(MeshRenderer sky)
        {
            var target = RenderTexture.GetTemporary(Wide, High, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var picture = new Texture2D(Wide, High, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                GL.Clear(true, true, Color.black);
                GL.PushMatrix();
                GL.LoadProjectionMatrix(Matrix4x4.Ortho(-0.5f, 0.5f, -0.5f, 0.5f, -1, 1));
                GL.modelview = Matrix4x4.identity;
                sky.sharedMaterial.SetPass(0);
                Graphics.DrawMeshNow(sky.GetComponent<MeshFilter>().sharedMesh, Matrix4x4.identity);
                GL.PopMatrix();
                picture.ReadPixels(new Rect(0, 0, Wide, High), 0, 0);
                return picture.GetPixels();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(picture);
            }
        }
    }
}
