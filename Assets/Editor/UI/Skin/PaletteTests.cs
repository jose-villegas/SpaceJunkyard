using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.UI.Skin
{
    // The look of the UI stands in Palette.uss alone, so that it can change in one go. Not covered: the cheats in Assets/UI/Cheats,
    // which players never see, and the colours inside ClayWorkshop.uxml.
    public class PaletteTests
    {
        private const string Folder = "Assets/UI/";

        private static IEnumerable<string> Sheets => Directory.GetFiles(Folder, "*.uss").Where(path => Path.GetFileName(path) != "Palette.uss");

        [Test]
        public void NoOtherSheetHasAColourOrACornerOfItsOwn()
        {
            var found = new List<string>();
            foreach (var path in Sheets)
            {
                foreach (Match line in Regex.Matches(Text(path), @"^\s*([\w-]+):([^;{}]*);", RegexOptions.Multiline))
                {
                    var (name, value) = (line.Groups[1].Value, line.Groups[2].Value);
                    var shape = name.EndsWith("-radius");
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
            var code = string.Concat(Directory.GetFiles("Assets/Source/Presentation", "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
            var read = Regex.Matches(code, "\"(--[\\w-]+)\"").Select(name => name.Groups[1].Value).ToHashSet();
            // What a sheet says of its surfaces.
            read.ExceptWith(new[] { "--kind", "--tone", "--face", "--focus-ring" });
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

        // Mint is for what a button shows, never for the button: its role alone gives its own sign and words their colour.
        // Not covered: the rows of choices whose buttons lie bare on the panel. Their own sheets colour them.
        [Test]
        public void NoOtherSheetGivesAButtonTheColourOfASign()
        {
            var buttons = ButtonRole.All.Select(role => "." + role).Append("Button").ToHashSet();
            foreach (Match button in Directory.GetFiles(Folder, "*.uxml").SelectMany(path => Regex.Matches(File.ReadAllText(path), "<ui:Button [^>]*>")))
            {
                buttons.UnionWith(Regex.Matches(button.Value, " name=\"([^\"]+)\"").Select(name => "#" + name.Groups[1].Value));
                buttons.UnionWith(Regex.Matches(button.Value, " class=\"([^\"]+)\"").SelectMany(names => names.Groups[1].Value.Split(' ')).Select(name => "." + name));
            }
            foreach (var path in Sheets.Where(path => Path.GetFileName(path) != "Buttons.uss"))
            {
                foreach (Match rule in Regex.Matches(Text(path), @"([^{}]+)\{([^{}]*)\}"))
                {
                    if (Regex.IsMatch(rule.Groups[2].Value, @"(^|[\s;])(-unity-background-image-tint-)?color:\s*var\(--sign\)"))
                    {
                        var ends = rule.Groups[1].Value.Split(',').Select(selector => selector.Trim())
                            .Where(selector => !Regex.IsMatch(selector, @"^#(modes|speeds|sizes)\b|\.(station-sort|frame-switch)\b")).Select(selector => selector.Split(' ', '>').Last());
                        CollectionAssert.IsEmpty(ends.SelectMany(end => Regex.Matches(end, @"[.#]?[\w-]+").Select(name => name.Value)).Where(buttons.Contains),
                            $"{Path.GetFileName(path)}: {rule.Groups[1].Value.Trim()}");
                    }
                }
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
                    var names = Regex.IsMatch(rule.Groups[1].Value, @"\.(reading|spec|caption|value)\b|#(fuel|energy|cargo)-(label|value)\b");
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
        [TestCase("OrbitMarks")]
        [TestCase("SpaceMarks")]
        [TestCase("SalvageHud")]
        public void CodeThatPaintsReadsTheNames(string file)
        {
            StringAssert.DoesNotMatch(@"new Color|Color\.(white|black)", File.ReadAllText(Directory.GetFiles("Assets/Source/Presentation", file + ".cs", SearchOption.AllDirectories).Single()));
        }

        [TestCase("panel", "take-sign text text-quiet sign money energy energy-beat fuel fuel-beat cargo weight collect sunlight shadow shadow-beat orbit target warning info error-text over done")]
        [TestCase("groove", "text text-quiet sign")]
        [TestCase("field", "text text-quiet sign warning info error-text")]
        [TestCase("tile", "text sign money over")]
        [TestCase("hollow", "text sign money take-sign energy fuel cargo collect sunlight")]
        [TestCase("row-off", "locked-ink")]
        [TestCase("button", "button-ink button-ink-quiet text sign money over")]
        // Under the mouse.
        [TestCase("button-light", "button-ink button-ink-quiet text sign money over")]
        [TestCase("badge", "sign")]
        [TestCase("text", "bead-ink")]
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

        // A sign is large, bold and has a shape of its own, so 3 is enough, as WCAG 1.4.11 asks for pictures. Words are thin and need 4.5.
        [TestCase("button", "sign money go-sign take-sign")]
        [TestCase("button-light", "sign go-sign take-sign")]
        public void SignsNeedLessContrastThanWords(string ground, string signs)
        {
            foreach (var sign in signs.Split(' '))
            {
                Assert.GreaterOrEqual(Contrast(Named(sign), Named(ground)), 3, $"{sign} on {ground}");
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

        // A whole screen that is covered or busy lets through what lies behind it, and each word also its own button. Known and left out:
        // "locked" over bright clay, about 3.4, and "button", about 4.1, as nothing can be pressed then. "take" is only an answer, on the panel of its question.
        [TestCase(5, "button go trade take chosen locked")]
        [TestCase(231, "go trade chosen")]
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

        // The same for what stands on a panel, over the whitest clay of a ship. Only the first line reaches the usual 4.5. The rest is
        // the known exception, so that nothing gets weaker unseen: nothing can be pressed then, the question or list in front has all its
        // contrast, and stronger colours here would change every screen that is not covered.
        [TestCase("text sunlight warning", 4.5f)]
        [TestCase("sign info", 4.3f, TestName = "Covered, below 4.5: signs in turquoise")]
        [TestCase("text-quiet money over", 3.6f, TestName = "Covered, below 4.5: quiet words and gold")]
        [TestCase("cargo done", 3.3f, TestName = "Covered, below 4.5: cargo and what is done")]
        [TestCase("energy weight error-text", 2.4f, TestName = "Covered, below 4.5: energy, weight and red words")]
        [TestCase("fuel shadow", 2.2f, TestName = "Covered, below 4.5: fuel and shadow")]
        public void WhatStandsOnAPanelWhileTheScreenIsCovered(string words, float least)
        {
            var back = ((Color)new Color32(231, 231, 231, 255)).linear;
            var panel = Color.Lerp(back, ((Color)Named("panel")).linear, Covered);
            foreach (var word in words.Split(' '))
            {
                Assert.GreaterOrEqual(Contrast(Color.Lerp(panel, ((Color)Named(word)).linear, Covered).gamma, panel.gamma), least, word);
            }
        }

        // The colour a surface is seen in: that of its clay, or else its background.
        internal static Color Face(VisualElement element)
        {
            return ClayFaces.Colour(element) ?? element.resolvedStyle.backgroundColor;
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
            var value = Regex.Match(Text(Folder + "Palette.uss"), $@"--{name}: rgba?\((\d+), (\d+), (\d+)(?:, ([\d.]+))?\);");
            Assert.IsTrue(value.Success, name);
            var alpha = value.Groups[4].Success ? float.Parse(value.Groups[4].Value, CultureInfo.InvariantCulture) : 1;
            return new Color32(byte.Parse(value.Groups[1].Value), byte.Parse(value.Groups[2].Value), byte.Parse(value.Groups[3].Value), (byte)Mathf.RoundToInt(255 * alpha));
        }

        private static string Text(string path)
        {
            return Regex.Replace(File.ReadAllText(path), @"/\*.*?\*/", "", RegexOptions.Singleline);
        }
    }
}
