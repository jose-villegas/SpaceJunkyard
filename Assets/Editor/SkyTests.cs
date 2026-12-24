using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SpaceJunkyard.Tests
{
    // The light of space in each scene the player sees, before the curve.
    public class SkyTests
    {
        [TestCase("Launcher", 10, 14)]
        [TestCase("SampleScene", 10, 14)]
        [TestCase("Shipyard", 2.5f, 3.5f)]
        public void SpaceIsDarkAndItsStarsAreBright(string scene, float least, float most)
        {
            var light = Light(Sky(scene));
            var strengths = light.Select(pixel => pixel.maxColorComponent).OrderBy(value => value).ToArray();
            Assert.Less(strengths[strengths.Length / 2], 0.03f, "Space without a star");
            Assert.That(strengths[^1], Is.InRange(least, most), "The brightest star");
            Assert.Less(strengths.Count(value => value > 1), 0.002f * strengths.Length, "Only stars are brighter than paper");
        }

        [Test]
        public void StarsAreRoundInFlight()
        {
            var sky = Sky("SampleScene");
            var picture = sky.sharedMaterial.mainTexture;
            var part = sky.sharedMaterial.mainTextureScale;
            var across = sky.transform.lossyScale.x / (picture.width * part.x);
            var up = sky.transform.lossyScale.y / (picture.height * part.y);
            Assert.AreEqual(1, across / up, 0.03f);
        }

        // Shares of the height of the screen, from its edges, that the panels of the flight take up.
        [TestCase(16f / 9)]
        [TestCase(16f / 10)]
        [TestCase(20f / 9)]
        public void NoBrightStarShinesThroughAPanelInFlight(float shape)
        {
            var sky = Sky("SampleScene");
            var light = Light(sky);
            // The sky hangs at a distance of 130 and the camera sees 60 degrees of it.
            var high = 2 * 130 * Mathf.Tan(30 * Mathf.Deg2Rad);
            var (left, bottom) = (-0.5f * shape * high, -0.5f * high);
            var panels = new[]
            {
                new Rect(left, bottom, 0.5f * high, 0.545f * high),
                new Rect(left, bottom + 0.87f * high, 0.19f * high, 0.13f * high),
                new Rect(-left - 0.55f * high, bottom, 0.55f * high, 0.13f * high)
            };
            for (var at = 0; at < light.Length; at++)
            {
                var place = new Vector2(((at % 2048 + 0.5f) / 2048 - 0.5f) * sky.transform.lossyScale.x,
                    ((at / 2048 + 0.5f) / 1280 - 0.5f) * sky.transform.lossyScale.y);
                if (light[at].maxColorComponent > 0.5f && panels.Any(panel => panel.Contains(place)))
                {
                    Assert.Fail($"A star of {light[at].maxColorComponent} at {place}");
                }
            }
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
        [TestCase("Launcher")]
        [TestCase("SampleScene")]
        [TestCase("Shipyard")]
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

        private MeshRenderer _sky;

        private MeshRenderer Sky(string scene)
        {
            var opened = EditorSceneManager.OpenPreviewScene($"Assets/Scenes/{scene}.unity");
            var found = opened.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MeshRenderer>(true))
                .Single(part => part.name == "Deep field");
            _sky = Object.Instantiate(found);
            _sky.transform.SetParent(null);
            _sky.transform.localScale = found.transform.lossyScale;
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
            var target = RenderTexture.GetTemporary(2048, 1280, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var picture = new Texture2D(2048, 1280, TextureFormat.RGBAFloat, false, true);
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
                picture.ReadPixels(new Rect(0, 0, 2048, 1280), 0, 0);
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
