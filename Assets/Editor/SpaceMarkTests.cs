using System;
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
        private const int Layer = 31;
        private const int Size = 64;

        [TestCase("Mobile")]
        [TestCase("PC")]
        public void WhatASolidHidesOfAMarkIsADarkFill(string quality)
        {
            var level = QualitySettings.GetQualityLevel();
            var async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var target = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var eye = new GameObject("Eye", typeof(Camera), typeof(UniversalAdditionalCameraData)) { layer = Layer };
            var mark = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var solid = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var black = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.black };
            try
            {
                QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, quality), false);
                var camera = eye.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.cullingMask = 1 << Layer;
                camera.targetTexture = target;
                eye.GetComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
                mark.layer = solid.layer = Layer;
                mark.transform.position = new Vector3(0, 0, 10);
                mark.transform.localScale = 20 * Vector3.one;
                var square = mark.GetComponent<MeshRenderer>();
                square.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Look/SpaceMark.mat");
                var properties = new MaterialPropertyBlock();
                properties.SetTexture("_Full", Texture2D.whiteTexture);
                properties.SetTexture("_Covered", Texture2D.whiteTexture);
                properties.SetColor("_CoveredTint", OrbitMarks.CoveredTint);
                square.SetPropertyBlock(properties);
                solid.GetComponent<MeshRenderer>().sharedMaterial = black;
                solid.transform.localScale = new Vector3(20, 20, 1);

                solid.transform.position = new Vector3(-10, 0, 5);
                var (left, right) = Sides(camera);
                Assert.AreEqual(243, right, 6, "The look does not bend its colour");
                Assert.That(left, Is.InRange(30, 80), "Seen on black");
                black.color = Color.white;
                Assert.That(Sides(camera).Left, Is.InRange(left + 5, 140), "Dark on white, with a little of it");

                solid.transform.position = new Vector3(-10, 0, 20);
                (left, right) = Sides(camera);
                Assert.AreEqual(right, left, 2, "Nothing in front");
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                QualitySettings.SetQualityLevel(level, false);
                foreach (var thing in new Object[] { eye, mark, solid, black })
                {
                    Object.DestroyImmediate(thing);
                }
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [TestCase("Mobile")]
        [TestCase("PC")]
        public void TheFarSideOfAnOrbitIsADarkFillOverAPlanetAndHiddenByAShip(string quality)
        {
            var level = QualitySettings.GetQualityLevel();
            var async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var target = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var eye = new GameObject("Eye", typeof(Camera), typeof(UniversalAdditionalCameraData)) { layer = Layer };
            var line = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var planet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var ship = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, quality), false);
                var camera = eye.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.cullingMask = 1 << Layer;
                camera.targetTexture = target;
                eye.GetComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
                line.layer = planet.layer = ship.layer = Layer;
                line.transform.position = new Vector3(0, 0, 20);
                line.transform.localScale = 60 * Vector3.one;
                var ribbon = line.GetComponent<MeshRenderer>();
                ribbon.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/OrbitGuide.mat");
                planet.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Clay/Planetoid.mat");
                ship.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Clay/Dough.mat");
                planet.transform.localScale = new Vector3(20, 20, 1);
                planet.transform.position = new Vector3(-10, 0, 10);
                ship.transform.localScale = new Vector3(20, 20, 1);
                ship.transform.position = new Vector3(-10, 0, 5);
                ship.SetActive(false);
                var (left, right) = Sides(camera);
                Assert.Greater(right, 220, "In the open");
                Assert.Less(left, 100, "Dark over the planet");
                var faint = new MaterialPropertyBlock();
                faint.SetFloat("_Strength", 0.3f);
                ribbon.SetPropertyBlock(faint);
                var weak = Sides(camera).Left;
                ribbon.SetPropertyBlock(null);
                ribbon.enabled = false;
                var bare = Sides(camera).Left;
                Assert.Greater(Mathf.Abs(left - bare), 5, "But there");
                Assert.Less(Mathf.Abs(weak - bare), Mathf.Abs(left - bare), "A faint orbit stays fainter");

                // In front of the planet, and alone.
                ship.SetActive(true);
                foreach (var alone in new[] { false, true })
                {
                    planet.SetActive(!alone);
                    ribbon.enabled = true;
                    left = Sides(camera).Left;
                    ribbon.enabled = false;
                    Assert.AreEqual(Sides(camera).Left, left, 1, "Behind a ship there is no line");
                }
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                QualitySettings.SetQualityLevel(level, false);
                foreach (var thing in new[] { eye, line, planet, ship })
                {
                    Object.DestroyImmediate(thing);
                }
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [Test]
        public void LinesAndMarksHaveTheSameFill()
        {
            var lines = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/OrbitGuide.mat").GetColor("_Covered");
            Assert.Less(Vector4.Distance(OrbitMarks.CoveredTint, lines), 0.001f);
        }

        [Test]
        public void EarthIsMarkedAsAPlanetAndShipsAreNot()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/WorldSubScene.unity");
            try
            {
                using var selection = new SerializedObject(Array.Find(scene.GetRootGameObjects(),
                    root => root.GetComponent<ShipSelectionAuthoring>()).GetComponent<ShipSelectionAuthoring>());
                var body = (GameObject)selection.FindProperty("_body").objectReferenceValue;
                var solids = body.GetComponentsInChildren<MeshRenderer>();
                Assert.IsNotEmpty(solids);
                foreach (var solid in solids)
                {
                    Assert.AreEqual(1, solid.sharedMaterial.GetFloat("_Planet"), solid.name);
                }
                Assert.AreEqual(0, AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Clay/Dough.mat").GetFloat("_Planet"));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        // Of 255. Near the middle the vignette is weak. A camera takes over the format of its target, and only on the screen it is always
        // one that keeps light above 1, which the marks need.
        private static (int Left, int Right) Sides(Camera camera)
        {
            camera.Render();
            var picture = new Texture2D(Size, Size, TextureFormat.RGBAHalf, false, true);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = camera.targetTexture;
                picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                return (Green(Size / 2 - 8), Green(Size / 2 + 8));
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(picture);
            }

            int Green(int x) => ((Color32)picture.GetPixel(x, Size / 2).gamma).g;
        }
    }
}
