using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        [TestCase(160, 56, 22, 22)]
        [TestCase(48, 48, 40, 24)]
        [TestCase(62, 32, 13, 13)]
        public void FocusRingKeepsItsGapAtTheEdgeAndCorner(float wide, float high, float requested, float drawn)
        {
            var size = new Vector2(wide, high);
            var corners = ClayFace.DrawnCorners(size, Vector4.one * requested);
            Assert.AreEqual(Vector4.one * drawn, corners);
            foreach (var offset in new[] { FocusRing.Gap, FocusRing.Gap + FocusRing.Width })
            {
                var (bounds, round) = FocusRing.Parallel(size, corners, offset);
                Assert.AreEqual(offset, -bounds.xMin);
                Assert.AreEqual(offset, -bounds.yMin);
                Assert.AreEqual(offset, bounds.xMax - wide);
                Assert.AreEqual(offset, bounds.yMax - high);
                Assert.AreEqual(Vector4.one * offset, round - corners);
                Assert.AreEqual(drawn, bounds.xMin + round.x, "The top-left arc stays concentric.");
                Assert.AreEqual(wide - drawn, bounds.xMax - round.y, "The top-right arc stays concentric.");
                Assert.AreEqual(high - drawn, bounds.yMax - round.z, "The bottom-right arc stays concentric.");
                Assert.AreEqual(drawn, bounds.xMin + round.w, "The bottom-left arc stays concentric.");
            }
        }

        [UnityTest]
        public IEnumerator Yard_ItsSurfacesAreClay()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Within(60, () => _yard.Settled);
            yield return AssertClay(_root, "parts", "edit", "tools", "design", "messages", "news", "launch-panel", "ask-box", "ship-name", "tag", "name-tip", "design-built-in");
        }

        [UnityTest]
        public IEnumerator Flight_ItsSurfacesAreClay()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return ShowPage("details");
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
            // On a busy machine the lump is longer on its way.
            yield return Within(5, () => !_flight.Q("speed-1").ClassListContains("under-lump") && _flight.Q("speed-20").ClassListContains("under-lump"));
            Assert.AreEqual(pictures + (Wide() == wide ? 0 : 1), FacePictures.CountOf(face), $"Pictures of the lump, which was {wide} and is {Wide()} pixels wide");
            foreach (var (name, colour) in new[] { ("speed-1", "groove-dent-light"), ("speed-20", "dent-light"), ("ship-toggle", "dent-light") })
            {
                ClayTouch.Tint(_flight.Q(name));
                Assert.AreEqual(PaletteTests.Named(colour), (Color32)ClayTouch.Soft.DentLight, $"The hollow of a press on {name}");
            }
            // It comes to the row later than the screen.
            Assert.IsNotNull(ClayFaces.Colour(ShipTiles()[0]), "The tile of the ship");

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

        // The buttons above the cards are drawn after them, but the keys still go from the bench to them and then to the cards.
        [UnityTest]
        public IEnumerator TheKeysGoFromTheBenchToTheButtonsAboveTheCards()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Within(60, () => _yard.Settled);
            try
            {
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Open("parts");
                var space = _root.Q("space");
                var order = new[] { space, _root.Q("parts-toggle"), _root.Q("parts-filter"), _root.Q("parts-count"), _root.Q("modules").Query<Button>().First() };
                space.Focus();
                for (var i = 1; i < order.Length; i++)
                {
                    yield return Tab(NavigationMoveEvent.Direction.Next, order[i]);
                }
                for (var i = order.Length - 2; i >= 0; i--)
                {
                    yield return Tab(NavigationMoveEvent.Direction.Previous, order[i]);
                }
                // Round the end and back.
                yield return Tab(NavigationMoveEvent.Direction.Previous, null);
                Assert.IsFalse(order.Contains(_root.focusController.focusedElement), "The last button of the yard");
                yield return Tab(NavigationMoveEvent.Direction.Next, space);
            }
            finally
            {
                LeavePhone(null);
            }

            IEnumerator Tab(NavigationMoveEvent.Direction way, VisualElement to)
            {
                var from = (VisualElement)_root.focusController.focusedElement;
                Navigate(_root, way);
                yield return null;
                var now = _root.focusController.focusedElement as VisualElement;
                Assert.IsNotNull(now, $"{way} from {from.name}");
                Assert.IsTrue(to == null || now == to, $"{way} from {from.name}: {now.name} in place of {to?.name}");
            }
        }

        // From the shut button to the open one and back, nothing is seen outside its round shape, and what leaves it is easy to see on
        // its new colour. The middle of the turn is set by hand, as a frame cannot be held.
        [UnityTest]
        public IEnumerator ASignStaysInsideItsButtonWhileItTurns()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            HoldBattery(Ship(World));
            // The fleet comes with the first sale.
            SetSale(Ship(World));
            yield return Within(5, () => Shown(_flight.Q("fleet-toggle")));
            _root = _flight;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var camera = Camera.main;
            _ends.Clear();
            try
            {
                yield return UseFlightScreen(("Phone", 2402, 1082, 420, 0, 100), resources);
                // The world behind the panels never looks quite the same twice.
                _root.style.backgroundColor = Color.gray;
                yield return Listed(CheckTurns("time-toggle", PanelSize.Icon, PanelSize.Open, PanelSize.Icon));
                yield return Listed(CheckSecondTap(_root.Q<Button>("time-toggle")));
                yield return OpenTime();
                // The map stands still, so that only the signs differ between two frames.
                PressFlight("pause");
                yield return Within(5, () => Shown(_root.Q("time-stopped")));
                yield return Listed(CheckTurns("orbit-toggle", PanelSize.Icon, PanelSize.Open, PanelSize.Icon));
                yield return Listed(CheckTurns("ship-toggle", PanelSize.Icon, PanelSize.Open, PanelSize.Line, PanelSize.Icon));
                yield return Listed(CheckTurns("fleet-toggle", PanelSize.Icon, PanelSize.Open, PanelSize.Icon));
                HoldBattery(Ship(World));
                yield return SetCharge(Ship(World), 0, working: true);
                yield return Within(5, () => Shown(MessageIcon));
                yield return Listed(CheckTurns("message-toggle", PanelSize.Icon, PanelSize.Open, PanelSize.Icon));
                // The money is a document of its own.
                _root.style.backgroundColor = StyleKeyword.Null;
                resources.style.backgroundColor = Color.gray;
                yield return Listed(CheckTurns("money-toggle", PanelSize.Icon, PanelSize.Open, PanelSize.Icon));
            }
            finally
            {
                settings.targetTexture = null;
                camera.targetTexture = null;
                LeavePhone(null);
            }
            Assert.IsEmpty(_ends, "Turns");

            IEnumerator CheckTurns(string name, params PanelSize[] sizes)
            {
                yield return Fold(resources, name, sizes[0]);
                foreach (var size in sizes.Skip(1))
                {
                    yield return Listed(CheckTurn(resources, (Button)Icon(resources, name), size));
                }
            }
        }

        // What fails in these steps is listed with the other faults, so that whatever comes after them is still looked at.
        private IEnumerator Listed(IEnumerator steps)
        {
            var under = new Stack<IEnumerator>();
            under.Push(steps);
            while (under.Count > 0)
            {
                object step;
                try
                {
                    if (!under.Peek().MoveNext())
                    {
                        under.Pop();
                        continue;
                    }
                    step = under.Peek().Current;
                }
                catch (Exception fault)
                {
                    Debug.Log($"CLAY TURN {fault}");
                    Fault(fault.Message.Trim());
                    yield break;
                }
                if (step is IEnumerator deeper)
                {
                    under.Push(deeper);
                }
                else
                {
                    yield return step;
                }
            }
        }

        // How long a sign turns, as IconDrum has it, and how long a tap is seen on its button, in seconds.
        private const float TurnSeconds = 0.32f;
        private const float TapSeconds = 0.5f;

        // Until the button is at rest. One that never comes to rest is found by what is asked afterwards.
        private static bool Moves(VisualElement window, float since)
        {
            var gone = Time.realtimeSinceStartup - since;
            return gone < TapSeconds || gone < 3 && window.ClassListContains("turning");
        }

        private IEnumerator CheckTurn(VisualElement resources, Button icon, PanelSize size)
        {
            var (where, before) = ($"{icon.name} to {size}", SizeOf(icon.parent));
            var window = icon.Q(className: "fold-window");
            var (closed, open) = (icon.Q(className: "closed-face"), icon.Q(className: "open-face"));
            var (tapped, last, frame, longest) = (0f, 0f, 0, 0f);
            yield return Tap();
            // From its open size to a line the button stays mint, and nothing turns.
            if (size == PanelSize.Line)
            {
                for (var until = Time.realtimeSinceStartup + 0.5f; Time.realtimeSinceStartup < until;)
                {
                    yield return null;
                    Assert.AreEqual((0f, 1f), (closed.resolvedStyle.opacity, open.resolvedStyle.opacity), $"{where}: nothing turns");
                    AssertColour(PaletteTests.Named("chosen"), PaletteTests.Face(icon), where);
                }
                Assert.IsFalse(window.ClassListContains("turning"), $"{where}: no window at rest");
                yield break;
            }
            var (turned, weakest) = (0, float.MaxValue);
            var leaving = size == PanelSize.Icon ? open : closed;
            var again = 0;
            while (Moves(window, tapped) || again < 3 && (turned == 0 ? longest >= TurnSeconds : weakest == float.MaxValue))
            {
                if (!Moves(window, tapped))
                {
                    // One frame was as long as the whole turn, or as the part of it that shows the sign that leaves.
                    again++;
                    turned = 0;
                    yield return Fold(resources, icon.name, before);
                    yield return Tap();
                }
                yield return null;
                if (Time.frameCount != frame)
                {
                    var now = Time.realtimeSinceStartup;
                    longest = Mathf.Max(longest, now - last);
                    (frame, last) = (Time.frameCount, now);
                }
                if (closed.style.opacity.value is > 0 and < 1)
                {
                    turned++;
                    Assert.IsTrue(window.ClassListContains("turning"), $"{where}: the window is there for the whole turn");
                    // As long as its middle is on the button. After that only a sliver fades out at the edge.
                    var there = leaving.style.opacity.value;
                    if (turned > 1 && there >= 0.65f)
                    {
                        var face = PaletteTests.Face(icon);
                        var inks = leaving.Query(className: "fold-value").ToList().Append(leaving.Q<TimeSign>()).Where(each => each != null)
                            .Select(words => words.resolvedStyle.color).Append(leaving.Q(className: "fold-picture").resolvedStyle.unityBackgroundImageTintColor);
                        weakest = Mathf.Min(weakest, inks.Min(ink => PaletteTests.Contrast(Color.Lerp(face, ink, there), face)));
                    }
                }
            }
            Assert.Greater(turned, 0, $"{where}: it turns. Looked {again + 1} times, the longest frame of the last took {longest:0.000} s");
            Assert.Less(weakest, float.MaxValue, $"{where}: no frame showed the sign that leaves. Looked {again + 1} times, the longest frame of the last took {longest:0.000} s");
            Assert.GreaterOrEqual(weakest, 3, $"{where}: the sign that leaves");
            Assert.IsFalse(window.ClassListContains("turning"), $"{where}: at rest again");

            var rest = new[] { closed, open }.Select(face => (face, face.style.opacity, face.style.translate, face.style.scale)).ToList();
            // Half a quarter turn to either side, see DrumPose.
            foreach (var (face, side) in new[] { (closed, size == PanelSize.Open ? -1 : 1), (open, size == PanelSize.Open ? 1 : -1) })
            {
                face.style.opacity = 1;
                face.style.translate = new Translate(0, Length.Percent(side * 55 * 0.7071f));
                face.style.scale = new Scale(new Vector3(1, 0.7071f, 1));
            }
            yield return TwoFrames();
            var loose = Around(icon);
            window.AddToClassList("turning");
            yield return TwoFrames();
            var held = Around(icon);
            window.style.visibility = Visibility.Hidden;
            foreach (var part in window.Query().ToList())
            {
                part.style.visibility = Visibility.Hidden;
            }
            yield return TwoFrames();
            var empty = Around(icon);
            foreach (var part in window.Query().ToList())
            {
                part.style.visibility = StyleKeyword.Null;
            }
            window.style.visibility = StyleKeyword.Null;
            window.RemoveFromClassList("turning");
            foreach (var (face, opacity, translate, scale) in rest)
            {
                (face.style.opacity, face.style.translate, face.style.scale) = (opacity, translate, scale);
            }
            var without = ApartOutside(loose, empty, icon).Most;
            var (most, at) = ApartOutside(held, empty, icon);
            Debug.Log($"CLAY TURN {where}: outside the button {most} at {at}, without its window {without}, the leaving sign at least {weakest:0.0} to 1");
            Assert.Greater(without, 20, $"{where}: without its window it would be seen");
            if (most > 2)
            {
                Fault($"{where}: {most} outside the button, {at} from its middle");
            }

            IEnumerator Tap()
            {
                yield return Within(3, () => !window.ClassListContains("turning"));
                (tapped, last, frame, longest) = (Time.realtimeSinceStartup, Time.realtimeSinceStartup, Time.frameCount, 0);
                SpaceJunkyardTests.Submit(icon);
                Assert.AreEqual(size, SizeOf(icon.parent), where);
            }
        }

        // A tap in the middle of a turn turns it back. The window stays for the way back and is gone afterwards.
        private IEnumerator CheckSecondTap(Button icon)
        {
            var (window, closed, size) = (icon.Q(className: "fold-window"), icon.Q(className: "closed-face"), SizeOf(icon.parent));
            SpaceJunkyardTests.Submit(icon);
            yield return Within(1, () => closed.style.opacity.value is > 0.1f and < 0.9f);
            SpaceJunkyardTests.Submit(icon);
            Assert.AreEqual(size, SizeOf(icon.parent), $"{icon.name}: the second tap turns it back");
            var (turned, tapped) = (0, Time.realtimeSinceStartup);
            while (Moves(window, tapped))
            {
                yield return null;
                if (closed.style.opacity.value is > 0 and < 1)
                {
                    turned++;
                    Assert.IsTrue(window.ClassListContains("turning"), $"{icon.name}: the window is there for the whole way back");
                }
            }
            Assert.Greater(turned, 0, $"{icon.name}: it turns back");
            Assert.IsFalse(window.ClassListContains("turning"), $"{icon.name}: no window at rest after two taps");
        }

        // Points around a button that a turning sign could reach.
        private const float Beyond = 6;

        private Color32[,] Around(VisualElement button)
        {
            var area = button.worldBound;
            return Pixels(Rect.MinMaxRect(area.xMin - Beyond, area.yMin - Beyond, area.xMax + Beyond, area.yMax + Beyond));
        }

        // The most that two pictures of Around differ outside the round shape of the button, and where, in points from its middle.
        private (int Most, Vector2 At) ApartOutside(Color32[,] one, Color32[,] other, VisualElement button)
        {
            var scale = _screen.height / _root.panel.visualTree.layout.height;
            var area = button.worldBound;
            var from = new Vector2(Mathf.CeilToInt((area.xMin - Beyond) * scale), Mathf.CeilToInt((area.yMin - Beyond) * scale - 0.01f));
            var round = Mathf.Min(button.resolvedStyle.borderTopLeftRadius, Mathf.Min(area.width, area.height) / 2);
            var (most, at) = (0, Vector2.zero);
            for (var y = 0; y < one.GetLength(1); y++)
            {
                for (var x = 0; x < one.GetLength(0); x++)
                {
                    var off = (from + new Vector2(x + 0.5f, y + 0.5f)) / scale - area.center;
                    var past = new Vector2(Mathf.Abs(off.x), Mathf.Abs(off.y)) - area.size / 2 + Vector2.one * round;
                    // Half a point for the soft pixels of the edge.
                    if (Vector2.Max(past, Vector2.zero).magnitude - round > 0.5f)
                    {
                        var (a, b) = (one[x, y], other[x, y]);
                        var apart = Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
                        (most, at) = apart > most ? (apart, off) : (most, at);
                    }
                }
            }
            return (most, at);
        }

        // The signs of the filter and the bin are drawn by the rule of every other button.
        [UnityTest]
        public IEnumerator Yard_TheFilterAndTheBinHaveSignsLikeEveryButton()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                var (handle, tanks) = (_root.Q("parts-filter"), _root.Q("filter-tanks"));
                foreach (var phone in Phones)
                {
                    yield return UseScreen(phone.Width, phone.Height, phone.Dpi);
                    yield return Open("parts");
                    yield return Seconds(0.4f);
                    Assert.IsNotNull(ClayFaces.Colour(handle.Q<FilterIcon>()), $"{phone.Name}: shut, the funnel is pressed in");
                    Assert.IsTrue(Drawn(handle, "button-ink"), $"{phone.Name}: the shut funnel");
                    Press("parts-filter");
                    yield return Seconds(0.6f);
                    Assert.IsNull(ClayFaces.Colour(handle.Q<FilterIcon>()), $"{phone.Name}: nothing is pressed into a hollow");
                    Assert.IsNotNull(ClayFaces.Colour(tanks.Q<FilterIcon>()), $"{phone.Name}: a kind is pressed in");
                    Assert.IsTrue(Drawn(handle, "sign"), $"{phone.Name}: the open funnel");
                    Assert.IsFalse(Drawn(handle, "button-ink"), $"{phone.Name}: the open funnel is still that of the shut one");
                    Press("parts-filter");
                }
                Assert.AreEqual(_root.Q("reset").resolvedStyle.backgroundPositionX, _root.Q("remove").resolvedStyle.backgroundPositionX, "The bin is in the middle");
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        private bool Drawn(VisualElement place, string colour)
        {
            Color32 ink = PaletteTests.Named(colour);
            return Pixels(place).Cast<Color32>().Count(pixel => Mathf.Abs(pixel.r - ink.r) + Mathf.Abs(pixel.g - ink.g) + Mathf.Abs(pixel.b - ink.b) < 12) > 20;
        }

        // All of them, as each list has reasons of its own.
        private readonly List<string> _ends = new();

        private void Fault(string words)
        {
            _ends.Add(words);
            Debug.Log($"SOFT END {words}");
        }

        // Where a list is cut, its soft end has already covered it, and is no lighter or darker than the panel there.
        [UnityTest]
        public IEnumerator EveryListIsGoneBeforeItIsCut()
        {
            yield return new EnterPlayMode();
            _ends.Clear();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var slide = typeof(ShipyardHud).GetMethod("Slide", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                WriteBrokenShip("part");
                LoadMochi();
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Within(60, () => _yard.Settled);
                yield return Open("parts");
                yield return AssertGone(_root.Q("shelf"), _root.Q("stock"), by => slide.Invoke(Hidden<ShipyardHud>("_hud"), new object[] { by }), "parts");
                yield return Shut("parts");
                yield return AssertGoneOnceOpen(_root.Q("shelf"), () => Press("parts-toggle"), "parts");
                yield return Open("design");
                yield return AssertGone(_root.Q<ScrollView>("details"), "figures", 1.5f);
                yield return Shut("design");
                // Its first use names the button for a moment, over the list.
                yield return Within(5, () => _root.Q("name-tip").resolvedStyle.opacity <= 0);
                yield return AssertGoneOnceOpen(_root.Q("details"), () => Press("design-toggle"), "figures");
                Press("open");
                // One ship does not make the list scroll, so its row is there four times.
                var designs = typeof(ShipyardHud).GetField("_designs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Hidden<ShipyardHud>("_hud"));
                var add = typeof(DesignList).GetMethod("AddRow", BindingFlags.Instance | BindingFlags.NonPublic);
                for (var i = 0; i < 3; i++)
                {
                    add.Invoke(designs, new object[] { ShipFile.Find(_yard.DraftPath, ShipBlueprintTests.Catalog()) });
                }
                yield return AssertGone(_root.Q<ScrollView>("choices"), "designs", 1.5f);
            }
            finally
            {
                LeavePhone(saved);
            }
            yield return InLauncher((menu, _) => AssertLanguagesGone(menu), true);
            yield return AssertStationsGone();
            Assert.IsEmpty(_ends, "Steps of 255");
        }

        // The window of the messages does not cut off their shadow.
        [UnityTest]
        public IEnumerator AMessageHasRoomForItsShadow()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            // Open, it says itself that there is no energy.
            yield return CloseShip();
            var ship = Ship(World);
            HoldBattery(ship);
            SetSale(ship);
            yield return Within(5, () => Lines().Any(each => Mathf.Abs(each.worldBound.xMin - each.parent.worldBound.xMin) < 0.01f && each.parent.layout.height > 48));
            var line = Lines().Single();
            // Until the very end of its way it is cut, with its shadow.
            yield return Within(2, () => !line.Strays);
            yield return LayoutSettles();
            var list = _root.Q<ScrollView>("messages");
            var window = Seen(list, line);
            Assert.AreEqual(list.worldBound.xMin, line.worldBound.xMin, 0.5f, "It stays in its place");
            Assert.AreEqual(list.worldBound.xMax, line.worldBound.xMax, 0.5f, "and is as wide");
            var clay = new FacePaint(ClayFace.Skin.Find("panel"), null, ClayFaces.Colour(line).Value, Color.clear, line.layout.size, 1);
            Assert.GreaterOrEqual(window.xMax - line.worldBound.xMax, clay.Shadow(Vector2.right), "At its right");
            Assert.GreaterOrEqual(window.yMax - line.worldBound.yMax, clay.Shadow(Vector2.up), "Below it");
            Assert.GreaterOrEqual(line.worldBound.yMin - window.yMin, clay.Shadow(Vector2.down), "Above it");
            Assert.GreaterOrEqual(line.worldBound.xMin - window.xMin, clay.Shadow(Vector2.left), "At its left");

            // On its way it ends before its icon and at its own place, also beside one that stays and keeps its shadow.
            line.Leave(MessageEnd.SentAway);
            yield return AssertCutWhileItMoves(list, line, null, "Out alone");
            SetSale(ship, 2);
            yield return SetCharge(ship, 0, working: true);
            yield return Within(5, () => Lines().Count == 2);
            yield return Arrive();
            var other = Lines()[1];
            line.Leave(MessageEnd.SentAway);
            yield return AssertCutWhileItMoves(list, line, other, "Out above another");
            SetSale(ship, 3);
            yield return Within(5, () => line.Strays);
            yield return AssertCutWhileItMoves(list, line, other, "In above another");
            other.Leave(MessageEnd.SentAway);
            yield return AssertCutWhileItMoves(list, other, line, "Out below another");
            Assert.IsTrue(line.Shown);
        }

        private static IEnumerator AssertCutWhileItMoves(ScrollView list, PopUp line, PopUp other, string way)
        {
            var frames = 0;
            yield return null;
            while (line.Strays)
            {
                frames++;
                var seen = Seen(list, line);
                Assert.GreaterOrEqual(seen.xMin, list.worldBound.xMin - 0.5f, $"{way}: under its icon");
                Assert.GreaterOrEqual(seen.yMin, line.parent.worldBound.yMin - 0.5f, $"{way}: above its place");
                Assert.IsTrue(other == null || Seen(list, other).xMin < other.worldBound.xMin - 1, $"{way}: the other one lost its shadow");
                yield return null;
            }
            Assert.Greater(frames, 0, $"{way}: it was never on its way");
            yield return LayoutSettles();
        }

        // What the list and its own place let through of a line.
        private static Rect Seen(ScrollView list, PopUp line)
        {
            var window = list.contentViewport.worldBound;
            var place = line.parent.ClassListContains("cut") ? line.parent.worldBound : window;
            return Rect.MinMaxRect(Mathf.Max(window.xMin, place.xMin), Mathf.Max(window.yMin, place.yMin),
                Mathf.Min(window.xMax, place.xMax), Mathf.Min(window.yMax, place.yMax));
        }

        // A list that scrolls ends at the round corners of its panel, and so does its soft end, which has the shadow of the panel in it.
        [UnityTest]
        public IEnumerator NothingOfAListLiesOutsideTheCurveOfItsPanel()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            HoldBattery(Ship(World));
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            World.World.GetExistingSystemManaged<SalvageHudSystem>().RequestPause(true);
            try
            {
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Fold(null, "orbit-toggle", PanelSize.Open);
                SpaceJunkyardTests.Submit(_root.Q<Button>(className: "map-to-stations"));
                yield return FadesSettle();
                yield return AssertCurve(_root.Q("orbit-panel"), _root.Q<ScrollView>(className: "map-station-rows"));
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // The rim is half clear, and the soft end lays the same clay on it once more. A sign that shines through makes 100. In steps of 255.
        private const int MostOnTheRim = 20;
        private const int MostOutside = 2;

        // Beside the round corners at the bottom of a panel it looks the same with the list as without it.
        private IEnumerator AssertCurve(VisualElement panel, ScrollView list)
        {
            Assert.IsTrue(list.Q("fade-bottom").ClassListContains("shown"), "It goes on below");
            var (edge, round) = (panel.worldBound, panel.resolvedStyle.borderBottomLeftRadius);
            var corners = new[] { edge.xMin, edge.xMax - round }.Select(x => new Rect(x, edge.yMax - round, round, round)).ToArray();
            var with = corners.Select(corner => Pixels(corner)).ToArray();
            list.style.visibility = Visibility.Hidden;
            yield return Seconds(0.2f);
            var without = corners.Select(corner => Pixels(corner)).ToArray();
            list.style.visibility = StyleKeyword.Null;
            for (var i = 0; i < corners.Length; i++)
            {
                var high = with[i].GetLength(1);
                foreach (var (from, to, limit) in new[] { (high - 1, high + 1.5f, MostOnTheRim), (high + 1.5f, 2f * high, MostOutside) })
                {
                    var (most, where) = Furthest(with[i], without[i], i == 0, from, to);
                    Assert.LessOrEqual(most, limit, $"Steps of 255 at the {(i == 0 ? "left" : "right")}, {from} from the middle of the curve: {where}");
                }
            }
        }

        // The largest difference of a colour between these distances from the middle of a round corner at the bottom.
        private static (int Most, string Where) Furthest(Color32[,] one, Color32[,] other, bool left, float from, float to)
        {
            var (most, where) = (0, "");
            for (var x = 0; x < one.GetLength(0); x++)
            {
                for (var y = 0; y < one.GetLength(1); y++)
                {
                    var away = new Vector2(left ? one.GetLength(0) - x : x, y).magnitude;
                    var (a, b) = (one[x, y], other[x, y]);
                    var apart = Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
                    if (away > from && away <= to && apart > most)
                    {
                        (most, where) = (apart, $"{a} instead of {b} at {x}, {y}");
                    }
                }
            }
            return (most, where);
        }

        // The list of an order, over the panel of the ship. The time stands still, so its figures do too.
        private IEnumerator AssertStationsGone()
        {
            yield return LaunchMochi();
            _root = _flight;
            HoldBattery(Ship(World));
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            World.World.GetExistingSystemManaged<SalvageHudSystem>().RequestPause(true);
            try
            {
                UiSize.Choose(100);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[2].Width, Phones[2].Height, Phones[2].Dpi);
                PressFlight("collect");
                yield return Seconds(0.5f);
                yield return AssertGone(_root.Q<ScrollView>(className: "station-rows"), "stations", 1.5f);
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        private IEnumerator AssertGone(ScrollView list, string what, float near = 4)
        {
            return AssertGone(list, list.contentContainer, by => list.scrollOffset += new Vector2(0, by), what, near);
        }

        // Near is so few points from an end that a soft end is still short there. The keys, whose frame would lie over it, are elsewhere.
        private IEnumerator AssertGone(VisualElement list, VisualElement content, Action<float> scroll, string what, float near = 4)
        {
            (_root.focusController.focusedElement as VisualElement)?.Blur();
            yield return Seconds(0.5f);
            var room = Reach(content) - list.layout.height;
            Assert.Greater(room, 4, $"{what}: it scrolls");
            var fades = new[] { list.Q("fade-top"), list.Q("fade-bottom") };
            var rows = Mathf.FloorToInt(2 * _screen.height / _root.panel.visualTree.layout.height);
            var covered = 0;
            // Close to both ends and between them. Between two rows there may be nothing to cover.
            var steps = new[] { near, room / 4 - near, room / 4, room / 4, room / 4 - near };
            for (var stop = 0; stop < steps.Length; stop++)
            {
                scroll(steps[stop]);
                yield return TwoFrames();
                var first = fades.Select(Pixels).ToArray();
                yield return FadesSettle();
                Assert.IsTrue(fades.All(fade => fade.ClassListContains("shown")), $"{what}: it goes on at both ends");
                var seen = fades.Select(Pixels).ToArray();
                content.style.visibility = Visibility.Hidden;
                yield return Seconds(0.2f);
                var strip = fades.Select(Pixels).ToArray();
                Array.ForEach(fades, fade => fade.style.visibility = Visibility.Hidden);
                yield return Seconds(0.2f);
                var bare = fades.Select(Pixels).ToArray();
                Array.ForEach(fades, fade => fade.style.visibility = StyleKeyword.Null);
                content.style.visibility = StyleKeyword.Null;
                for (var end = 0; end < 2; end++)
                {
                    var (where, high) = ($"{what}, {fades[end].name}, stop {stop}", bare[end].GetLength(1));
                    var alone = Apart(strip[end], bare[end], 0, high);
                    var left = Apart(seen[end], bare[end], end == 0 ? 0 : high - rows, end == 0 ? rows : high);
                    var early = Apart(first[end], bare[end], end == 0 ? 0 : high - rows, end == 0 ? rows : high);
                    if (alone > 2 || left > 2 || early > 2)
                    {
                        Fault($"{where}: the strip on the bare panel {alone}, left of the list at the cut {left}, right after scrolling {early}");
                    }
                    covered = Mathf.Max(covered, Apart(seen[end], bare[end], 0, high));
                }
            }
            Assert.Greater(covered, 20, $"{what}: there was something to cover");
        }

        // A list that comes into sight, wherever it then is, covers its cuts as soon as it is seen.
        private IEnumerator AssertGoneOnceOpen(VisualElement list, Action open, string what)
        {
            Assert.IsFalse(Shown(list), $"{what}: folded");
            open();
            yield return Within(2, () => _root.Q(className: PanelSlide.Moving) == null);
            yield return TwoFrames();
            var fades = new[] { list.Q("fade-top"), list.Q("fade-bottom") };
            var rows = Mathf.FloorToInt(2 * _screen.height / _root.panel.visualTree.layout.height);
            var first = fades.Select(Pixels).ToArray();
            yield return FadesSettle();
            Assert.IsTrue(fades[1].ClassListContains("shown"), $"{what}: it goes on below");
            for (var end = 0; end < 2; end++)
            {
                var (last, high) = (Pixels(fades[end]), first[end].GetLength(1));
                var early = Apart(first[end], last, end == 0 ? 0 : high - rows, end == 0 ? rows : high);
                if (early > 2)
                {
                    Fault($"{what}, {fades[end].name}, just opened: {early} from what it comes to at the cut");
                }
            }
        }

        // They open with the chosen one in the middle, so there are more above it and below.
        private IEnumerator AssertLanguagesGone(VisualElement menu)
        {
            var list = menu.Q<ScrollView>("choices");
            yield return AssertGone(list, "languages");
            var entries = Entries(list);
            SpaceJunkyardTests.Submit(entries[entries.Count / 2]);
            yield return Seconds(0.5f);
            yield return AssertGoneOnceOpen(list, () => SpaceJunkyardTests.Submit(menu.Q<Button>("language-choice")), "languages");
            Assert.IsTrue(list.Q("fade-top").ClassListContains("shown") && list.Q("fade-bottom").ClassListContains("shown"), "Opened in the middle");
        }

        // The player's own, however often the test goes on in between: what was changed now has been drawn.
        private static IEnumerator TwoFrames()
        {
            var until = Time.frameCount + 2;
            while (Time.frameCount < until)
            {
                yield return null;
            }
        }

        // The largest difference of a colour in these rows.
        private static int Apart(Color32[,] one, Color32[,] other, int from, int to)
        {
            var most = 0;
            for (var y = from; y < to; y++)
            {
                for (var x = 0; x < one.GetLength(0); x++)
                {
                    var (a, b) = (one[x, y], other[x, y]);
                    most = Mathf.Max(most, Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b))));
                }
            }
            return most;
        }

        // Whole pixels of the screen, the top row first.
        private Color32[,] Pixels(VisualElement element)
        {
            return Pixels(element.worldBound);
        }

        private Color32[,] Pixels(Rect area)
        {
            var scale = _screen.height / _root.panel.visualTree.layout.height;
            var (left, top) = (Mathf.CeilToInt(area.xMin * scale), Mathf.CeilToInt(area.yMin * scale - 0.01f));
            var (wide, high) = (Mathf.FloorToInt(area.xMax * scale) - left, Mathf.FloorToInt(area.yMax * scale + 0.01f) - top);
            var picture = new Texture2D(wide, high, TextureFormat.RGB24, false);
            var active = RenderTexture.active;
            RenderTexture.active = _screen;
            picture.ReadPixels(new Rect(left, _screen.height - top - high, wide, high), 0, 0);
            RenderTexture.active = active;
            var all = picture.GetPixels32();
            UnityEngine.Object.Destroy(picture);
            var pixels = new Color32[wide, high];
            for (var i = 0; i < all.Length; i++)
            {
                pixels[i % wide, high - 1 - i / wide] = all[i];
            }
            return pixels;
        }

        // What faces may take of the main thread, in milliseconds: once when a panel opens, and in each frame from then on. Only for a
        // run that asks for times. The work is counted in every run.
        private const double MostToOpen = 2;
        private const double MostToGoOn = 1;
        // Runs in the frame that opens a panel, before anything of it is laid out or drawn.
        private static readonly ProfilerMarker OpeningFrame = new("Clay opening");

        // The wait for the jobs, the textures and the way to the graphics chip included.
        [UnityTest]
        public IEnumerator NewFacesLeaveAFrameItsTime()
        {
            yield return new EnterPlayMode();
            var slow = new List<string>();
            yield return OpenMenu();
            yield return Watch(slow, "Settings", () => SpaceJunkyardTests.Submit(_root.Q<Button>("settings")));
            AssertWork("Settings", 7);
            yield return OpenYard();
            LoadMochi();
            yield return Within(60, () => _yard.Settled);
            yield return UseScreen(2402, 1082, 420);
            yield return Shut("parts");
            // Another number of pixels to a point, so that no picture from before fits, with the tray folded.
            yield return UseScreen(2340, 1080, 440);
            yield return Watch(slow, "Parts", () => Press("parts-toggle"));
            AssertWork("Parts", 5);
            yield return Watch(slow, "Designs", () => Press("open"));
            AssertWork("Designs", 1);
            LeavePhone(null);
            AssertQuick(slow);
        }

        [UnityTest]
        public IEnumerator NewFacesOfTheFlightLeaveAFrameItsTime()
        {
            yield return new EnterPlayMode();
            var slow = new List<string>();
            Preferences.Store.SetInt("SpaceJunkyard.Panel.Fleet.compact", 0);
            yield return LaunchMochi();
            _root = _flight;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            try
            {
                yield return UseFlightScreen(("Phone", 2402, 1082, 420, 0, 100), GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement);
                yield return Watch(slow, "Fleet", () => PressFlight("fleet-toggle"));
                // All of them were painted while it was folded.
                AssertWork("Fleet", 0);
            }
            finally
            {
                settings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
            AssertQuick(slow);
        }

        // The money for one more ship comes with the first sale, and nobody has seen a tile before.
        [UnityTest]
        public IEnumerator TheFirstOfferOfTheFleetIsThereAtOnce()
        {
            yield return new EnterPlayMode();
            var slow = new List<string>();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            SetCash(0);
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            try
            {
                yield return UseFlightScreen(("Desktop", 1600, 900, 96, 0, 100), GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement);
                var tile = _root.Q<Button>("again");
                yield return Seconds(1);
                Assert.IsNull(ClayFaces.Colour(tile), "Without the money it has no clay");
                Assert.IsFalse(Shown(tile), "Nobody has seen it");
                yield return Watch(slow, "First offer", () =>
                {
                    SetSale(ship);
                    SetCash(2000);
                }, 2, false);
                Assert.IsTrue(Shown(tile) && tile.enabledSelf, "One more can be bought");
                Assert.IsNotNull(ClayFaces.Colour(tile));
                // Two tiles, and their signs twice: 16 points are 23 or 24 pixels here, depending on where a sign lies.
                AssertWork("First offer", 4);
                Assert.AreEqual(0, _flat, "Frames in which a tile or anything else was flat");

                // A look that nothing on this screen has asked for before.
                var cold = Cold();
                yield return Watch(slow, "A cold face", () =>
                {
                    _root.Add(cold);
                    ClayFaces.Dress(cold);
                }, 0.6, false);
                Assert.IsTrue(ClayFaces.IsReady(cold));
                AssertWork("A cold face", 1);
            }
            finally
            {
                settings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
            AssertQuick(slow);
        }

        private static void AssertQuick(List<string> slow)
        {
            MachineTime.Check(slow, $"The main thread has at most {MostToOpen} ms for faces in the first frame of an opening and {MostToGoOn} ms in every other");
        }

        // What was watched last painted no more faces than it needs, laid none of them twice in a frame and left none plain for long.
        private void AssertWork(string what, int faces)
        {
            Assert.LessOrEqual(_painted, faces, $"{what}: faces painted");
            Assert.LessOrEqual(_flat, FacePictures.MostFlat, $"{what}: frames in which the plain colour was seen");
            // Faces that were ready before need not be laid again.
            if (faces > 0)
            {
                Assert.Greater(_laid, 0, $"{what}: faces laid in one frame");
            }
            Assert.LessOrEqual(_laid, _faces, $"{what}: faces laid in one frame, of all there are");
        }

        // Those of folded panels too.
        private static int Faces()
        {
            return UnityEngine.Object.FindObjectsByType<UIDocument>().Select(document => document.rootVisualElement?.panel?.visualTree)
                .Where(tree => tree != null).Distinct().Sum(tree => tree.Query().Where(each => ClayFaces.Colour(each) != null).ToList().Count);
        }

        // The most frames in which one face in sight had only its plain colour, when it was last watched.
        private int _flat;
        // New faces then, the most that were laid in one frame, and how many there were in the end.
        private int _painted;
        private long _laid;
        private int _faces;

        // Adds every frame that takes more than it may.
        private IEnumerator Watch(List<string> slow, string what, Action open, double seconds = 0.6, bool opens = true)
        {
            yield return Seconds(1);
            var parts = new[] { "painting", "moving to the page", "mesh" };
            var recorders = new[] { "Clay faces", "Clay faces: painting", "Clay faces: moving", "Clay faces: mesh", "Clay opening" }
                .Select(name => ProfilerRecorder.StartNew(ProfilerCategory.Scripts, name, 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame)).ToArray();
            var (pictures, frames) = (FacePictures.Count, new List<double[]>());
            var flat = new Dictionary<VisualElement, int>();
            (_flat, _laid) = (0, 0);
            if (opens)
            {
                _root.schedule.Execute(() =>
                {
                    using var _ = OpeningFrame.Auto();
                    System.Threading.Thread.SpinWait(100);
                });
            }
            open();
            var (until, last) = (Time.realtimeSinceStartupAsDouble + seconds, Time.frameCount);
            while (Time.realtimeSinceStartupAsDouble < until)
            {
                yield return null;
                // The test may go on more often than the player. Each frame counts once.
                if (Time.frameCount == last)
                {
                    continue;
                }
                Assert.AreEqual(last + 1, Time.frameCount, $"{what}: a frame was missed");
                last = Time.frameCount;
                // In nanoseconds, of the frame before, so from the press on.
                frames.Add(recorders.Select(each => each.LastValue / 1e6).ToArray());
                var laid = recorders[3];
                _laid = Math.Max(_laid, laid.Count > 0 ? laid.GetSample(laid.Count - 1).Count : 0);
                foreach (var each in _root.Query().Where(each => ClayFaces.IsFlat(each) && Shown(each)).ToList())
                {
                    flat[each] = flat.GetValueOrDefault(each) + 1;
                    _flat = Mathf.Max(_flat, flat[each]);
                }
            }
            Array.ForEach(recorders, each => each.Dispose());
            var opening = frames.FindIndex(each => each[^1] > 0);
            for (var i = 0; i < frames.Count; i++)
            {
                var most = i == opening ? MostToOpen : MostToGoOn;
                var words = $"{what}, frame {i + 1}{(i == opening ? ", the opening" : "")}: {frames[i][0]:0.00} ms (" + string.Join(", ", parts.Select((part, at) => $"{part} {frames[i][at + 1]:0.00}")) + ")";
                if (frames[i][0] > 0.05)
                {
                    Debug.Log($"CLAY COST {words}");
                }
                if (frames[i][0] > most)
                {
                    slow.Add(words);
                }
            }
            (_painted, _faces) = (FacePictures.Count - pictures, Faces());
            Debug.Log($"CLAY COST {what}: {_painted} new faces, {frames.Count(each => each[0] > 0)} frames with faces of {frames.Count}, plain for at most {_flat}, at most {_laid} of {_faces} laid in one");
            Assert.IsTrue(frames.Any(each => each[0] > 0), $"{what}: nothing was measured");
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
