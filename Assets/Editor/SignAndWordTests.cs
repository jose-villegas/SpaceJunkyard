using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // A sign over a word or a number is one pair in the middle of its button, as the eye sees it: measured in the drawn picture,
    // because the box of a line has empty room that nobody sees.
    public partial class ShipyardTests
    {
        // Between sign and word, in points. The picture of a sign ends a little above its box.
        private const float PairGap = 4.5f + 0.75f;

        [UnityTest]
        public IEnumerator Flight_SignAndWordAreOnePairInTheMiddle()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            HoldBattery(Ship(World));
            SetSale(Ship(World));
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            try
            {
                // A desktop of 1600 x 900 with twice the pixels, as one of its own is most of a point.
                foreach (var screen in new[] { ("Tablet", 3040, 1904, 480f, 0f, 100), ("Phone", 2402, 1082, 420f, 0f, 100), ("Small", 1280, 720, 320f, 0f, 130), ("Desktop", 3200, 1800, 96f, 0f, 100) })
                {
                    yield return UseFlightScreen(screen, resources);
                    yield return Fold(resources, "ship-toggle", PanelSize.Open);
                    yield return Pass(0.5f);
                    // The smallest window has only their numbers.
                    foreach (var name in new[] { "fuel-fill", "energy-fill" }.Where(name => Shown(_root.Q(name))))
                    {
                        CheckFilled(_root.Q(name), $"{screen.Item1}, {name}");
                    }
                    foreach (var name in new[] { "collect", "sell" })
                    {
                        CheckPair(_root.Q(name), $"{screen.Item1}, {name}", PairGap);
                    }
                    foreach (var size in new[] { PanelSize.Open, PanelSize.Icon })
                    {
                        yield return Fold(resources, "fleet-toggle", size);
                        yield return Pass(0.5f);
                        CheckNumber(_root.Q("fleet-toggle"), $"{screen.Item1}, fleet, {size}");
                        CheckPair(_root.Q("fleet-toggle"), $"{screen.Item1}, fleet, {size}");
                    }
                    yield return Fold(resources, "time-toggle", PanelSize.Icon);
                    yield return Pass(0.5f);
                    CheckNumber(_root.Q("time-toggle"), $"{screen.Item1}, time");
                    CheckPair(_root.Q("time-toggle"), $"{screen.Item1}, time");
                }
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
        }

        [UnityTest]
        public IEnumerator Yard_FilterChoicesAreOnePairInTheMiddle()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            try
            {
                UiSize.Choose(100);
                yield return UseScreen(3040, 1904, 480);
                Press("parts-filter");
                yield return Pass(0.6f);
                // The sign of a beam is only half as high as its box.
                foreach (var choice in _root.Q("filter-options").Query(className: "filter-choice").ToList().Where(choice => !choice.ClassListContains("active") && choice.name != "filter-beam"))
                {
                    CheckPair(choice, choice.name);
                }
            }
            finally
            {
                LeavePhone(null);
            }
        }

        // Its colour stands on the screen, not only in the sheet.
        private void CheckFilled(VisualElement fill, string where)
        {
            var at = fill.worldBound.center * (_screen.width / fill.panel.visualTree.layout.width);
            var picture = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var active = RenderTexture.active;
            RenderTexture.active = _screen;
            picture.ReadPixels(new Rect(Mathf.Floor(at.x), _screen.height - 1 - Mathf.Floor(at.y), 1, 1), 0, 0);
            RenderTexture.active = active;
            Color32 seen = picture.GetPixel(0, 0);
            Object.DestroyImmediate(picture);
            Color32 face = PaletteTests.Face(fill);
            Assert.Less(Mathf.Abs(seen.r - face.r) + Mathf.Abs(seen.g - face.g) + Mathf.Abs(seen.b - face.b), 110, $"{where}: {seen} for {face}");
        }

        // Without its number the sign alone would stand in the middle.
        private static void CheckNumber(VisualElement button, string where)
        {
            var face = button.Query(className: "face").ToList().Single(each => each.resolvedStyle.opacity > 0);
            var number = face.Q<Label>(className: "fold-value");
            Assert.IsTrue(Shown(number) && number.text.Length > 0, $"{where}: the number is shown");
        }

        private void CheckPair(VisualElement button, string where, float? gap = null)
        {
            var scale = _screen.width / button.panel.visualTree.layout.width;
            var area = button.worldBound;
            // Without the round sides, their shade and the badge at the upper right.
            var (left, wide) = (Mathf.RoundToInt((area.xMin + 0.27f * area.width) * scale), Mathf.RoundToInt(0.42f * area.width * scale));
            var high = Mathf.RoundToInt(area.height * scale);
            var picture = new Texture2D(wide, high, TextureFormat.RGB24, false);
            var active = RenderTexture.active;
            RenderTexture.active = _screen;
            picture.ReadPixels(new Rect(left, _screen.height - Mathf.Round(area.yMax * scale), wide, high), 0, 0);
            RenderTexture.active = active;
            var pixels = picture.GetPixels32();
            Object.DestroyImmediate(picture);
            // Only what can be seen: the other face of a button that turns has other inks.
            var hidden = button.Query(className: "face").ToList().Where(face => face.resolvedStyle.opacity == 0).ToList();
            var parts = button.Query<VisualElement>().ToList().Where(part => Shown(part) && !hidden.Any(face => face == part || face.Contains(part)));
            var inks = parts.SelectMany(part => new Color32[] { part.resolvedStyle.color, part.resolvedStyle.unityBackgroundImageTintColor })
                .Where(ink => PaletteTests.Contrast(ink, PaletteTests.Face(button).a > 0 ? PaletteTests.Face(button) : PaletteTests.Named("chosen")) > 2.5f).Distinct().ToList();
            // From the top down, without the round corners, where a dark sky looks like dark ink.
            var edge = Mathf.CeilToInt(3 * scale);
            var drawn = Enumerable.Range(0, high).Select(row => row >= edge && row < high - edge && Enumerable.Range((high - 1 - row) * wide, wide).Any(at => inks.Any(ink => Near(pixels[at], ink)))).ToList();
            var (first, last) = (drawn.IndexOf(true), drawn.LastIndexOf(true));
            Assert.GreaterOrEqual(first, 0, $"{where}: nothing drawn");
            Assert.IsTrue(first > edge && last < high - edge - 1, $"{where}: the pair goes on past what is measured");
            Assert.AreEqual(area.height / 2, (first + last + 1) / 2f / scale, 1, $"{where}: the pair is off the middle");
            if (gap is { } wanted)
            {
                var (empty, most) = (0, 0);
                for (var row = first; row <= last; row++)
                {
                    empty = drawn[row] ? 0 : empty + 1;
                    most = Mathf.Max(most, empty);
                }
                Assert.AreEqual(wanted, most / scale, 1, $"{where}: between sign and word");
            }
        }

        private static bool Near(Color32 one, Color32 other)
        {
            return Mathf.Abs(one.r - other.r) + Mathf.Abs(one.g - other.g) + Mathf.Abs(one.b - other.b) < 60;
        }
    }
}
