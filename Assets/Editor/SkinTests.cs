using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using Unity.Collections;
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
                Assert.IsTrue(kind.Layers.Any(layer => layer.Strength > 0) || kind.Broad > 0, kind.Name);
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
        [TestCase("bead")]
        [TestCase("corner")]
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
        [TestCase("volume")]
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
        [TestCase("volume")]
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

        [TestCase(21, 21, 1f)]
        [TestCase(24, 18, 2.84f)]
        [TestCase(26, 21, 2.36f)]
        public void ThePictureKeepsTheWholeShadowOfABead(int width, int height, float scale)
        {
            var kind = Skin.Find("bead");
            var shadow = kind.Layers.Single(layer => layer.Part == LightPart.Outside);
            var color = shadow.Own;
            color.a = shadow.Strength;
            Assert.AreEqual(PaletteTests.Named("bead-shadow"), (Color32)color);
            var paint = new FacePaint(kind, null, PaletteTests.Named("text"), Color.clear, new Vector2(width, height), 1 / scale);
            var room = new FacePictures.RectOffsets(paint, scale);
            Assert.Greater(room.Right, room.Left);
            Assert.Greater(room.Bottom, room.Top);
            Check(Vector2.left, room.Left);
            Check(Vector2.right, room.Right);
            Check(Vector2.down, room.Top);
            Check(Vector2.up, room.Bottom);

            void Check(Vector2 way, int pixels)
            {
                var near = paint.Outside(1, way).a;
                var far = paint.Outside(3, way).a;
                Assert.Greater(near, far);
                Assert.Greater(far, 0);
                Assert.AreEqual(0, paint.Outside((pixels - 0.5f) / scale, way).a);
            }
        }

        [TestCase(1)]
        [TestCase(3)]
        public void AllFourTargetCornersTakeTheSameLight(int scale)
        {
            var size = 34 * scale;
            var paint = new FacePaint(Skin.Find("corner"), null, PaletteTests.Named("bead-tip"), Color.clear, 34 * Vector2.one, 1f / scale);
            using var pixels = new NativeArray<uint>(size * size, Allocator.Temp);
            var square = Vector2Int.one * size;
            var rows = new FaceRows(pixels, paint, false, square, Vector2Int.zero, square, Vector4.zero, scale);
            for (var y = 0; y < size; y++)
            {
                rows.Execute(y);
            }
            foreach (var x in new[] { 10, 24 })
            {
                foreach (var y in new[] { 3, 31 })
                {
                    Assert.Greater(Red(x, y - 1), Red(x, y + 1), $"Light above at {x},{y}");
                    Assert.Greater(Red(y - 1, x), Red(y + 1, x), $"Light at the left at {y},{x}");
                    Assert.AreEqual(0, Red(17, y), "A gap between rolls");
                    Assert.AreEqual(0, Red(y, 17), "A gap between rolls");
                }
            }

            uint Red(int x, int y) => pixels[(size - y * scale) * size + x * scale] & 255;
        }

        [TestCase("ring", 9.8f)]
        [TestCase("dot", 2.2f)]
        public void RoundMarksTakeTheLightOfTheCorners(string name, float edge)
        {
            const int scale = 4;
            const int size = 24 * scale;
            var kind = Skin.Find(name);
            var paint = new FacePaint(kind, null, PaletteTests.Named("bead-tip"), Color.clear, 24 * Vector2.one, 1f / scale);
            using var pixels = new NativeArray<uint>(size * size, Allocator.Temp);
            var rows = new FaceRows(pixels, paint, false, size * Vector2Int.one, Vector2Int.zero, size * Vector2Int.one, Vector4.zero, scale);
            for (var y = 0; y < size; y++)
            {
                rows.Execute(y);
            }
            var middle = kind.Round.x;
            var side = kind.Round.y - 0.6f;
            foreach (var way in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right, new Vector2(0.6f, 0.8f), new Vector2(-0.8f, 0.6f) })
            {
                Assert.AreEqual(255, At(way * middle) >> 24, $"Solid at {way}");
                Assert.AreEqual(255, At(way * (edge - 0.3f)) >> 24, $"Solid to its edge at {way}");
                // Its dark shadow begins right there.
                Assert.Less(At(way * (edge + 0.3f)) & 255, 40, $"Ends at {way}");
            }
            Assert.Greater(At(new Vector2(0, middle + side)) & 255, At(new Vector2(0, -middle - side)) & 255, "Light above");
            Assert.Greater(At(new Vector2(-middle - side, 0)) & 255, At(new Vector2(middle + side, 0)) & 255, "Light at the left");
            Assert.AreEqual(middle > 0 ? 0 : 255, At(Vector2.zero) >> 24, "A ring is open");

            // Points from the middle, up and to the right.
            uint At(Vector2 place) => pixels[Mathf.FloorToInt(size / 2 + place.y * scale) * size + Mathf.FloorToInt(size / 2 + place.x * scale)];
        }

        [Test]
        public void CoveredCornersKeepTheSameLightWithOnlyAThinContour()
        {
            var face = PaletteTests.Named("bead-tip");
            var ghost = new FacePaint(Skin.Find("corner-ghost"), null, face, Color.clear, 34 * Vector2.one, 1f / 3);
            var lit = new FacePaint(Skin.Find("corner"), null, face, Color.clear, 34 * Vector2.one, 1f / 3);
            Assert.IsTrue(ghost.Corner);
            foreach (var way in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
            {
                Assert.AreEqual(lit.Inside(Vector2.zero, 1, way), ghost.Inside(Vector2.zero, 1, way));
                Assert.Greater(ghost.Outside(1, way).a, 0);
                Assert.AreEqual(0, ghost.Outside(1.5f, way).a);
            }
        }

        [Test]
        public void TargetPicturesStayOffThePagesAndLeaveWithTheirAlbum()
        {
            var budget = FacePictures.Budget;
            var album = FacePictures.Open(default);
            Texture2D small = null, large = null, pale = null;
            try
            {
                var kind = Skin.Find("corner");
                var face = PaletteTests.Named("bead-tip");
                FacePictures.Budget = 0;
                Assert.IsNull(FacePictures.Mark(album, kind, face, true));
                FacePictures.Budget = double.PositiveInfinity;
                var map = FacePictures.Mark(album, kind, face, true);
                var space = FacePictures.Mark(album, kind, face, false);
                var ghost = FacePictures.Mark(album, Skin.Find("corner-ghost"), face, false);
                // Finish the jobs before checking how the album publishes them.
                map.Work.Complete();
                space.Work.Complete();
                ghost.Work.Complete();
                album.Watch(1, "en");
                small = map.Single;
                large = space.Single;
                pale = ghost.Single;
                Assert.IsTrue(small != null && large != null && small != large);
                Assert.IsTrue(pale != null && pale != large);
                Assert.IsNull(ghost.Page);
                Assert.IsNull(map.Page);
                Assert.IsNull(space.Page);
                Assert.AreSame(map, FacePictures.Mark(album, kind, face, true));
                Assert.AreSame(space, FacePictures.Mark(album, kind, face, false));
                Assert.AreSame(ghost, FacePictures.Mark(album, Skin.Find("corner-ghost"), face, false));
                Assert.LessOrEqual(4 * pale.width * pale.height, 52 * 1024);
                Assert.LessOrEqual(4 * (small.width * small.height + large.width * large.height), 80 * 1024);
            }
            finally
            {
                FacePictures.Budget = budget;
                FacePictures.Close(album);
            }
            Assert.IsTrue(small == null && large == null && pale == null);
        }

        // The rows work out four pixels at a time, with the colours that the tests above ask for one by one.
        [Test]
        public void TheRowsDrawTheColoursOfThePaint()
        {
            var (size, room, scale) = (new Vector2Int(100, 60), new Vector2Int(9, 7), 2f);
            var whole = size + 2 * room + new Vector2Int(1, 20);
            var paint = new FacePaint(Skin.Find("panel"), null, PaletteTests.Named("panel"), Color.clear, (Vector2)size / scale, 1 / scale);
            using var pixels = new NativeArray<uint>(whole.x * whole.y, Allocator.Temp);

            Draw(20 * Vector4.one);
            Near(paint.Inside(new Vector2(50.5f, 4.5f) / scale, 4.5f / scale, Vector2.down), 50, 4, "Below the upper edge");
            var way = new Vector2(-9.5f, -9.5f);
            Near(paint.Inside(new Vector2(10.5f, 10.5f) / scale, (20 - way.magnitude) / scale, way.normalized), 10, 10, "In a corner");
            var shadow = paint.Outside(3.5f / scale, Vector2.up);
            Near(Seen(shadow), 50, 63, "The shadow");
            way = new Vector2(-14.5f, -13.5f);
            var cover = 0.5f - (way.magnitude - 20);
            Assert.That(cover, Is.InRange(0.1f, 0.9f));
            var under = paint.Outside(0, way.normalized) * (1 - cover);
            var face = paint.Inside(new Vector2(5.5f, 6.5f) / scale, 0, way.normalized).linear;
            Near(Seen(new Color(face.r * cover, face.g * cover, face.b * cover, cover) + under), 5, 6, "Where the edge of a corner blends");

            Draw(new Vector4(0, 20, 20, 0));
            Near(Color.clear, -2, 30, "Nothing beyond the side that is joined");
            var rim = 6.5f / (6 * scale);
            var light = Color.Lerp(paint.Inside(new Vector2(6.5f, 2.5f) / scale, paint.Deepest, Vector2.down),
                paint.Inside(new Vector2(6.5f, 2.5f) / scale, 2.5f / scale, Vector2.down), rim);
            Near(light, 6, 2, "The light ends softly at the side that is joined");

            void Draw(Vector4 corners)
            {
                var rows = new FaceRows(pixels, paint, false, whole, room, size, corners, scale);
                for (var row = 0; row < whole.y; row++)
                {
                    rows.Execute(row);
                }
            }

            void Near(Color wanted, int x, int y, string where)
            {
                var found = pixels[(whole.y - 1 - room.y - y) * whole.x + room.x + x];
                Color32 want = wanted;
                for (var i = 0; i < 4; i++)
                {
                    Assert.AreEqual(want[i], found >> 8 * i & 255, 1, $"{where}, part {i}");
                }
            }

            // From colour times alpha in linear light.
            static Color Seen(Color sum)
            {
                var seen = new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a).gamma;
                seen.a = sum.a;
                return seen;
            }
        }

        private static void Same(Color32 wanted, Color32 found)
        {
            for (var i = 0; i < 3; i++)
            {
                Assert.AreEqual(wanted[i], found[i], 1, $"{wanted} and {found}");
            }
        }
    }
}
