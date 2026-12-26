using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // The look of the UI stands in Palette.uss alone, so that it can change in one go. Not covered: the cheats in Assets/UI/Cheats,
    // which players never see, and the colours inside ClayWorkshop.uxml.
    public class PaletteTests
    {
        private const string Folder = "Assets/UI/";

        private static IEnumerable<string> Sheets => Directory.GetFiles(Folder, "*.uss").Where(path => Path.GetFileName(path) != "Palette.uss");

        [Test]
        public void NoOtherSheetHasAColourACornerOrALipOfItsOwn()
        {
            var found = new List<string>();
            foreach (var path in Sheets)
            {
                foreach (Match line in Regex.Matches(Text(path), @"^\s*([\w-]+):([^;{}]*);", RegexOptions.Multiline))
                {
                    var (name, value) = (line.Groups[1].Value, line.Groups[2].Value);
                    var shape = name.EndsWith("-radius") || name == "border-bottom-width";
                    // Nothing at all is no colour, and half of any size is a circle.
                    if (Regex.IsMatch(value.Replace("rgba(0, 0, 0, 0)", ""), "#[0-9a-fA-F]{3}|rgba?\\(") || shape && Regex.IsMatch(value, "[1-9][0-9.]*px"))
                    {
                        found.Add($"{Path.GetFileName(path)}: {line.Value.Trim()}");
                    }
                }
            }
            CollectionAssert.IsEmpty(found);
        }

        [Test]
        public void EveryNameIsThereAndUsed()
        {
            var names = Regex.Matches(Text(Folder + "Palette.uss"), @"^\s*(--[\w-]+):", RegexOptions.Multiline).Select(name => name.Groups[1].Value).ToHashSet();
            var used = Sheets.SelectMany(path => Regex.Matches(Text(path), @"var\((--[\w-]+)\)").Select(name => name.Groups[1].Value)).ToHashSet();
            CollectionAssert.IsEmpty(used.Except(names), "Without a value");
            var code = string.Concat(Directory.GetFiles("Assets/Source/Presentation", "*.cs").Select(File.ReadAllText));
            var read = Regex.Matches(code, "\"(--[\\w-]+)\"").Select(name => name.Groups[1].Value).ToHashSet();
            CollectionAssert.IsEmpty(read.Except(names), "Read by code, but without a value");
            CollectionAssert.IsEmpty(names.Except(used).Except(read), "Used nowhere");
        }

        // What a tap does has the same colours on every screen.
        [Test]
        public void OnlyTheSheetOfTheButtonsHasTheirColours()
        {
            foreach (var path in Sheets.Where(path => Path.GetFileName(path) != "Buttons.uss"))
            {
                StringAssert.DoesNotMatch(@"var\(--(go|trade|take|locked)(-[a-z-]+)?\)", Text(path), path);
            }
        }

        // A later sheet with a colour for the row, the label or the number would hide that of the kind.
        [Test]
        public void OnlyTheSheetOfTheSignsColoursAValue()
        {
            foreach (var path in Sheets.Where(path => Path.GetFileName(path) != "Signs.uss"))
            {
                foreach (Match rule in Regex.Matches(Text(path), @"([^{}]+)\{([^{}]*)\}"))
                {
                    var names = Regex.IsMatch(rule.Groups[1].Value, @"\.(meter|spec|caption|value|percent)\b|#(fuel|energy|cargo)-(label|percent)\b|#cargo-count\b");
                    Assert.IsFalse(names && Regex.IsMatch(rule.Groups[2].Value, @"(^|[\s;])color:"), $"{Path.GetFileName(path)}: {rule.Groups[1].Value.Trim()}");
                }
            }
        }

        [Test]
        public void EveryScreenLoadsItFirst()
        {
            foreach (var path in Directory.GetFiles(Folder, "*.uxml"))
            {
                var sheets = Regex.Matches(File.ReadAllText(path), "<Style src=\"([^\"]+)\"").Select(sheet => sheet.Groups[1].Value).ToArray();
                Assert.IsTrue(sheets.Length == 0 || sheets[0] == "Palette.uss", path);
            }
        }

        // Names do not work in the layout itself. The workshop is a bench for clay and no screen of the game.
        [Test]
        public void NoScreenHasColoursInItsLayout()
        {
            var found = Directory.GetFiles(Folder, "*.uxml").Where(path => Regex.IsMatch(File.ReadAllText(path), "style=\"[^\"]*(rgba?\\(|#[0-9a-fA-F]{3})"));
            CollectionAssert.AreEqual(new[] { "ClayWorkshop.uxml" }, found.Select(Path.GetFileName));
        }

        [TestCase("ChoiceRow")]
        [TestCase("ClayTouch")]
        [TestCase("FloatingLabel")]
        [TestCase("OrbitGuide")]
        [TestCase("OrbitMap")]
        [TestCase("SalvageHud")]
        public void CodeThatPaintsReadsTheNames(string file)
        {
            StringAssert.DoesNotMatch(@"new Color|Color\.(white|black)", File.ReadAllText($"Assets/Source/Presentation/{file}.cs"));
        }

        [TestCase("panel-fade", "text text-quiet sign money energy energy-beat fuel fuel-beat cargo weight collect sunlight shadow shadow-beat orbit target warning info error-text over")]
        [TestCase("groove", "text text-quiet sign warning info error-text")]
        [TestCase("message", "text sign money over warning info error-text done")]
        [TestCase("pop-up", "text text-quiet sign money over warning error-text")]
        [TestCase("tile", "text sign money over")]
        [TestCase("hollow", "text energy fuel cargo collect sunlight")]
        [TestCase("button", "button-ink button-ink-quiet text sign money over go-sign take-sign")]
        // Under the mouse, where "over" gets lighter too.
        [TestCase("button-light", "button-ink button-ink-quiet text sign money over-light go-sign take-sign-light")]
        [TestCase("label", "label-ink")]
        [TestCase("text", "bead-ink")]
        [TestCase("groove-sizes", "button-ink")]
        [TestCase("chosen", "chosen-ink")]
        [TestCase("go", "go-ink")]
        [TestCase("go-light", "go-ink")]
        [TestCase("trade", "trade-ink")]
        [TestCase("trade-light", "trade-ink")]
        [TestCase("take", "take-ink")]
        [TestCase("take-light", "take-ink")]
        [TestCase("locked", "locked-ink")]
        public void WordsAreEasyToRead(string ground, string words)
        {
            foreach (var word in words.Split(' '))
            {
                Assert.GreaterOrEqual(Contrast(Named(word), Named(ground)), 4.5f, $"{word} on {ground}");
            }
        }

        // No button that can be pressed is as grey as one that cannot.
        [TestCase("button")]
        [TestCase("go")]
        [TestCase("trade")]
        [TestCase("take")]
        [TestCase("chosen")]
        public void WhatIsLockedIsGrey(string face)
        {
            Color.RGBToHSV(Named("locked"), out _, out var locked, out _);
            Color.RGBToHSV(Named(face), out _, out var open, out _);
            Assert.Less(locked + 0.1f, open);
        }

        // What lets something through lies over the brightest clay there is, white paper in full light. The game blends in linear light.
        [TestCase("panel", "text text-quiet sign money energy fuel cargo weight collect sunlight shadow orbit target warning info error-text over")]
        [TestCase("tag", "tag-ink")]
        public void WordsAreEasyToReadOverBrightClay(string ground, string words)
        {
            var value = Regex.Match(Text(Folder + "Palette.uss"), $@"--{ground}: rgba\((\d+), (\d+), (\d+), ([\d.]+)\);");
            Assert.IsTrue(value.Success, ground);
            var parts = Enumerable.Range(1, 4).Select(part => float.Parse(value.Groups[part].Value, CultureInfo.InvariantCulture)).ToArray();
            var clay = new Color32(231, 231, 231, 255);
            var seen = Color.Lerp(((Color)clay).linear, new Color(parts[0] / 255, parts[1] / 255, parts[2] / 255).linear, parts[3]).gamma;
            foreach (var word in words.Split(' '))
            {
                Assert.GreaterOrEqual(Contrast(Named(word), seen), 4.5f, $"{word} on {ground}");
            }
        }

        // A whole screen that is covered or busy lets through what lies behind it, and each word also its own button. Known and left out:
        // "locked" over bright clay, about 3.4, as nothing can be pressed then. "take" is only an answer, on the panel of its question.
        [TestCase(5, "button go trade take chosen locked")]
        [TestCase(231, "button go trade chosen")]
        public void WordsOnButtonsStayEasyToReadWhileTheScreenIsCovered(int behind, string faces)
        {
            Assert.Less(Covered, 1);
            var back = ((Color)new Color32((byte)behind, (byte)behind, (byte)behind, 255)).linear;
            foreach (var name in faces.Split(' '))
            {
                var face = Color.Lerp(back, ((Color)Named(name)).linear, Covered);
                var word = Color.Lerp(face, ((Color)Named(name + "-ink")).linear, Covered);
                Assert.GreaterOrEqual(Contrast(word.gamma, face.gamma), 4.5f, $"{name} over {behind}");
            }
        }

        // From 1, the same, to 21, black on white.
        internal static float Contrast(Color one, Color other)
        {
            var (first, second) = (Light(one), Light(other));
            return (Mathf.Max(first, second) + 0.05f) / (Mathf.Min(first, second) + 0.05f);
        }

        private static float Light(Color color)
        {
            return 0.2126f * color.linear.r + 0.7152f * color.linear.g + 0.0722f * color.linear.b;
        }

        // Sooner, the end cuts the change short. Later, the corners of a button keep the old colour for a while.
        [Test]
        public void ALockEndsWithItsTransition()
        {
            var time = Regex.Match(Text(Folder + "Buttons.uss"), @"\.locking[^{}]*\{[^}]*transition-duration: ([\d.]+)s;").Groups[1].Value;
            Assert.AreEqual(ButtonLock.Milliseconds, 1000 * float.Parse(time, CultureInfo.InvariantCulture), 0.01f);
        }

        // How much of a covered screen is left.
        internal static float Covered =>
            float.Parse(Regex.Match(Text(Folder + "Palette.uss"), @"--covered: ([\d.]+);").Groups[1].Value, CultureInfo.InvariantCulture);

        // For tests of a screen, so that a new look needs no new tests.
        internal static Color32 Named(string name)
        {
            var value = Regex.Match(Text(Folder + "Palette.uss"), $@"--{name}: rgb\((\d+), (\d+), (\d+)\);");
            Assert.IsTrue(value.Success, name);
            return new Color32(byte.Parse(value.Groups[1].Value), byte.Parse(value.Groups[2].Value), byte.Parse(value.Groups[3].Value), 255);
        }

        private static string Text(string path)
        {
            return Regex.Replace(File.ReadAllText(path), @"/\*.*?\*/", "", RegexOptions.Singleline);
        }
    }
}
