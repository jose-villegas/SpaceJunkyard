using System;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests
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
                foreach (var paint in paints)
                {
                    planet.sharedMaterial = paint;
                    line.enabled = true;
                    var seen = stage.Shot();
                    line.enabled = false;
                    var bare = stage.Shot();
                    var (a, b) = (Stage.At(seen, 0, 0), Stage.At(bare, 0, 0));
                    Assert.Greater(Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b), 10, paint.name);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        // The ring faces the camera, and the lines lie flat.
        [TestCase(90)]
        [TestCase(40)]
        [TestCase(20)]
        public void TheGapForTheRingIsRoundFromEverySide(float height)
        {
            using var stage = new Stage("Mobile");
            var line = stage.Line(Quaternion.Euler(0, 90 - height, 0));
            // 5.5 pixels at this distance.
            Set(line, "_Hole", new Vector4(0, 0, 0, 2));
            var seen = stage.Shot();
            foreach (var way in new[] { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down })
            {
                Assert.Less(Stage.At(seen, 3 * way.x, 3 * way.y).g, 20, $"Open inside, {way}");
                Assert.Greater(Stage.At(seen, 8 * way.x, 8 * way.y).g, 200, $"There outside, {way}");
            }

            // With the ring much farther away it only passes before it. The square is 60 times as large as its own measure.
            Set(line, "_Hole", new Vector4(0, 0, 1, 2));
            Assert.Greater(Stage.At(stage.Shot(), 0, 0).g, 200, "Another part of the orbit");
        }

        private static Material Art(string name) => AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/{name}.mat");

        private static void Set(Renderer line, string part, float value)
        {
            var properties = new MaterialPropertyBlock();
            line.GetPropertyBlock(properties);
            properties.SetFloat(part, value);
            line.SetPropertyBlock(properties);
        }

        private static void Set(Renderer line, string part, Vector4 value)
        {
            var properties = new MaterialPropertyBlock();
            line.GetPropertyBlock(properties);
            properties.SetVector(part, value);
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

            internal Stage(string quality)
            {
                ShaderUtil.allowAsyncCompilation = false;
                QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, quality), false);
                // A camera takes over the format of its target, and only on the screen it is always one that keeps light above 1, which
                // the marks need.
                _target = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                _root = new GameObject("Eye", typeof(Camera), typeof(UniversalAdditionalCameraData));
                _camera = _root.GetComponent<Camera>();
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

            internal (int Left, int Right) Sides()
            {
                var shot = Shot();
                return (At(shot, -8, 0).g, At(shot, 8, 0).g);
            }

            // From the middle, where the vignette is weak.
            internal static Color32 At(Color[] shot, int right, int up) => shot[(Size / 2 + up) * Size + Size / 2 + right].gamma;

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
