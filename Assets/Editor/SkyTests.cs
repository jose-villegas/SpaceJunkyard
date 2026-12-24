using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceJunkyard.Tests
{
    // The light of space in each scene the player sees, before the curve.
    public class SkyTests
    {
        private const int Wide = 2048;
        private const int High = 1024;

        private MeshRenderer _sky;
        // One of 720 lines of the screen, in the units of the sky.
        private float _line;

        [TestCase("Launcher", 10, 14)]
        // Star dust, 0.075 with the sky behind it. The margin is for compression. The next livelier sky, in skies.py, has 0.19.
        [TestCase("SampleScene", 0.03f, 0.09f)]
        [TestCase("Shipyard", 2.5f, 4)]
        public void SpaceIsDarkAndItsStarsAreBright(string scene, float least, float most)
        {
            var light = Light(Sky(scene));
            var strengths = light.Select(pixel => pixel.maxColorComponent).OrderBy(value => value).ToArray();
            Assert.Less(strengths[strengths.Length / 2], 0.03f, "Space without a star");
            Assert.That(strengths[^1], Is.InRange(least, most), "The brightest star");
            Assert.Less(strengths.Count(value => value > 1), 0.002f * strengths.Length, "Only stars are brighter than paper");
        }

        // Zoomed all the way out, a ship is 5.5 of 720 lines across and shines with 0.5, a station with 0.6 and most lit
        // debris with 0.15 or more. Stars stay well under that (above), and each is a pale point without a halo, narrower
        // than the ship. None shines through a panel, the orbit map or a tip either, wherever a layout puts them.
        [Test]
        public void NoStarInFlightLooksLikeSomethingToFlyTo()
        {
            var sky = Sky("SampleScene");
            var light = Light(sky);
            var across = Mathf.CeilToInt(2.75f * _line / sky.transform.lossyScale.x * Wide);
            var up = Mathf.CeilToInt(2.75f * _line / sky.transform.lossyScale.y * High);
            var stars = 0;
            for (var row = up; row < High - up; row++)
            {
                for (var column = across; column < Wide - across; column++)
                {
                    var at = row * Wide + column;
                    var here = light[at].maxColorComponent;
                    if (here < 0.045f || here < light[at - 1].maxColorComponent || here <= light[at + 1].maxColorComponent ||
                        here < light[at - Wide].maxColorComponent || here <= light[at + Wide].maxColorComponent)
                    {
                        continue;
                    }
                    stars++;
                    var star = $"The star of {here} at {column}, {row}";
                    Assert.Greater(Mathf.Min(light[at].r, light[at].g, light[at].b), 0.4f * here, $"{star} is pale");
                    foreach (var beside in new[] { at - across, at + across, at - up * Wide, at + up * Wide })
                    {
                        Assert.Less(light[beside].maxColorComponent, 0.03f + 0.1f * here, $"{star} is a point");
                    }
                }
            }
            Assert.Greater(stars, 50, "Stars");
        }

        // Unity leaves a picture with mip levels raw on the desktop when its sides are not powers of two.
        [TestCase("Launcher")]
        [TestCase("SampleScene")]
        [TestCase("Shipyard")]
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

        private MeshRenderer Sky(string scene)
        {
            var opened = EditorSceneManager.OpenPreviewScene($"Assets/Scenes/{scene}.unity");
            var found = opened.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MeshRenderer>(true))
                .Single(part => part.name == "Deep field");
            var camera = found.GetComponentInParent<Camera>(true);
            var distance = Vector3.Distance(found.transform.position, camera.transform.position);
            _line = 2 * distance * Mathf.Tan(0.5f * camera.fieldOfView * Mathf.Deg2Rad) / 720;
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
