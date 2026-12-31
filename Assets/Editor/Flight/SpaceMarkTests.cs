using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.World.Garbage;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests.Flight
{
    public class SpaceMarkTests
    {
        [TestCase("Mobile")]
        [TestCase("PC")]
        public void WhatASolidHidesOfAMarkIsADarkFill(string quality)
        {
            using var stage = new Stage(quality);
            var mark = stage.Add(PrimitiveType.Quad, new Vector3(0, 0, 10), 20 * Vector3.one, Art("Look/SpaceMark"));
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_Full", Texture2D.whiteTexture);
            properties.SetTexture("_Covered", Texture2D.whiteTexture);
            properties.SetColor("_CoveredTint", OrbitMarks.CoveredTint);
            mark.SetPropertyBlock(properties);
            var black = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.black };
            try
            {
                var solid = stage.Add(PrimitiveType.Cube, new Vector3(-10, 0, 5), new Vector3(20, 20, 1), black);
                var (left, right) = stage.Sides();
                Assert.AreEqual(243, right, 6, "The look does not bend its colour");
                Assert.That(left, Is.InRange(30, 80), "Seen on black");
                black.color = Color.white;
                Assert.That(stage.Sides().Left, Is.InRange(left + 5, 140), "Dark on white, with a little of it");

                solid.transform.position = new Vector3(-10, 0, 20);
                (left, right) = stage.Sides();
                Assert.AreEqual(right, left, 2, "Nothing in front");
            }
            finally
            {
                Object.DestroyImmediate(black);
            }
        }

        [TestCase("Mobile")]
        [TestCase("PC")]
        public void TheFarSideOfAnOrbitIsADarkFillOverAPlanetAndHiddenByAShip(string quality)
        {
            using var stage = new Stage(quality);
            var line = stage.Line(Quaternion.identity);
            var planet = stage.Add(PrimitiveType.Cube, new Vector3(-10, 0, 10), new Vector3(20, 20, 1), Art("Clay/Planetoid"));
            var ship = stage.Add(PrimitiveType.Cube, new Vector3(-10, 0, 5), new Vector3(20, 20, 1), Art("Clay/Dough"));
            ship.enabled = false;
            var (left, right) = stage.Sides();
            Assert.Greater(right, 220, "In the open");
            Assert.Less(left, 100, "Dark over the planet");
            Set(line, "_Strength", 0.3f);
            var weak = stage.Sides().Left;
            Set(line, "_Strength", 1);
            line.enabled = false;
            var bare = stage.Sides().Left;
            Assert.Greater(Mathf.Abs(left - bare), 5, "But there");
            Assert.Less(Mathf.Abs(weak - bare), Mathf.Abs(left - bare), "A faint orbit stays fainter");

            // In front of the planet, and alone.
            ship.enabled = true;
            foreach (var alone in new[] { false, true })
            {
                planet.enabled = !alone;
                line.enabled = true;
                left = stage.Sides().Left;
                line.enabled = false;
                Assert.AreEqual(stage.Sides().Left, left, 1, "Behind a ship there is no line");
            }
        }

        // Whatever shader it has: without the mark that Docs/Clay asks for, the lines behind it would be gone.
        [Test]
        public void TheEarthOfTheGameLetsTheFarSideOfAnOrbitThrough()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/WorldSubScene.unity");
            try
            {
                using var selection = new SerializedObject(Array.Find(scene.GetRootGameObjects(),
                    root => root.GetComponent<ShipSelectionAuthoring>()).GetComponent<ShipSelectionAuthoring>());
                var body = (GameObject)selection.FindProperty("_body").objectReferenceValue;
                var paints = body.GetComponentsInChildren<MeshRenderer>().SelectMany(solid => solid.sharedMaterials).Distinct().ToArray();
                Assert.IsNotEmpty(paints);
                using var stage = new Stage("Mobile");
                var line = stage.Line(Quaternion.identity);
                var planet = stage.Add(PrimitiveType.Sphere, new Vector3(0, 0, 10), 8 * Vector3.one, paints[0]);
                var ship = stage.Add(PrimitiveType.Cube, new Vector3(1, 0, 5), Vector3.one, Art("Clay/Dough"));
                foreach (var paint in paints)
                {
                    planet.sharedMaterial = paint;
                    line.enabled = true;
                    var seen = stage.Shot();
                    line.enabled = false;
                    var bare = stage.Shot();
                    var covered = Stage.At(seen, -12, 0);
                    var open = Stage.At(seen, 28, 0);
                    try
                    {
                        Assert.Greater(Difference(covered, Stage.At(bare, -12, 0)), 10, $"Dark fill over {paint.name}");
                        Assert.Greater(open.r, 220, "The same line goes on in the open");
                        Assert.Less(covered.r, open.r, "The far side is darker");
                        Assert.LessOrEqual(Difference(Stage.At(seen, 11, 0), Stage.At(bare, 11, 0)), 3, "The ship hides the line");
                    }
                    catch (AssertionException)
                    {
                        // Red now and then in the first run after a shader import. Only the pictures can say why.
                        Stage.Save(seen, "orbit-line");
                        Stage.Save(bare, "orbit-bare");
                        throw;
                    }
                }

                int Difference(Color32 one, Color32 other)
                {
                    return Mathf.Abs(one.r - other.r) + Mathf.Abs(one.g - other.g) + Mathf.Abs(one.b - other.b);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        // A line that runs away from the camera through the ring: over its far side, through its opening, under its near side. Raised in
        // the low view, the near side lies below the line in space, and still has to cover it.
        [TestCase(90)]
        [TestCase(40)]
        [TestCase(15)]
        [TestCase(5)]
        [TestCase(1)]
        public void AnOrbitRunsThroughTheRing(float height)
        {
            // As narrow as the ring is seen in flight, so that both of its sides are as good as equally far.
            using var stage = new Stage("Mobile", 6);
            var angle = height * Mathf.Deg2Rad;
            var up = new Vector3(0, Mathf.Cos(angle), -Mathf.Sin(angle));
            // 1.5 pixels of the picture for each point.
            var place = new Vector3(0, 0, 400);
            const float point = 0.9826f;
            var ring = new[] { false, true }.Select(near => stage.Roll(near, place, up, point)).ToArray();
            var line = stage.Line(Quaternion.LookRotation(up, Vector3.right));
            // Long towards the camera, so that it passes under the near side in the lowest view too.
            var (nearEnd, farEnd) = (150, 29);
            line.transform.position = place + (farEnd - nearEnd) / 2f * new Vector3(0, Mathf.Sin(angle), Mathf.Cos(angle));
            line.transform.localScale = new Vector3(nearEnd + farEnd, 2.8f * point, 1);
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_Tint", Color.blue);
            line.SetPropertyBlock(properties);
            try
            {
                var open = Mathf.Max(MeetingRing.Least, Mathf.Sin(angle)) * MeetingRing.Radius * 1.5f;
                foreach (var order in new[] { 1, 4, MeetingRing.NearOrder + 1 })
                {
                    line.sortingOrder = order;
                    var seen = stage.Shot();
                    if (order > MeetingRing.NearOrder)
                    {
                        Assert.IsTrue(Blue(0, -open), $"Drawn last it would be seen there, {Pixel(0, -open)}");
                        continue;
                    }
                    Assert.IsTrue(Clay(0, -open), $"The near side covers it, order {order}, {Pixel(0, -open)}");
                    Assert.IsTrue(Blue(0, 0), $"Through the opening, {Pixel(0, 0)}");
                    Assert.IsTrue(Clay(-MeetingRing.Radius * 1.5f, 0) && Clay(MeetingRing.Radius * 1.5f, 0), "As wide as ever");
                    // In a very low view the line ends below the raised far side.
                    Assert.IsTrue(height > 10 ? Blue(0, open) : Clay(0, open), $"The far side lies behind it, {Pixel(0, open)}");
                    Assert.IsFalse(Clay(6, 0) || Clay(-6, 0), "Open");

                    bool Clay(float right, float above) => Pixel(right, above).r > 150;
                    bool Blue(float right, float above) => Pixel(right, above) is var seenThere && seenThere.b > seenThere.r + 60;
                    Color32 Pixel(float right, float above) => Stage.At(seen, Mathf.FloorToInt(right), Mathf.FloorToInt(above));
                }
            }
            finally
            {
                foreach (var part in ring)
                {
                    Object.DestroyImmediate(part);
                }
            }
        }

        // The planet covers the left half of what is behind it. In a low view the orbit runs on in front of the planet where the ring is
        // behind it, or behind the planet where the ring is in front.
        [TestCase(true)]
        [TestCase(false)]
        public void AtTheEdgeOfAPlanetNoDarkFillCoversWhatIsInTheOpen(bool behind)
        {
            using var stage = new Stage("Mobile");
            var angle = 15 * Mathf.Deg2Rad;
            var up = new Vector3(0, Mathf.Cos(angle), -Mathf.Sin(angle));
            var ring = new[] { false, true }.Select(near => stage.Roll(near, new Vector3(0, 0, 400), up, 11)).ToArray();
            // Units for a pixel in the middle of the picture, for each unit of distance.
            var pixel = 2 * Mathf.Tan(30 * Mathf.Deg2Rad) / 64;
            var (far, away) = behind ? (200, 100) : (600, 800);
            stage.Add(PrimitiveType.Cube, new Vector3(-32 * pixel * far, 0, far), new Vector3(64 * pixel * far, 80 * pixel * far, 1), Art("Clay/Planetoid"));
            var above = Mathf.RoundToInt(Mathf.Sin(angle) * MeetingRing.Radius * 1.5f * 0.93f);
            var line = stage.Line(Quaternion.identity);
            line.transform.position = new Vector3(0, (behind ? -above : above) * pixel * away, away);
            line.transform.localScale = new Vector3(80 * pixel * away, 7 * pixel * away, 1);
            line.sortingOrder = 2;
            var properties = new MaterialPropertyBlock();
            line.GetPropertyBlock(properties);
            properties.SetColor("_Tint", Color.blue);
            line.SetPropertyBlock(properties);
            try
            {
                var seen = stage.Shot();
                var (covered, open) = (Stage.At(seen, -8, above), Stage.At(seen, 8, above));
                if (behind)
                {
                    var orbit = Stage.At(seen, -8, -above);
                    Assert.Greater(orbit.b, orbit.r + 60, $"The orbit before the planet stays whole, {orbit}");
                    Assert.Greater(open.r, 150, "Beside the planet the ring is clay");
                    Assert.Less(covered.r, 140, "Behind it a dark fill");
                    var planet = Stage.At(seen, -8, 20);
                    Assert.Greater(Mathf.Abs(covered.r - planet.r) + Mathf.Abs(covered.g - planet.g) + Mathf.Abs(covered.b - planet.b), 5, "But there");
                }
                else
                {
                    Assert.Greater(covered.r, 150, $"The ring before the planet stays whole, {covered}");
                }
            }
            finally
            {
                foreach (var part in ring)
                {
                    Object.DestroyImmediate(part);
                }
            }
        }

        // Whole, and open around a ship. Only what lies behind the solid at the upper left is dark.
        [Test]
        public void TheCornersOfTheTargetAreCoveredOnlyWhereSomethingIsInFront([Values("Mobile", "PC")] string quality, [Values(0, 0.25f)] float apart)
        {
            using var stage = new Stage(quality);
            // Half as wide as the picture.
            var pixel = 2 * Mathf.Tan(30 * Mathf.Deg2Rad) * 10 / 64;
            var mark = stage.Add(PrimitiveType.Quad, new Vector3(0, 0, 10), 32 * pixel * Vector3.one, Art("Look/SpaceMark"));
            var shape = TargetCorners.Shape();
            mark.GetComponent<MeshFilter>().sharedMesh = shape;
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_Full", Texture2D.whiteTexture);
            properties.SetTexture("_Covered", Texture2D.whiteTexture);
            properties.SetColor("_CoveredTint", OrbitMarks.CoveredTint);
            properties.SetFloat("_Apart", apart);
            mark.SetPropertyBlock(properties);
            var black = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.black };
            try
            {
                stage.Add(PrimitiveType.Quad, new Vector3(-16 * pixel, 16 * pixel, 5) / 2 + Vector3.forward * 2.5f, 16 * pixel * Vector3.one, black);
                var seen = stage.Shot();
                Assert.Greater(Stage.At(seen, 14, 14).r, 200);
                Assert.Greater(Stage.At(seen, 14, -14).r, 200);
                Assert.Greater(Stage.At(seen, -14, -14).r, 200);
                Assert.That(Stage.At(seen, -14, 14).r, Is.InRange(30, 80), "Behind the solid");
                Assert.AreEqual(apart == 0, Stage.At(seen, 4, -4).r > 200, "Open in the middle");
                Assert.AreEqual(apart > 0, Stage.At(seen, 20, -20).r > 200, "As far out");
            }
            finally
            {
                Object.DestroyImmediate(black);
                Object.DestroyImmediate(shape);
            }
        }

        [Test]
        public void TheTargetLiesBehindItsCornersAndAShipThatFliesInDoesNot()
        {
            const float middle = 40;
            const float ship = 1.5f;
            foreach (var reach in new[] { 3.84f, 7 })
            {
                for (var before = -20f; before < 20; before += 0.1f)
                {
                    var hull = middle - before + ship;
                    Assert.AreEqual(middle - reach, TargetCorners.Depth(middle, reach, hull, 0), "At the front of the target, wherever the ship is");
                    var depth = TargetCorners.Depth(middle, reach, hull, 1);
                    Assert.That(depth, Is.InRange(middle - reach, middle));
                    Assert.GreaterOrEqual(depth, Mathf.Min(middle, hull) - 1e-4f, "The ship is in front");
                }
            }
        }

        [Test]
        public void TheRingLiesFlatAndNeverClosesInTheView()
        {
            // As on the page it was chosen from.
            Assert.AreEqual(33.4f, 2 * MeetingRing.Edge, 0.001f);
            foreach (var place in new[] { new Vector3(0, 0, 20), new Vector3(12, -3, 20), new Vector3(-12, 5, 20) })
            {
                for (var height = -90; height <= 90; height++)
                {
                    var angle = height * Mathf.Deg2Rad;
                    var up = new Vector3(0, Mathf.Cos(angle), -Mathf.Sin(angle));
                    var turn = MeetingRing.Turn(place, up);
                    var open = Vector3.Dot(turn * Vector3.up, -place.normalized);
                    var flat = Mathf.Abs(Vector3.Dot(up, place.normalized));
                    Assert.AreEqual(Mathf.Max(MeetingRing.Least, flat), open, 1e-3f, $"{place} at {height}");
                    if (flat > MeetingRing.Least)
                    {
                        Assert.AreEqual(1, Mathf.Abs(Vector3.Dot(turn * Vector3.up, up)), 1e-3f, "In the plane of the orbit");
                    }
                    Assert.GreaterOrEqual(Vector3.Dot(turn * Vector3.forward, place), -1e-3f, "The far part is the far one");
                }
            }
        }

        private static Material Art(string name) => AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/{name}.mat");

        private static void Set(Renderer line, string part, float value)
        {
            var properties = new MaterialPropertyBlock();
            line.GetPropertyBlock(properties);
            properties.SetFloat(part, value);
            line.SetPropertyBlock(properties);
        }

        // A camera that sees nothing but what stands on it, with the look of the game.
        private sealed class Stage : IDisposable
        {
            private const int Layer = 31;
            private const int Size = 64;
            private readonly int _level = QualitySettings.GetQualityLevel();
            private readonly bool _async = ShaderUtil.allowAsyncCompilation;
            private readonly GameObject _root;
            private readonly Camera _camera;
            private readonly RenderTexture _target;

            internal Stage(string quality, float height = 60)
            {
                ShaderUtil.allowAsyncCompilation = false;
                QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, quality), false);
                // A camera takes over the format of its target, and only on the screen it is always one that keeps light above 1, which
                // the marks need.
                _target = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                _root = new GameObject("Eye", typeof(Camera), typeof(UniversalAdditionalCameraData));
                _camera = _root.GetComponent<Camera>();
                _camera.fieldOfView = height;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = Color.black;
                _camera.cullingMask = 1 << Layer;
                _camera.targetTexture = _target;
                _root.GetComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            }

            public void Dispose()
            {
                ShaderUtil.allowAsyncCompilation = _async;
                QualitySettings.SetQualityLevel(_level, false);
                Object.DestroyImmediate(_root);
                RenderTexture.ReleaseTemporary(_target);
            }

            internal MeshRenderer Add(PrimitiveType shape, Vector3 place, Vector3 size, Material material)
            {
                var thing = GameObject.CreatePrimitive(shape);
                thing.layer = Layer;
                thing.transform.SetParent(_root.transform);
                thing.transform.position = place;
                thing.transform.localScale = size;
                var skin = thing.GetComponent<MeshRenderer>();
                skin.sharedMaterial = material;
                return skin;
            }

            // An orbit so wide that it fills the view.
            internal MeshRenderer Line(Quaternion turn)
            {
                var line = Add(PrimitiveType.Quad, new Vector3(0, 0, 20), 60 * Vector3.one, Art("OrbitGuide"));
                line.transform.rotation = turn;
                var properties = new MaterialPropertyBlock();
                properties.SetColor("_Covered", OrbitMarks.CoveredTint);
                line.SetPropertyBlock(properties);
                return line;
            }

            // One part of the ring in white. A point of the screen is this large there. The mesh is the caller's.
            internal Mesh Roll(bool near, Vector3 place, Vector3 up, float point)
            {
                var part = Add(PrimitiveType.Quad, place, point * Vector3.one, Art("Look/SpaceMark"));
                part.transform.rotation = MeetingRing.Turn(place, up);
                part.sortingOrder = near ? MeetingRing.NearOrder : MeetingRing.FarOrder;
                var mesh = MeetingRing.Part(near);
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                var properties = new MaterialPropertyBlock();
                properties.SetTexture("_Full", Texture2D.whiteTexture);
                properties.SetTexture("_Covered", Texture2D.whiteTexture);
                properties.SetColor("_CoveredTint", OrbitMarks.CoveredTint);
                properties.SetFloat("_Ball", 0.3f);
                part.SetPropertyBlock(properties);
                return mesh;
            }

            internal (int Left, int Right) Sides()
            {
                var shot = Shot();
                return (At(shot, -8, 0).g, At(shot, 8, 0).g);
            }

            // From the middle, where the vignette is weak.
            internal static Color32 At(Color[] shot, int right, int up) => shot[(Size / 2 + up) * Size + Size / 2 + right].gamma;

            // Into the Logs folder of the project, which git ignores.
            internal static void Save(Color[] shot, string name)
            {
                var picture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                try
                {
                    picture.SetPixels(shot.Select(each => each.gamma).ToArray());
                    var file = Path.GetFullPath($"Logs/{name}-{DateTime.Now:MMdd-HHmmss}.png");
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllBytes(file, picture.EncodeToPNG());
                    TestContext.WriteLine($"Saved {file}");
                }
                finally
                {
                    Object.DestroyImmediate(picture);
                }
            }

            internal Color[] Shot()
            {
                _camera.Render();
                var picture = new Texture2D(Size, Size, TextureFormat.RGBAHalf, false, true);
                var previous = RenderTexture.active;
                try
                {
                    RenderTexture.active = _target;
                    picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                    return picture.GetPixels();
                }
                finally
                {
                    RenderTexture.active = previous;
                    Object.DestroyImmediate(picture);
                }
            }
        }
    }
}
