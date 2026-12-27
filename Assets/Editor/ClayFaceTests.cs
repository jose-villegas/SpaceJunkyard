using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator Yard_ItsSurfacesAreClay()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Within(60, () => _yard.Settled);
            yield return AssertClay(_root, "undo", "open", "design", "designs", "ask-box", "status", "ship-name", "tag", "name-tip", "tool-tip", "design-built-in");
        }

        [UnityTest]
        public IEnumerator Flight_ItsSurfacesAreClay()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return AssertClay(_flight, "ship-toggle", "ship-state", "fuel-fill", "energy-fill", "cargo-fill");
            // Pushed in like the round button that is on. On its way it uses the one picture it has.
            var lump = _flight.Q("speeds").Q(className: "choice-lump");
            Assert.AreEqual(PaletteTests.Named("chosen"), (Color32)ClayFaces.Colour(lump).Value);
            _root = _flight;
            yield return OpenTime();
            PressFlight("speed-1");
            yield return Seconds(0.5f);
            var face = ClayFaces.Colour(lump).Value;
            var pictures = FacePictures.CountOf(face);
            PressFlight("speed-20");
            yield return Seconds(0.5f);
            Assert.AreEqual(pictures, FacePictures.CountOf(face), "Pictures of the lump made for the slide");
            foreach (var (name, colour) in new[] { ("speed-1", "groove-dent-light"), ("speed-20", "dent-light"), ("ship-toggle", "dent-light") })
            {
                ClayTouch.Tint(_flight.Q(name));
                Assert.AreEqual(PaletteTests.Named(colour), (Color32)ClayTouch.Soft.DentLight, $"The hollow of a press on {name}");
            }
            // It comes to the row later than the screen.
            Assert.IsNotNull(ClayFaces.Colour(_flight.Q(className: "tile-picture").parent), "The tile of the ship");
            Assert.IsNotNull(ClayFaces.Colour(_flight.Q(className: "tile")), "The first tile");
        }

        private static IEnumerator AssertClay(VisualElement root, params string[] surfaces)
        {
            yield return Seconds(0.5f);
            foreach (var name in surfaces)
            {
                var surface = root.Q(name);
                Assert.IsNotNull(ClayFaces.Colour(surface), name);
                Assert.AreEqual(0, surface.resolvedStyle.backgroundColor.a, $"{name} is drawn once");
            }
            Assert.Greater(FacePictures.Count, 0);
            // A press puts its hollow first, which would be under the clay.
            var pressed = root.Q(surfaces[0]);
            Action<MeshGenerationContext> hollow = _ => { };
            pressed.generateVisualContent = hollow + pressed.generateVisualContent;
            ClayFaces.Press(pressed, 0.5f);
            // The colours of the hollow, the clay, the hollow.
            Assert.AreEqual(2, Array.IndexOf(pressed.generateVisualContent.GetInvocationList(), hollow), "On the clay");
            pressed.generateVisualContent -= hollow;
            ClayFaces.Press(pressed, 0);
        }
    }
}
