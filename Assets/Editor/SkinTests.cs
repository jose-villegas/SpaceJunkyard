using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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
        private static SkinLight Skin => AssetDatabase.LoadAssetAtPath<SkinLight>("Assets/UI/Skins/Clay.asset");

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
                Assert.AreSame(Skin, SkinLight.Of(document.rootVisualElement), screen);
                Object.Destroy(holder);
                yield return null;
            }
        }

        [Test]
        public void EveryKindHasANameOfItsOwnAndDrawsSomething()
        {
            var skin = Skin;
            CollectionAssert.AllItemsAreUnique(skin.Kinds.Select(kind => kind.Name));
            foreach (var kind in skin.Kinds)
            {
                Assert.AreSame(kind, skin.Find(kind.Name));
                // What cannot be used now lies flat.
                Assert.AreNotEqual(kind.Name == "dry", kind.Layers.Any(layer => layer.Strength > 0) || kind.Broad > 0, kind.Name);
            }
            Assert.IsNull(skin.Find("no such kind"));
            Assert.IsNull(skin.Find(null));
            CollectionAssert.AllItemsAreUnique(skin.Tones.Select(tone => tone.Name));
            Assert.IsNull(skin.Tone("no such tone"));
            Assert.IsNull(skin.Tone(null));
        }

        [Test]
        public void TheSheetsNameOnlyKindsAndTonesOfTheTable()
        {
            var sheets = string.Concat(Directory.GetFiles("Assets/UI", "*.uss").Select(File.ReadAllText));
            foreach (var (name, known) in new[] { ("kind", Skin.Kinds.Select(kind => kind.Name).Append("none")), ("tone", Skin.Tones.Select(tone => tone.Name)) })
            {
                var used = Regex.Matches(sheets, $"--{name}: \"([^\"]+)\";").Select(match => match.Groups[1].Value).Distinct().ToArray();
                Assert.IsNotEmpty(used);
                CollectionAssert.IsSubsetOf(used, known, name);
            }
        }

        // What is raised is lit at its upper left and its shadow falls to the lower right.
        [TestCase("panel")]
        [TestCase("button")]
        [TestCase("tile-chosen")]
        [TestCase("badge")]
        public void ClayIsLitFromTheUpperLeft(string name)
        {
            foreach (var layer in Skin.Find(name).Layers.Where(layer => layer.Offset != Vector2.zero))
            {
                var bright = layer.Colour == LightColour.Glint || layer.Colour == LightColour.Own && layer.Own.grayscale > 0.5f;
                var right = layer.Part == LightPart.Outside || bright;
                Assert.IsTrue(right ? layer.Offset.y > 0 && layer.Offset.x >= 0 : layer.Offset.y < 0 && layer.Offset.x < 0, $"{name} {layer.Part} {layer.Offset}");
            }
        }

        [TestCase("groove")]
        [TestCase("bar")]
        [TestCase("field")]
        [TestCase("hollow")]
        [TestCase("tile")]
        public void WhatIsHollowIsDarkAtItsUpperLeft(string name)
        {
            var dark = Skin.Find(name).Layers.First(layer => layer.Part == LightPart.Inside);
            Assert.Less(dark.Own.grayscale, 0.2f);
            Assert.IsTrue(dark.Offset is { x: > 0, y: > 0 });
        }

        // Light all around would read as an outline.
        [TestCase("groove")]
        [TestCase("hollow")]
        [TestCase("bar")]
        [TestCase("field")]
        public void AHollowHasLightOnItsLowerRimOnly(string name)
        {
            var size = new Vector2(120, 48);
            var paint = new FacePaint(Skin.Find(name), null, PaletteTests.Named("groove"), Color.clear, size, 1 / 3f);
            Assert.Less(AtTheRim(new Vector2(60, 0), Vector2.down), 0, "Above");
            Assert.LessOrEqual(AtTheRim(new Vector2(0, 24), Vector2.left), 0.001f, "Left");
            Assert.LessOrEqual(AtTheRim(new Vector2(120, 24), Vector2.right), 0.001f, "Right");
            // The lower rim of a bar and a field is the panel around it.
            var below = paint.Outside(0.3f, Vector2.up).a > 0.1f || AtTheRim(new Vector2(60, 48), Vector2.up) > 0.05f;
            Assert.IsTrue(below, "Below");

            float AtTheRim(Vector2 at, Vector2 way) => paint.Inside(at, 0.2f, way).grayscale - paint.Inside(at, 24, way).grayscale;
        }

        // What is on lies deeper: dark at its upper left, light at its lower right, and nothing outside its edge.
        [TestCase("pushed", "chosen")]
        [TestCase("pushed-locked", "locked")]
        public void WhatIsOnIsPushedIn(string name, string face)
        {
            var kind = Skin.Find(name);
            Color own = PaletteTests.Named(face);
            Assert.IsTrue(kind.Layers.All(layer => layer.Part == LightPart.Inside && layer.Own.grayscale > own.grayscale == layer.Offset is { x: < 0, y: < 0 }));
            var size = new Vector2(48, 48);
            var paint = new FacePaint(kind, null, own, Color.clear, size, 1 / 3f);
            Same(kind.ShadeOwn, paint.Inside(Vector2.zero, 24, Vector2.up));
            Same(own, paint.Inside(0.46f * size, 24, Vector2.up));
            Same(kind.End, paint.Inside(size, 24, Vector2.up));
        }

        // Light is a lighter clay of the same colour, not white over it.
        [TestCase("button")]
        [TestCase("take-sign")]
        [TestCase("go")]
        [TestCase("trade")]
        [TestCase("take")]
        [TestCase("fuel")]
        [TestCase("energy")]
        [TestCase("cargo")]
        public void LightKeepsTheHueOfTheFace(string name)
        {
            var tone = Skin.Tone(name).Value;
            var (face, light, shade) = (Oklab.From(tone.Face), Oklab.From(tone.Light), Oklab.From(tone.Shade));
            Assert.Greater(light.x, face.x + 0.02f);
            // The one that takes back turns red instead.
            Assert.IsTrue(name == "take-sign" ? shade.y > face.y + 0.1f : shade.x < face.x - 0.02f);
            Assert.Less(Vector2.Angle(new Vector2(face.y, face.z), new Vector2(light.y, light.z)), 15);
        }

        [Test]
        public void ThePlainButtonAndTheOneThatTakesBackDifferOnlyByTheirTone()
        {
            var (plain, takes) = (Skin.Tone("button").Value, Skin.Tone("take-sign").Value);
            Same(plain.Face, takes.Face);
            Assert.Greater(((Color32)takes.Shade).r, ((Color32)plain.Shade).r + 50);
        }

        // As under the mouse. The light goes along with the face, and the face it was chosen for keeps its very colours.
        [Test]
        public void AToneFollowsItsFace()
        {
            var tone = Skin.Tone("button").Value;
            Same(tone.Light, tone.On(tone.Face).Light);
            var lighter = Oklab.From(tone.Face) + new Vector3(0.05f, 0, 0);
            var moved = tone.On(Oklab.To(lighter));
            Assert.AreEqual(Oklab.From(tone.Light).x + 0.05f, Oklab.From(moved.Light).x, 0.005f);
            Assert.AreEqual(Oklab.From(tone.Shade).x + 0.05f, Oklab.From(moved.Shade).x, 0.005f);
        }

        // Where the light is strongest and the shade deepest, without the layers at the edge.
        [TestCase("button")]
        [TestCase("take-sign")]
        [TestCase("trade")]
        public void LightAndShadeAreFinishedColours(string name)
        {
            var skin = Skin;
            var tone = skin.Tone(name).Value;
            var size = new Vector2(92, 106);
            var paint = new FacePaint(skin.Find(name == "take-sign" ? "button-take" : "button"), tone, tone.Face, Color.clear, size, 1 / 3f);
            Same(tone.Light, paint.Inside(new Vector2(0.3f * size.x, 0), 100, Vector2.up));
            Same(tone.Shade, paint.Inside(size, 100, Vector2.up));
        }

        // The size of a part's card on the tablet, 3 pixels a point. Stairs and bands are what the first clay had.
        [Test]
        public void BroadLightHasNoStairs()
        {
            const int bend = 12;
            var skin = Skin;
            var tone = skin.Tone("button").Value;
            var size = new Vector2(92, 106);
            var paint = new FacePaint(skin.Find("button"), tone, tone.Face, Color.clear, size, 1 / 3f);
            foreach (var way in new[] { Vector2.right, Vector2.up })
            {
                for (var at = new Vector2(24, 24); at.x < size.x - 24 && at.y < size.y - 24; at += Vector2.one)
                {
                    var (before, here, after) = (Paint(at - way * bend / 3), Paint(at), Paint(at + way * bend / 3));
                    var next = Paint(at + way / 3);
                    for (var i = 0; i < 3; i++)
                    {
                        Assert.LessOrEqual(Mathf.Abs(next[i] - here[i]) * 255, 2, $"Step at {at}");
                        Assert.LessOrEqual(Mathf.Abs(before[i] - 2 * here[i] + after[i]) * 255, 3, $"Bend at {at}");
                    }
                }
            }

            Color Paint(Vector2 at) => paint.Inside(at, 24, Vector2.up);
        }

        // So the picture of a bar can be stretched to any length.
        [TestCase("fuel")]
        [TestCase("energy")]
        [TestCase("cargo")]
        public void TheLightOfABarIsTheSameAllAlongIt(string name)
        {
            var tone = Skin.Tone(name).Value;
            var (shorter, longer) = (Paint(20), Paint(56));
            for (var y = 0.5f; y < 9; y++)
            {
                Same(shorter.Inside(new Vector2(10, y), 4, Vector2.up), longer.Inside(new Vector2(28, y), 4, Vector2.up));
                Same(longer.Inside(new Vector2(6, y), 4, Vector2.up), longer.Inside(new Vector2(50, y), 4, Vector2.up));
            }

            FacePaint Paint(float width) => new(Skin.Find("fill"), tone, tone.Face, Color.clear, new Vector2(width, 9), 1 / 3f);
        }

        [Test]
        public void AShadowFallsDownAndFadesOut()
        {
            var skin = Skin;
            var paint = new FacePaint(skin.Find("panel"), null, Color.blue, Color.clear, new Vector2(200, 100), 0.5f);
            var (below, above) = (paint.Shadow(Vector2.up), paint.Shadow(Vector2.down));
            Assert.Greater(below, above);
            Assert.Greater(paint.Outside(1, Vector2.up).a, paint.Outside(1, Vector2.down).a);
            Assert.AreEqual(0, paint.Outside(below + 0.1f, Vector2.up).a);
        }

        private static void Same(Color32 wanted, Color32 found)
        {
            for (var i = 0; i < 3; i++)
            {
                Assert.AreEqual(wanted[i], found[i], 1, $"{wanted} and {found}");
            }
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
