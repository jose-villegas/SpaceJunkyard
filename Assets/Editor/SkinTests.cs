using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public class SkinTests
    {
        private const string Folder = "Assets/UI/Skins/";

        private static SkinLight Skin(string name) => AssetDatabase.LoadAssetAtPath<SkinLight>($"{Folder}{name}.asset");

        [UnityTest]
        public IEnumerator ThePaletteNamesTheLightOnEveryScreen()
        {
            yield return new EnterPlayMode();
            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:PanelSettings")[0]));
            foreach (var screen in new[] { "Launcher", "Shipyard", "CommandBar", "ResourcesPanel" })
            {
                var holder = new GameObject(screen);
                holder.SetActive(false);
                var document = holder.AddComponent<UIDocument>();
                document.panelSettings = settings;
                document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>($"Assets/UI/{screen}.uxml");
                holder.SetActive(true);
                yield return null;
                yield return null;
                Assert.AreSame(Skin("Clay"), SkinLight.Of(document.rootVisualElement), screen);
                Object.Destroy(holder);
                yield return null;
            }
        }

        [TestCase("Clay")]
        [TestCase("Test")]
        public void EveryKindHasANameOfItsOwnAndDrawsSomething(string name)
        {
            var skin = Skin(name);
            CollectionAssert.AllItemsAreUnique(skin.Kinds.Select(kind => kind.Name));
            foreach (var kind in skin.Kinds)
            {
                Assert.AreSame(kind, skin.Find(kind.Name));
                Assert.IsTrue(kind.Layers.Any(layer => layer.Strength > 0) || kind.Broad > 0, kind.Name);
            }
            Assert.IsNull(skin.Find("no such kind"));
            Assert.IsNull(skin.Find(null));
        }

        [Test]
        public void EverySkinHasTheSameKinds()
        {
            CollectionAssert.AreEquivalent(Skin("Clay").Kinds.Select(kind => kind.Name), Skin("Test").Kinds.Select(kind => kind.Name));
        }

        // What is raised is lit at its upper left and its shadow falls to the lower right.
        [TestCase("panel")]
        [TestCase("button")]
        [TestCase("tile-chosen")]
        [TestCase("badge")]
        public void ClayIsLitFromTheUpperLeft(string name)
        {
            foreach (var layer in Skin("Clay").Find(name).Layers.Where(layer => layer.Offset != Vector2.zero))
            {
                var bright = layer.Colour == LightColour.Own && layer.Own.grayscale > 0.5f;
                var right = layer.Part == LightPart.Outside || bright;
                Assert.IsTrue(right ? layer.Offset.y > 0 && layer.Offset.x >= 0 : layer.Offset.y < 0 && layer.Offset.x < 0, $"{name} {layer.Part} {layer.Offset}");
            }
        }

        [TestCase("groove")]
        [TestCase("bar")]
        [TestCase("field")]
        [TestCase("tile")]
        public void WhatIsHollowIsDarkAtItsUpperLeft(string name)
        {
            var dark = Skin("Clay").Find(name).Layers.First(layer => layer.Part == LightPart.Inside);
            Assert.Less(dark.Own.grayscale, 0.2f);
            Assert.IsTrue(dark.Offset is { x: > 0, y: > 0 });
        }

        [TestCase(200, 60, 22)]
        [TestCase(39, 39, 17)]
        [TestCase(46, 9, 22, TestName = "A bar rounder than it is high")]
        [TestCase(100, 40, 0)]
        public void AnOutlineGoesOnceAroundTheEdge(float width, float height, float corner)
        {
            var line = new List<FaceOutline.Point>();
            var size = new Vector2(width, height);
            FaceOutline.Box(line, size, Vector4.one * corner);
            Check(line, new Rect(Vector2.zero, size));
            var radius = Mathf.Min(corner, Mathf.Min(width, height) / 2);
            Assert.AreEqual(width * height - (4 - Mathf.PI) * radius * radius, Area(line), 0.06f * radius * radius + 0.01f);
        }

        [TestCase(120, 60, TestName = "Open filter")]
        [TestCase(28, 48, TestName = "Closed filter")]
        [TestCase(10, 48, TestName = "No room for the inward corner")]
        public void TheTrayAndItsTabAreOneOutline(float width, float height)
        {
            var line = new List<FaceOutline.Point>();
            FaceOutline.Tray(line, new Vector2(180, 300), new Vector2(width, height), 22);
            Check(line, new Rect(0, 0, 180 + width, 300));
        }

        private static void Check(List<FaceOutline.Point> line, Rect around)
        {
            Assert.AreEqual(around.xMin, line.Min(point => point.At.x), 0.01f);
            Assert.AreEqual(around.xMax, line.Max(point => point.At.x), 0.01f);
            Assert.AreEqual(around.yMin, line.Min(point => point.At.y), 0.01f);
            Assert.AreEqual(around.yMax, line.Max(point => point.At.y), 0.01f);
            Assert.Greater(Area(line), 0, "Clockwise on the screen");
            for (var i = 0; i < line.Count; i++)
            {
                var (point, next) = (line[i], line[(i + 1) % line.Count]);
                Assert.AreEqual(1, point.Out.magnitude, 0.001f);
                var along = next.At - point.At;
                if (along.magnitude > 0.01f)
                {
                    // Out lies to the left of the way, on a screen where y goes down.
                    Assert.Greater(Vector2.Dot(new Vector2(along.y, -along.x).normalized, point.Out), 0.9f, $"{i} at {point.At}");
                }
            }
        }

        private static float Area(List<FaceOutline.Point> line)
        {
            var twice = 0f;
            for (var i = 0; i < line.Count; i++)
            {
                var (one, next) = (line[i].At, line[(i + 1) % line.Count].At);
                twice += one.x * next.y - next.x * one.y;
            }
            return twice / 2;
        }
    }
}
