using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Round corners cut into what lies near them. So nobody can make a corner rounder and forget the room beside it. Not covered: where
    // the words of each language really end, which only a screen can tell.
    public class SkinRoomTests
    {
        // A line of words has this much empty room above its capitals.
        private const float OverCapitals = 5;
        // Between a groove and the lump or tile in it, above and below.
        private const float Groove = 2;

        [Test]
        public void TheClayOnlySetsNamesOfThePalette()
        {
            CollectionAssert.IsSubsetOf(Values("Skins/Clay.uss", ":root", ".compact", ".compact.slim").Keys, Values("Palette.uss", ":root").Keys);
        }

        [TestCase(":root")]
        [TestCase(":root", ".compact")]
        [TestCase(":root", ".compact", ".compact.slim")]
        public void WordsKeepClearOfTheRoundCornerOfAPanel(params string[] layout)
        {
            var clay = Clay(layout);
            Assert.GreaterOrEqual(Room(clay["--round-panel"], 0, clay["--room-ship-side"], clay["--room-ship-top"] + OverCapitals), 7.8f);
        }

        [TestCase(":root")]
        [TestCase(":root", ".compact")]
        [TestCase(":root", ".compact", ".compact.slim")]
        public void WhatLiesInACornerRunsAlongWithIt(params string[] layout)
        {
            var clay = Clay(layout);
            Assert.GreaterOrEqual(Room(clay["--round-panel"], clay["--round-tile"], clay["--room-fleet"], Groove), 1.8f, "First ship of the fleet");
            // It lies two or three from the side, by layout.
            Assert.GreaterOrEqual(Room(clay["--round-panel"], clay["--round-speed"], 2, Groove), 1.8f, "Speed that is on");
        }

        // The shortest way from the round corner of a panel to something with this corner of its own, which starts so far from both sides.
        private static float Room(float panel, float own, float side, float top)
        {
            var (across, down) = (Mathf.Max(0, panel - side - own), Mathf.Max(0, panel - top - own));
            // Past the corner the straight sides are nearer.
            return Mathf.Min(Mathf.Min(side, top), panel - own - new Vector2(across, down).magnitude);
        }

        // Later rules win, and those of the clay over all of the palette.
        private static Dictionary<string, float> Clay(string[] layout)
        {
            var values = Values("Palette.uss", layout);
            foreach (var (name, value) in Values("Skins/Clay.uss", layout))
            {
                values[name] = value;
            }
            return values;
        }

        private static Dictionary<string, float> Values(string sheet, params string[] rules)
        {
            var text = Regex.Replace(File.ReadAllText($"Assets/UI/{sheet}"), @"/\*.*?\*/", "", RegexOptions.Singleline);
            var values = new Dictionary<string, float>();
            foreach (var body in rules.Select(rule => Regex.Match(text, $@"^{Regex.Escape(rule)} \{{(.*?)^\}}", RegexOptions.Multiline | RegexOptions.Singleline)))
            {
                foreach (Match line in Regex.Matches(body.Groups[1].Value, @"(--(?:round|room)-[\w-]+): (-?[\d.]+)(?:px)?;"))
                {
                    values[line.Groups[1].Value] = float.Parse(line.Groups[2].Value, CultureInfo.InvariantCulture);
                }
            }
            return values;
        }
    }
}
