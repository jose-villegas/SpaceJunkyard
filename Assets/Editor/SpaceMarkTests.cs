using System;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEditor;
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
        public void WhatASolidHidesOfAMarkIsPale(string quality)
        {
            var level = QualitySettings.GetQualityLevel();
            var async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var target = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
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
                properties.SetTexture("_Pale", Texture2D.whiteTexture);
                properties.SetColor("_PaleTint", OrbitColors.Tint(MarkReveal.Pale, OrbitMarks.GhostLight));
                square.SetPropertyBlock(properties);
                solid.GetComponent<MeshRenderer>().sharedMaterial = black;
                solid.transform.localScale = new Vector3(20, 20, 1);

                solid.transform.position = new Vector3(-10, 0, 5);
                var (left, right) = Sides(camera);
                Assert.AreEqual(243, right, 6, "The look does not bend its colour");
                Assert.That(left, Is.InRange(60, 160), "Pale, but there");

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

        // Of 255. Near the middle the vignette is weak.
        private static (int Left, int Right) Sides(Camera camera)
        {
            camera.Render();
            var picture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = camera.targetTexture;
                picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                return (((Color32)picture.GetPixel(Size / 2 - 8, Size / 2)).g, ((Color32)picture.GetPixel(Size / 2 + 8, Size / 2)).g);
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(picture);
            }
        }
    }
}
