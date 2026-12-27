using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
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
            // Pushed in like the round button that is on. On its way it uses the picture it has. A place may be a pixel wider than
            // another, which takes one more.
            var lump = _flight.Q("speeds").Q(className: "choice-lump");
            Assert.AreEqual(PaletteTests.Named("chosen"), (Color32)ClayFaces.Colour(lump).Value);
            _root = _flight;
            yield return OpenTime();
            PressFlight("speed-1");
            yield return Seconds(0.5f);
            var face = ClayFaces.Colour(lump).Value;
            var (pictures, wide) = (FacePictures.CountOf(face), Wide());
            PressFlight("speed-20");
            yield return Seconds(0.5f);
            Assert.AreEqual(pictures + (Wide() == wide ? 0 : 1), FacePictures.CountOf(face), $"Pictures of the lump, which was {wide} and is {Wide()} pixels wide");
            foreach (var (name, colour) in new[] { ("speed-1", "groove-dent-light"), ("speed-20", "dent-light"), ("ship-toggle", "dent-light") })
            {
                ClayTouch.Tint(_flight.Q(name));
                Assert.AreEqual(PaletteTests.Named(colour), (Color32)ClayTouch.Soft.DentLight, $"The hollow of a press on {name}");
            }
            // It comes to the row later than the screen.
            Assert.IsNotNull(ClayFaces.Colour(_flight.Q(className: "tile-picture").parent), "The tile of the ship");
            Assert.IsNotNull(ClayFaces.Colour(_flight.Q(className: "tile")), "The first tile");

            int Wide() => Mathf.RoundToInt(lump.layout.width * lump.scaledPixelsPerPoint);
        }

        // Of another size or language they are of no use, and what the graphics chip has lost comes back.
        [UnityTest]
        public IEnumerator Yard_PicturesGoWithTheirSizeTheirLanguageAndTheGraphicsChip()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var text = (Localizer)LocalizerHost.Current;
            var language = text.Language;
            yield return Seconds(0.5f);
            try
            {
                var before = Pages();
                UiSize.Choose(130);
                yield return AssertDrawnAnew(before, "another size");
                before = Pages();
                text.Use(text.Set.Find("de"));
                yield return AssertDrawnAnew(before, "another language");
                before = Pages();
                before[0].Release();
                yield return AssertDrawnAnew(before, "lost");
                Assert.IsTrue(Pages().All(page => page.IsCreated()));
            }
            finally
            {
                text.Use(language);
                UiSize.Choose(100);
            }
        }

        private static IEnumerator AssertDrawnAnew(RenderTexture[] before, string why)
        {
            yield return Seconds(0.5f);
            Assert.IsTrue(before.All(page => page == null), $"{why}: the old pictures are gone");
            Assert.Greater(FacePictures.Count, 5, $"{why}: there are new ones");
        }

        private static RenderTexture[] Pages()
        {
            var pages = Resources.FindObjectsOfTypeAll<RenderTexture>().Where(page => page.name == "Clay faces").ToArray();
            Assert.IsNotEmpty(pages);
            return pages;
        }

        // The flight has two screens, so two of them ask in every frame.
        [UnityTest]
        public IEnumerator Flight_AScreenThatNeedsMorePagesGetsThem()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return EnterFlight();
            yield return Seconds(0.5f);
            var drops = 0;
            Action count = () => drops++;
            FacePictures.Dropped += count;
            try
            {
                FacePictures.MostPages = 0;
                yield return Seconds(1);
            }
            finally
            {
                FacePictures.Dropped -= count;
            }
            Assert.AreEqual(1, drops, "Drawn anew once, and not again and again");
            Assert.AreEqual(Pages().Length, FacePictures.MostPages);
        }

        // Refused in many frames, a face still asks again, so that none of a folded panel is left for the frame that opens it.
        [UnityTest]
        public IEnumerator Menu_AFoldedPanelHasItsFacesBeforeItOpens()
        {
            yield return new EnterPlayMode();
            yield return OpenMenu();
            var budget = FacePictures.Budget;
            try
            {
                FacePictures.Budget = 0;
                // Of another size, all are made anew.
                UiSize.Choose(130);
                yield return Seconds(0.5f);
                Assert.IsNotEmpty(NotReady(), "There is no time for them");
                FacePictures.Budget = budget;
                yield return Seconds(1);
                Assert.IsFalse(Shown(_root.Q("sheet")), "The settings are folded");
                CollectionAssert.IsEmpty(NotReady());
            }
            finally
            {
                FacePictures.Budget = budget;
                UiSize.Choose(100);
            }

            string[] NotReady() => _root.Q("sheet").Query<VisualElement>().ToList().Where(each => !ClayFaces.IsReady(each))
                .Select(each => $"{each.name} {string.Join(".", each.GetClasses())}").ToArray();
        }

        // The wait for the jobs, the textures and the way to the graphics chip included.
        [UnityTest]
        public IEnumerator NewFacesLeaveAFrameItsTime()
        {
            yield return new EnterPlayMode();
            var worst = new List<(string What, double Most)>();
            yield return OpenMenu();
            yield return Watch(worst, "Settings", () => SpaceJunkyardTests.Submit(_root.Q<Button>("settings")));
            yield return OpenYard();
            LoadMochi();
            yield return Within(60, () => _yard.Settled);
            yield return UseScreen(2402, 1082, 420);
            if (Shown(_root.Q("tray")))
            {
                Press("tray-toggle");
            }
            // The screen comes anew with the tray folded, as if it had never been open.
            yield return UseScreen(2340, 1080, 420);
            yield return Watch(worst, "Parts", () => Press("tray-toggle"));
            yield return Watch(worst, "Designs", () => Press("open"));
            LeavePhone(null);
            AssertQuick(worst);
        }

        [UnityTest]
        public IEnumerator NewFacesOfTheFlightLeaveAFrameItsTime()
        {
            yield return new EnterPlayMode();
            var worst = new List<(string What, double Most)>();
            Preferences.Store.SetInt("SpaceJunkyard.Panel.Fleet.compact", 0);
            yield return LaunchMochi();
            _root = _flight;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            try
            {
                yield return UseFlightScreen(("Phone", 2402, 1082, 420, 0, 100), GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement);
                yield return Watch(worst, "Fleet", () => PressFlight("fleet-toggle"));
            }
            finally
            {
                settings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
            AssertQuick(worst);
        }

        private static void AssertQuick(List<(string What, double Most)> worst)
        {
            Assert.IsEmpty(worst.Where(each => each.Most > 1), "Milliseconds of the main thread in one frame");
        }

        // Every kind without a picture waits for its job there. Only written down so far, as nothing moves then.
        [UnityTest]
        public IEnumerator TheFirstFacesOfAScreenAreTimed()
        {
            yield return new EnterPlayMode();
            var times = new List<(string, double)>();
            yield return OpenMenu();
            var text = (Localizer)LocalizerHost.Current;
            var language = text.Language;
            try
            {
                yield return Watch(times, "Another size", () => UiSize.Choose(130));
                yield return Watch(times, "Another language", () => text.Use(text.Set.Find("de")));
            }
            finally
            {
                text.Use(language);
                UiSize.Choose(100);
            }
            foreach (var scene in new[] { "Shipyard", "SampleScene", "Launcher" })
            {
                yield return Watch(times, "Opening " + scene, () => SceneManager.LoadSceneAsync(scene), 4);
                Assert.AreEqual(scene, SceneManager.GetActiveScene().name);
            }
        }

        private static IEnumerator Watch(List<(string, double)> worst, string what, Action open, double seconds = 0.6)
        {
            yield return Seconds(1);
            using var cost = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "Clay faces", 1, ProfilerRecorderOptions.Default);
            var (pictures, frames) = (FacePictures.Count, new List<double>());
            open();
            var until = Time.realtimeSinceStartupAsDouble + seconds;
            while (Time.realtimeSinceStartupAsDouble < until)
            {
                yield return null;
                // In nanoseconds, of the frame before.
                frames.Add(cost.LastValue / 1e6);
            }
            Debug.Log($"CLAY COST {what}: {FacePictures.Count - pictures} new faces, ms {string.Join(" ", frames.Where(each => each > 0.01).Select(each => each.ToString("0.00")))}");
            worst.Add((what, frames.Max()));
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
