using System.Collections;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Saves;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator TheSmallestMapKeepsThreeDigitsAndSpeaksTheFullNames()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit(false);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var text = (Localizer)LocalizerHost.Current;
            // Same panel and styles, with a snapshot that can be held through a change of language.
            var panel = commands.visualTreeAsset.Instantiate().Q("orbit-panel");
            panel.style.display = DisplayStyle.Flex;
            panel.AddToClassList("open");
            _root.Q<SafeArea>().Add(panel);
            using var map = new OrbitMap(panel);
            try
            {
                yield return UseFlightScreen(("Small Android", 1280, 720, 320, 0, 130), resources);
                var colors = OrbitColors.Read(_root.customStyle);
                Assert.AreEqual(PaletteTests.Named("bead-tip"), (Color32)colors.BeadTip);
                map.Paint(colors);
                var tracks = panel.Q("tracks");
                Assert.AreEqual(56, tracks.layout.height, 1);
                Assert.AreEqual(206, panel.layout.width, 1);
                Assert.AreEqual(120, panel.layout.height, 1);
                var flight = new OrbitTransfer(new SavedFlight { Duration = 7924.2, HalfBurn = 4 });
                var exposure = new OrbitExposure();
                exposure.Begin(new OrbitShape(144, 0.0001), default, 0);
                foreach (var language in text.Languages)
                {
                    text.Use(language);
                    map.Translate(text);
                    map.Show(new Orbiter(144), flight, default, false, exposure, true);
                    yield return null;
                    yield return null;
                    CheckFit(panel, language.Code);
                    Assert.AreEqual(text.Format("map.radii", "p", 144.0, "a", 144.0), map.RadiiName);
                    Assert.AreEqual(text.Format("map.arrival", "m", 132, "s", 5), map.ArrivalName);
                    Assert.AreEqual(text.Get("hud.orbit"), map.ToggleName);
                    Assert.AreEqual(map.ArrivalName, map.FoldedName);
                    Assert.AreEqual("132:05", Figures(panel.Q("map-clock")));
                    Assert.IsFalse(tracks.ClassListContains("oval"));
                    var number = 144.0.ToString("0.0", language.Culture);
                    Assert.AreEqual(number, Figures(panel.Q("pe-value")));
                    Assert.AreEqual(number, Figures(panel.Q("ap-value")));
                }
                yield return CheckChangingMap(panel, map, exposure);
                var braking = new OrbitTransfer(new SavedFlight { Duration = 10, Elapsed = 11, HalfBurn = 4 });
                map.Show(new Orbiter(92), braking, default, false, exposure, true);
                Assert.IsFalse(panel.Q("arrival").ClassListContains("flying"), "The meeting has passed, though the engine is still on");
                Assert.AreEqual(text.Get("hud.orbit"), map.ArrivalName);
                Assert.AreEqual("", map.FoldedName);
            }
            finally
            {
                panel.RemoveFromHierarchy();
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
        }

        private static string Figures(VisualElement label)
        {
            return label.Q<Label>(className: "whole").text + label.Q<Label>(className: "separator").text +
                label.Q<Label>(className: "fraction").text;
        }

        private static IEnumerator CheckChangingMap(VisualElement panel, OrbitMap map, OrbitExposure exposure)
        {
            var pe = panel.Q("pe-value").Q<Label>(className: "bead");
            var ap = panel.Q("ap-value").Q<Label>(className: "bead");
            var before = (pe.worldBound, ap.worldBound);
            var decimalPoint = panel.Q("pe-value").Q(className: "separator").worldBound;
            var colon = panel.Q("map-clock").Q(className: "separator").worldBound;
            var height = panel.layout.height;
            exposure.Begin(new OrbitShape(115, 0.2), default, 0);
            var shorter = new OrbitTransfer(new SavedFlight { Duration = 59 });
            map.Show(new Orbiter(92), shorter, default, false, exposure, true);
            yield return null;
            yield return null;
            Assert.AreEqual(before, (pe.worldBound, ap.worldBound), "Only the digits roll");
            Assert.AreEqual(decimalPoint, panel.Q("pe-value").Q(className: "separator").worldBound);
            Assert.AreEqual(colon, panel.Q("map-clock").Q(className: "separator").worldBound);
            Assert.AreEqual(height, panel.layout.height);
            Assert.IsNotNull(panel.Q("pe-value").Q<Label>(className: "whole").PostProcessTextVertices);
            Assert.IsNull(pe.PostProcessTextVertices);
            Assert.IsTrue(panel.Q("tracks").ClassListContains("oval"));
            Assert.IsFalse(panel.Q("pe").worldBound.Overlaps(panel.Q("ap").worldBound));
            foreach (var sign in new[] { "pe", "ap" })
            {
                var onTrack = panel.Q(sign).Q<Label>(className: "bead");
                var onLine = panel.Q(sign + "-value").Q<Label>(className: "bead");
                Assert.AreEqual(onLine.text, onTrack.text);
                Assert.Less(Vector2.Distance(onLine.layout.size, onTrack.layout.size), 0.6f);
                var digits = onLine.parent.Q(className: "whole");
                Assert.AreEqual(5, digits.worldBound.xMin - onLine.worldBound.xMax, 0.6f);
                Assert.AreEqual(11, onTrack.resolvedStyle.fontSize);
                Assert.GreaterOrEqual(PaletteTests.Contrast(onTrack.resolvedStyle.color, onTrack.resolvedStyle.backgroundColor), 4.5f);
                Assert.IsTrue(Inside(panel.worldBound, onTrack.worldBound));
                Assert.Less(onTrack.worldBound.yMax, onLine.worldBound.yMin);
                Assert.AreEqual(PickingMode.Ignore, onTrack.pickingMode);
            }
        }
    }
}
