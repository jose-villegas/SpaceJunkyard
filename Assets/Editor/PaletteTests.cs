using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // The look of the UI stands in Palette.uss alone, so that it can change in one go.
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
            CollectionAssert.IsEmpty(names.Except(used).Where(name => !code.Contains($"\"{name}\"")), "Used nowhere");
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

        [TestCase("ChoiceRow")]
        [TestCase("ClayTouch")]
        [TestCase("OrbitGuide")]
        [TestCase("OrbitMap")]
        [TestCase("SalvageHud")]
        public void CodeThatPaintsReadsTheNames(string file)
        {
            StringAssert.DoesNotMatch(@"new Color|Color\.(white|black)", File.ReadAllText($"Assets/Source/Presentation/{file}.cs"));
        }

        [TestCase("panel-fade", "text text-quiet sign money cargo sunlight energy shadow orbit target warning info error-text over")]
        [TestCase("groove", "text text-quiet sign warning info error-text")]
        [TestCase("message", "text sign warning info error-text done")]
        [TestCase("pop-up", "text text-quiet sign warning error-text")]
        [TestCase("tile", "text sign money over")]
        [TestCase("button", "button-ink button-ink-quiet sign money cargo sunlight over")]
        [TestCase("disabled", "disabled-ink over")]
        [TestCase("label", "label-ink")]
        public void WordsAreEasyToRead(string ground, string words)
        {
            foreach (var word in words.Split(' '))
            {
                var (one, other) = (Light(Named(word)), Light(Named(ground)));
                Assert.GreaterOrEqual((Mathf.Max(one, other) + 0.05f) / (Mathf.Min(one, other) + 0.05f), 4.5f, $"{word} on {ground}");
            }
        }

        private static float Light(Color color)
        {
            return 0.2126f * color.linear.r + 0.7152f * color.linear.g + 0.0722f * color.linear.b;
        }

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
