using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Tests.Look
{
    // The sky around a flight and the sun in it, as light before the curve, seen by a camera that can look anywhere.
    public class FlightSkyTests
    {
        // A pixel is as large as one of the 720 lines of a phone that looks 60 degrees up and down.
        private const int Pixels = 1248;
        private const int Layer = 31;
        // Zoomed all the way out, a ship is this many lines across.
        private const float Ship = 5.5f;
        // The largest step of the sky from one pixel to the next is 0.0001. With one side of the cube turned over it is 0.0006.
        private const float Seam = 0.0003f;

        private static readonly Vector3[] Sides =
        {
            Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
        };

        private readonly List<Object> _made = new();
        private Camera _camera;
        private Renderer _stars;
        private Renderer _sky;

        // On the screen, for the sun that RaiseSun puts there.
        private static float SunWidth => 150 / Mathf.Sqrt(650 * 650 - 150 * 150) * Pixels;
        private static float SunColumn => (1 + 0.65f) / 2 * Pixels;

        [SetUp]
        public void Open()
        {
            _camera = new GameObject("Eye").AddComponent<Camera>();
            _made.Add(_camera.gameObject);
            _camera.enabled = false;
            _camera.fieldOfView = 90;
            _camera.aspect = 1;
            _camera.farClipPlane = 100000;
            _camera.cullingMask = 1 << Layer;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.magenta;
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/SampleScene.unity");
            try
            {
                var eye = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>(true)).Single();
                foreach (var part in eye.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var copy = Object.Instantiate(part);
                    copy.name = part.name;
                    copy.gameObject.layer = Layer;
                    copy.transform.SetParent(_camera.transform);
                    copy.transform.SetLocalPositionAndRotation(part.transform.localPosition, part.transform.localRotation);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
            var parts = _camera.GetComponentsInChildren<Renderer>();
            Assert.AreEqual(2, parts.Length, "The sky and its stars");
            _stars = parts.Single(part => part.name == "Star dust");
            _sky = parts.Single(part => part != _stars);
        }

        [TearDown]
        public void Close()
        {
            foreach (var item in _made)
            {
                Object.DestroyImmediate(item);
            }
            _made.Clear();
        }

        // Zoomed all the way out, a ship shines with 0.5, a station with 0.6 and most lit debris with 0.15 or more. Stars stay
        // well under that on every side, and each is a pale point without a halo, narrower than the ship. The next livelier
        // sky, in skies.py, has 0.19.
        [Test]
        public void NoStarLooksLikeSomethingToFlyTo([ValueSource(nameof(Sides))] Vector3 side)
        {
            var light = Look(side);
            var strengths = light.Select(pixel => pixel.maxColorComponent).OrderBy(value => value).ToArray();
            Assert.Less(strengths[strengths.Length / 2], 0.03f, "Space without a star");
            Assert.That(strengths[^1], Is.InRange(0.03f, 0.09f), "The brightest star");
            var beyond = Mathf.CeilToInt(Ship / 2);
            var stars = 0;
            for (var row = beyond; row < Pixels - beyond; row++)
            {
                for (var column = beyond; column < Pixels - beyond; column++)
                {
                    var at = row * Pixels + column;
                    var here = light[at].maxColorComponent;
                    if (here < 0.045f || here < light[at - 1].maxColorComponent || here <= light[at + 1].maxColorComponent ||
                        here < light[at - Pixels].maxColorComponent || here <= light[at + Pixels].maxColorComponent)
                    {
                        continue;
                    }
                    stars++;
                    var star = $"The star of {here} at {column}, {row}";
                    Assert.Greater(Mathf.Min(light[at].r, light[at].g, light[at].b), 0.4f * here, $"{star} is pale");
                    foreach (var beside in new[] { at - beyond, at + beyond, at - beyond * Pixels, at + beyond * Pixels })
                    {
                        Assert.Less(light[beside].maxColorComponent, 0.03f + 0.1f * here, $"{star} is a point");
                    }
                }
            }
            Assert.Greater(stars, 30, "Stars");
        }

        // They were placed for the view that a flight opens with, and stay where they were when the sky was one picture.
        [Test]
        public void TheOpeningViewHasItsStars()
        {
            var turn = Quaternion.Euler(60, 0, 0);
            var light = Look(turn * Vector3.forward);
            _stars.enabled = false;
            var empty = Look(turn * Vector3.forward);
            var found = 0;
            foreach (var line in File.ReadLines("Assets/Art/Source~/flight stars.csv").Skip(1))
            {
                var star = line.Split(',');
                var x = float.Parse(star[0], CultureInfo.InvariantCulture);
                var y = float.Parse(star[1], CultureInfo.InvariantCulture);
                if (Mathf.Abs(x) > 0.95f)
                {
                    continue;
                }
                var at = Mathf.FloorToInt((y + 1) / 2 * Pixels) * Pixels + Mathf.FloorToInt((x + 1) / 2 * Pixels);
                // The dimmest has 0.012, and may lie between four pixels.
                Assert.Greater(Apart(light[at], empty[at]), 0.006f, $"The star at {line}");
                found++;
            }
            Assert.Greater(found, 200, "Stars");
        }

        // As many as skies.py writes, each a square of two triangles.
        [Test]
        public void EveryStarIsInTheMesh()
        {
            const int stars = 2235;
            var mesh = _stars.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(4 * stars, mesh.vertexCount);
            Assert.AreEqual(6 * stars, mesh.GetIndexCount(0));
            var corners = mesh.triangles;
            for (var i = 0; i < corners.Length; i++)
            {
                Assert.AreEqual(i / 6, corners[i] / 4, $"Corner {i} belongs to another star");
            }
        }

        // Without its picture the sky would be one even grey, which has no seams either.
        [Test]
        public void TheSkyHasItsColours()
        {
            _stars.enabled = false;
            var (low, high) = (new Vector3(1, 1, 1), Vector3.zero);
            foreach (var side in Sides)
            {
                var light = Look(side);
                for (var at = 0; at < light.Length; at += 97)
                {
                    var colour = new Vector3(light[at].r, light[at].g, light[at].b);
                    (low, high) = (Vector3.Min(low, colour), Vector3.Max(high, colour));
                    Assert.Greater(colour.z, colour.x, $"The sky is blue, but at {side} it is {light[at]}");
                }
            }
            Assert.Greater(high.x, 2 * low.x, "Red");
            Assert.Greater(high.y, 1.5f * low.y, "Green");
            Assert.Greater(high.z, 1.5f * low.z, "Blue");
        }

        // Across the edges and corners of the cube the colours go on.
        [Test]
        public void TheSkyHasNoSeams([Values(-1, 1)] int x, [Values(-1, 1)] int y, [Values(-1, 1)] int z)
        {
            Assert.Less(LargestStep(new Vector3(x, y, z)), Seam);
        }

        [Test]
        public void ASideOfTheSkyTheWrongWayUpIsASeam([NUnit.Framework.Range(0, 5)] int side)
        {
            var sky = (Cubemap)_sky.sharedMaterial.mainTexture;
            Assert.IsNotNull(sky, "The picture of the sky");
            var turned = new Cubemap(sky.width, sky.graphicsFormat, TextureCreationFlags.None);
            _made.Add(turned);
            Graphics.CopyTexture(sky, turned);
            for (var row = 0; row < sky.width; row++)
            {
                Graphics.CopyTexture(sky, side, 0, 0, row, sky.width, 1, turned, side, 0, 0, sky.width - 1 - row);
            }
            var material = new Material(_sky.sharedMaterial) { mainTexture = turned };
            _made.Add(material);
            _sky.sharedMaterial = material;
            // Two opposite corners of that side.
            var (ahead, along) = (Sides[side], Sides[(side + 2) % 6]);
            var across = Vector3.Cross(ahead, along);
            var step = Mathf.Max(LargestStep(ahead + along + across), LargestStep(ahead - along - across));
            Debug.Log($"Side {side} the wrong way up: {step}");
            Assert.Greater(step, Seam);
        }

        // Low views see it for the first time. A ball would be 1.4 times as long as wide here.
        [Test]
        public void TheSunIsRoundAtTheEdgeOfTheView()
        {
            RaiseSun();
            var light = Look(Vector3.forward);
            var (low, high) = (new Vector2Int(Pixels, Pixels), Vector2Int.zero);
            for (var at = 0; at < light.Length; at++)
            {
                if (light[at].maxColorComponent > 1)
                {
                    var place = new Vector2Int(at % Pixels, at / Pixels);
                    (low, high) = (Vector2Int.Min(low, place), Vector2Int.Max(high, place));
                }
            }
            var size = high - low + Vector2Int.one;
            Assert.AreEqual(SunWidth, size.x, 2, "Width");
            Assert.AreEqual(SunWidth, size.y, 2, "Height");
            Assert.AreEqual(SunColumn, (low.x + high.x) / 2f, 2, "It stands where the light comes from");
            Assert.Greater(light[(low.y + high.y) / 2 * Pixels + (low.x + high.x) / 2].r, 3, "Brighter than lit clay");
        }

        [Test]
        public void TheSunHidesTheStarsBehindIt()
        {
            var sun = RaiseSun();
            var with = Look(Vector3.forward);
            _stars.enabled = false;
            var without = Look(Vector3.forward);
            sun.enabled = false;
            var empty = Look(Vector3.forward);
            _stars.enabled = true;
            var starry = Look(Vector3.forward);
            var stars = 0;
            for (var at = 0; at < with.Length; at++)
            {
                // Clear of the soft edge.
                if (Vector2.Distance(new Vector2(at % Pixels, at / Pixels), new Vector2(SunColumn, Pixels / 2f)) < SunWidth / 2 - 3)
                {
                    stars += Apart(starry[at], empty[at]) > 0.01f ? 1 : 0;
                    Assert.AreEqual(0, Apart(with[at], without[at]), $"A star shines through the sun at {at % Pixels}, {at / Pixels}");
                }
            }
            Assert.Greater(stars, 10, "Pixels of stars behind the sun");
        }

        // A ship or a planet hides the sky and the sun, and the sun hides what is behind it.
        [Test]
        public void BodiesAndTheSunHideWhatIsBehindThem()
        {
            RaiseSun();
            var paint = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.green };
            _made.Add(paint);
            var way = new Vector3(0.65f, 0, 1);
            // As places on the screen: before the sky, before the sun and behind the sun.
            var places = new[] { (At: new Vector3(-0.5f, 0, 1), Far: 200f), (At: way + 0.1f * Vector3.up, Far: 200f), (At: way - 0.1f * Vector3.up, Far: 1500f) };
            foreach (var (at, far) in places)
            {
                var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _made.Add(body);
                body.layer = Layer;
                body.GetComponent<Renderer>().sharedMaterial = paint;
                body.transform.position = far * at;
                body.transform.localScale = 0.05f * far * Vector3.one;
            }
            var light = Look(Vector3.forward);
            var seen = places.Select(place => light[
                Mathf.RoundToInt((place.At.y + 1) / 2 * Pixels) * Pixels + Mathf.RoundToInt((place.At.x + 1) / 2 * Pixels)]).ToArray();
            Assert.Less(Apart(Color.green, seen[0]), 0.01f, $"Before the sky: {seen[0]}");
            Assert.Less(Apart(Color.green, seen[1]), 0.01f, $"Before the sun: {seen[1]}");
            Assert.Greater(seen[2].r, 3, $"Behind the sun: {seen[2]}");
        }

        // It fades all the way out, without a ring where it ends.
        [Test]
        public void TheGlowOfTheSunHasNoEdge()
        {
            var glow = Glow(RaiseSun(), Vector3.forward);
            var row = Pixels / 2 * Pixels;
            var last = float.MaxValue;
            for (var from = SunWidth / 2 + 3; from < SunColumn; from++)
            {
                var here = glow[row + Mathf.RoundToInt(SunColumn - from)];
                var radii = from / (SunWidth / 2);
                Assert.LessOrEqual(here, last + 0.0005f, $"At {radii} radii it grows again");
                Assert.IsTrue(last > 1 || last - here < 0.003f, $"At {radii} radii it has a step from {last} to {here}");
                last = here;
            }
            float At(float radii) => glow[row + Mathf.RoundToInt(SunColumn - radii * SunWidth / 2)];
            Assert.That(At(1.05f), Is.InRange(0.08f, 0.16f), "Beside the sun");
            Assert.That(At(1.5f), Is.InRange(0.01f, 0.05f), "Half a radius away");
            Assert.Less(At(2.35f), 0.0005f, "Where it has ended");
        }

        [Test]
        public void WhatHidesTheSunHidesItsGlow()
        {
            var sun = RaiseSun();
            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _made.Add(body);
            body.layer = Layer;
            body.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            _made.Add(body.GetComponent<Renderer>().sharedMaterial);
            // Half as far away, over the disc and half of its glow.
            body.transform.position = 0.5f * sun.transform.position;
            body.transform.localScale = 1.5f * 150 * Vector3.one;
            var glow = Glow(sun, sun.transform.position);
            float At(float radii) => glow[Pixels / 2 * Pixels + Mathf.RoundToInt(Pixels / 2f + radii * SunWidth / 2)];
            Assert.AreEqual(0, At(0), "Over the disc");
            Assert.AreEqual(0, At(1.2f), "Over the glow");
            Assert.Greater(At(1.7f), 0.005f, "At its edge");
        }

        // Culling goes by the ball. With one as large as the sun, the last of the glow would go out all at once.
        [Test]
        public void TheGlowStaysWhileTheSunIsJustOutOfView()
        {
            // As in a flight. Culling takes the box around the ball, along the axes of the world. So the right edge of the view
            // looks along one of them here, and the box of a ball as large as the sun ends 13 units beside it.
            _camera.fieldOfView = 60;
            var sun = RaiseSun();
            sun.transform.position = 650 * (Quaternion.Euler(0, 14.5f, 0) * Vector3.forward);
            var glow = Glow(sun, Quaternion.Euler(0, -30, 0) * Vector3.forward);
            Assert.Less(glow.Max(), 1, "The disc is out of view");
            Assert.Greater(glow[Pixels / 2 * Pixels + Pixels - 1], 0.005f, "Its glow is not");
        }

        // What the sun adds to each pixel.
        private float[] Glow(Renderer sun, Vector3 direction)
        {
            _stars.enabled = false;
            var with = Look(direction);
            sun.enabled = false;
            var without = Look(direction);
            sun.enabled = true;
            return with.Zip(without, Apart).ToArray();
        }

        private Renderer RaiseSun()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Sun.prefab");
            var ball = prefab.GetComponentInChildren<MeshRenderer>();
            var sun = Object.Instantiate(ball);
            _made.Add(sun.gameObject);
            sun.gameObject.layer = Layer;
            sun.transform.SetParent(null);
            sun.transform.localScale = ball.transform.lossyScale;
            sun.transform.position = 650 * new Vector3(0.65f, 0, 1).normalized;
            return sun;
        }

        private float LargestStep(Vector3 direction)
        {
            _stars.enabled = false;
            var light = Look(direction);
            var step = 0f;
            for (var at = Pixels; at < light.Length; at++)
            {
                step = Mathf.Max(step, Apart(light[at], light[at - Pixels]));
                step = at % Pixels > 0 ? Mathf.Max(step, Apart(light[at], light[at - 1])) : step;
            }
            return step;
        }

        private static float Apart(Color one, Color other)
        {
            return Mathf.Max(Mathf.Abs(one.r - other.r), Mathf.Max(Mathf.Abs(one.g - other.g), Mathf.Abs(one.b - other.b)));
        }

        private Color[] Look(Vector3 direction)
        {
            _camera.transform.rotation = Mathf.Abs(direction.normalized.y) > 0.99f
                ? Quaternion.LookRotation(direction, Vector3.forward)
                : Quaternion.LookRotation(direction);
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(Pixels, Pixels,
                GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.D32_SFloat_S8_UInt));
            var picture = new Texture2D(Pixels, Pixels, TextureFormat.RGBAFloat, false, true);
            var active = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(_camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, Pixels, Pixels), 0, 0);
                return picture.GetPixels();
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(picture);
            }
        }
    }
}
