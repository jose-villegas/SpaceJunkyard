using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator TheOpenMapRefitsTheNumbersOfARoundOrbitWhenResized()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit(false);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var panel = commands.visualTreeAsset.Instantiate().Q("orbit-panel");
            panel.style.display = DisplayStyle.Flex;
            panel.AddToClassList("open");
            _root.Q<SafeArea>().Add(panel);
            ClayFaces.Dress(panel);
            using var map = new OrbitMap(panel);
            try
            {
                yield return UseFlightScreen(("Desktop", 1600, 900, 96, 0, 100), resources);
                map.Paint(OrbitColors.Read(_root.customStyle));
                map.Translate(LocalizerHost.Current);
                var trip = MapTrip(7924.2);
                var prediction = new TripPrediction();
                var exposure = new OrbitExposure();
                prediction.Update(trip);
                exposure.Begin(new OrbitShape(144, 0.0001), default, 0);
                map.Show(trip.Orbit, trip.Flight, prediction, exposure, true);
                var tracks = panel.Q("tracks");
                yield return Within(3, () => tracks.ClassListContains("round") && panel.Q("pe").resolvedStyle.opacity == 1);
                var desktop = Field<MapApsis>(map, "_near").Seat;
                yield return UseFlightScreen(("Small Android", 1280, 720, 320, 0, 130), resources);
                yield return Within(3, () =>
                    !Field<MapApsis>(map, "_near").Moving && !Field<MapApsis>(map, "_far").Moving);
                Assert.IsTrue(panel.ClassListContains("open") && tracks.ClassListContains("round"));
                Assert.AreNotEqual(desktop, Field<MapApsis>(map, "_near").Seat);
                foreach (var name in new[] { "pe", "ap" })
                {
                    var end = panel.Q(name);
                    Assert.IsTrue(Inside(tracks.worldBound, end.worldBound), $"{name}: {end.worldBound} outside {tracks.worldBound}");
                    Assert.AreEqual(0, end.Q(className: "bead").resolvedStyle.opacity);
                }
            }
            finally
            {
                panel.RemoveFromHierarchy();
                LeaveFlightScreen(commands.panelSettings, null);
            }
        }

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
            ClayFaces.Dress(panel);
            using var map = new OrbitMap(panel);
            try
            {
                yield return UseFlightScreen(("Small Android", 1280, 720, 320, 0, 130), resources);
                var colors = OrbitColors.Read(_root.customStyle);
                Assert.AreEqual(PaletteTests.Named("bead-tip"), (Color32)colors.BeadTip);
                Assert.AreEqual(PaletteTests.Named("bead-shadow"), (Color32)colors.BeadShadow);
                map.Paint(colors);
                using (var pen = new Painter2D())
                {
                    var pe = panel.Q<FloatingLabel>("pe");
                    var centre = new Vector2(30, 30);
                    var unit = pe.Q(className: "bead").layout.height / 21;
                    pen.lineWidth = 5;
                    pe.Point(pen, centre, centre + Vector2.down * (16 * unit), colors);
                    Assert.AreEqual(5, pen.lineWidth, "A nearby mark needs only the tip");
                    Assert.AreEqual(PaletteTests.Named("bead-tip"), (Color32)pen.fillColor);
                    pe.Point(pen, centre, centre + Vector2.down * (18 * unit), colors);
                    Assert.AreEqual(LabelPointerInk.InkWidth, pen.lineWidth);
                    Assert.AreEqual(PaletteTests.Named("text"), (Color32)pen.strokeColor);
                    Assert.AreEqual(PaletteTests.Named("bead-tip"), (Color32)pen.fillColor);
                }
                var tracks = panel.Q("tracks");
                Assert.AreEqual(44, tracks.layout.height, 1);
                map.Destination = "Aster";
                Assert.AreEqual(206, panel.layout.width, 1);
                Assert.AreEqual(120, panel.layout.height, 1);
                var trip = MapTrip(7924.2);
                var prediction = new TripPrediction();
                var exposure = new OrbitExposure();
                foreach (var language in text.Languages)
                {
                    text.Use(language);
                    map.Translate(text);
                    prediction.Update(trip);
                    exposure.Begin(new OrbitShape(26), default, 0);
                    map.Show(trip.Orbit, trip.Flight, prediction, exposure, true);
                    Assert.AreEqual(26.0.ToString("0.0", language.Culture), Figures(panel.Q("pe")));
                    exposure.Begin(new OrbitShape(144, 0.0001), default, 0);
                    map.Show(trip.Orbit, trip.Flight, prediction, exposure, true);
                    yield return null;
                    yield return null;
                    CheckFit(panel, language.Code);
                    if (language.Code == "de")
                    {
                        yield return CheckJoinedNote(panel, text);
                    }
                    var pe = text.Format("map.pe", "p", 144.0);
                    var ap = text.Format("map.ap", "a", 144.0);
                    Assert.AreEqual($"{pe} · {ap}", map.RadiiName);
                    var arrival = text.Format("map.arrival", "m", 132, "s", 5);
                    Assert.AreEqual($"Aster, {arrival}", map.FoldedName);
                    Assert.AreEqual($"{text.Get("hud.map")}, {text.Get("hud.orbit")}", map.ToggleName);
                    var ignition = text.Format("map.ignition", "m", prediction.BurnSeconds / 60, "s", prediction.BurnSeconds % 60);
                    Assert.AreEqual($"{ignition}, {arrival}", map.ArrivalName);
                    Assert.AreEqual("132:05", Figures(panel.Q("map-clock")));
                    foreach (var end in new[] { "pe", "ap" })
                    {
                        Assert.IsTrue(panel.Q(end).ClassListContains("shown"), "The numbers stay without their beads");
                        Assert.AreEqual(0, panel.Q(end).Q(className: "bead").resolvedStyle.opacity);
                    }
                    Assert.IsTrue(Shown(panel.Q("map-burn")));
                    Assert.IsTrue(Shown(panel.Q("map-clock").Q(className: "prefix")));
                    CheckMapTimes(panel);
                    var number = 144.0.ToString("0.0", language.Culture);
                    Assert.AreEqual(number, Figures(panel.Q("pe")));
                    Assert.AreEqual(number, Figures(panel.Q("ap")));
                    CheckSeparator(panel.Q("pe"));
                    CheckSeparator(panel.Q("map-clock"));
                }
                yield return CheckChangingMap(panel, map, exposure, prediction);
                yield return TwoFrames();
                CheckMapMargin(tracks);
                var clock = panel.Q("map-clock");
                var fuel = clock.Q<OrbitBead>(className: "prefix");
                var timer = clock.Q<OrbitBead>(className: "numbered");
                Assert.AreEqual(LabelSign.Fuel, fuel.Sign);
                Assert.AreEqual(LabelSign.Timer, timer.Sign);
                Assert.IsTrue(Drawn(fuel, "bead-ink") && Drawn(timer, "bead-ink"));
                yield return CheckReopening(panel);
                yield return CheckMapPresence(panel, map, exposure);
                yield return CheckSingleEnds(panel, map, exposure, text);
                yield return CheckFirstFigures(panel, map, exposure);
                var wait = TripPredictionTests.Plan(preparation: 610000);
                prediction.Update(wait);
                map.Show(wait.Orbit, wait.Flight, prediction, exposure, true);
                yield return LayoutSettles();
                var digits = panel.Q<FloatingLabel>("map-burn");
                Assert.IsTrue(Shown(digits) && !Shown(digits.First));
                var hit = new LabelHit(digits.worldBound.center);
                map.Offer(ref hit);
                Assert.AreSame(digits, hit.Source);
                Assert.AreSame(digits, hit.Face);
                Assert.AreEqual(LabelSign.Flame, hit.First);
                // Sample between ticks: advancing through a long wait can land just above a whole second.
                var braking = MapTrip(-1.5);
                prediction.Update(braking);
                map.Show(braking.Orbit, braking.Flight, prediction, exposure, true);
                Assert.IsFalse(panel.Q("arrival").ClassListContains("flying"), "The meeting has passed, though the engine is still on");
                Assert.AreEqual("0:03", Figures(panel.Q("map-burn")));
                Assert.AreEqual(text.Get("yard.burn") + " 0:03", map.ArrivalName);
                Assert.AreEqual("", map.FoldedName);
                var preparation = TripPredictionTests.Plan(44, 44);
                prediction.Update(preparation);
                map.Show(preparation.Orbit, preparation.Flight, prediction, exposure, true);
                yield return LayoutSettles();
                Assert.IsFalse(prediction.Bars);
                Assert.IsTrue(Shown(panel.Q("map-burn")));
                Assert.AreEqual("0:08", Figures(panel.Q("map-burn")));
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

        [UnityTest]
        public IEnumerator FastForwardKeepsTheColonAndSecondsStillAcrossOneHundredMinutes()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            yield return PauseOnTheWay(bridge);
            var ship = bridge.Selected;
            var orbit = World.GetComponentData<Orbiter>(ship);
            var mass = World.GetComponentData<Orbitable>(World.GetComponentData<OrbiterPoint>(ship).Body).Mass;
            var anchor = World.GetComponentData<Collector>(ship).Target;
            var target = World.GetComponentData<GarbagePatch>(anchor).PocketOrbit(World.GetComponentData<Orbiter>(anchor));
            var flight = OrbitTransfer.Plan(orbit, target, mass, preparation: 6500);
            AdvanceToMeeting(bridge, flight, 5999.5);
            var clock = _root.Q("map-clock");
            yield return TestClock.Trip(5, () => Shown(clock) && Figures(clock) == "100:00");
            yield return LayoutSettles();
            var fields = new[] { "bead", "whole", "separator", "fraction" };
            var before = System.Array.ConvertAll(fields, key => clock.Q(className: key).worldBound);
            var changes = 0;
            foreach (var key in fields)
            {
                clock.Q(className: key).RegisterCallback<GeometryChangedEvent>(_ => changes++);
            }
            try
            {
                // One game second per frame. Stop at the first new reading, even if the runner misses a frame.
                TestClock.Hold(1f / 120);
                yield return null;
                bridge.Updated += StopAfterStep;
                bridge.RequestSpeed(120);
                yield return Within(5, () => bridge.Speed == 120 && bridge.Paused);
                Assert.AreEqual("99:59", Figures(clock));
                CollectionAssert.AreEqual(before, System.Array.ConvertAll(fields, key => clock.Q(className: key).worldBound));
                Assert.Zero(changes);
            }
            finally
            {
                bridge.Updated -= StopAfterStep;
                TestClock.Release();
                bridge.RequestSpeed(1);
            }

            void StopAfterStep()
            {
                if (bridge.Speed == 120 && !bridge.Paused)
                {
                    bridge.RequestPause(true);
                }
            }
        }

        [UnityTest]
        public IEnumerator LeaveFlightAsTheApsidesFadeInAndTheNumbersRoll()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            yield return Within(60, () => bridge.Can(OrderAction.Collect) && Shown(_root.Q("ap")));
            yield return LayoutSettles();
            var row = _root.Q("ap");
            var mark = row.Q(className: "bead");
            var capture = Time.captureDeltaTime;
            var failures = new List<string>();
            // Hold the scene switch until both animations are running, even on a slow first load.
            var load = SceneManager.LoadSceneAsync(SceneNames.Shipyard, LoadSceneMode.Single);
            load.allowSceneActivation = false;
            try
            {
                yield return Within(60, () => load.progress >= 0.9f);
                Time.captureDeltaTime = 0.02f;
                var fading = false;
                var caughtBoth = false;
                mark.RegisterCallback<TransitionStartEvent>(_ =>
                {
                    fading = true;
                    if (!load.allowSceneActivation)
                    {
                        Application.logMessageReceived += RecordFailure;
                        load.allowSceneActivation = true;
                    }
                });
                mark.RegisterCallback<TransitionEndEvent>(_ => fading = false);
                mark.RegisterCallback<DetachFromPanelEvent>(_ => caughtBoth = fading && Rolling(row));
                var ship = bridge.Selected;
                var orbit = World.GetComponentData<Orbiter>(ship);
                var mass = World.GetComponentData<Orbitable>(World.GetComponentData<OrbiterPoint>(ship).Body).Mass;
                var flight = OrbitTransfer.Plan(orbit, new Orbiter(44, 1.48), mass);
                flight.Advance(ref orbit, mass, flight.UntilBurn + 4);
                World.SetComponentData(ship, orbit);
                World.SetComponentData(ship, flight);
                yield return Within(5, () => load.allowSceneActivation);
                yield return Within(60, () => load.isDone);
                Assert.IsNull(mark.panel);
                Assert.IsNull(row.panel);
                Assert.IsTrue(caughtBoth, "The scene must detach during both the fade and the roll");
                yield return EnterYard();
                yield return Seconds(0.3f);
                Assert.IsEmpty(failures, string.Join("\n", failures));
            }
            finally
            {
                Application.logMessageReceived -= RecordFailure;
                if (!load.isDone)
                {
                    load.allowSceneActivation = true;
                }
                Time.captureDeltaTime = capture;
            }

            void RecordFailure(string message, string stack, LogType type)
            {
                if (type is LogType.Error or LogType.Exception or LogType.Assert)
                {
                    failures.Add($"{message}\n{stack}");
                }
            }
        }

        private static bool Rolling(VisualElement row)
        {
            return RollingDigits(row).First() != null;
        }

        private static List<string> Outgoing(VisualElement row)
        {
            return RollingDigits(row).ToList().ConvertAll(label => label.text);
        }

        private static UQueryBuilder<Label> RollingDigits(VisualElement row)
        {
            return row.Query<Label>().Where(label => label.style.position.value == Position.Absolute &&
                label.style.display.value == DisplayStyle.Flex);
        }

        private static IEnumerator CheckMapPresence(VisualElement panel, OrbitMap map, OrbitExposure exposure)
        {
            var shape = exposure.Path;
            var end = panel.Q<FloatingLabel>("ap");
            var ship = new Orbiter(92);
            var trip = new TripPrediction();
            Assert.AreEqual(1, end.style.opacity.value);
            exposure.Begin(shape, default, 0, new MapEnds(shape.Low, null));
            map.Show(ship, default, trip, exposure, true);
            yield return Within(3, () => end.style.opacity.value < 1);
            var leaving = CheckMapScale(end);
            Assert.That(leaving, Is.GreaterThan(0));
            Assert.LessOrEqual(1 - leaving, LabelPresence.Step(Time.unscaledDeltaTime) + 0.001f);
            var hit = new LabelHit(end.worldBound.center, end);
            map.Offer(ref hit);
            Assert.IsNull(hit.Source);

            exposure.Begin(shape, default, 0);
            map.Show(ship, default, trip, exposure, true);
            Assert.AreEqual(leaving, end.style.opacity.value, 0.001f);
            yield return Within(3, () =>
            {
                var returning = CheckMapScale(end);
                Assert.GreaterOrEqual(returning, leaving - 0.001f);
                Assert.LessOrEqual(returning - leaving, LabelPresence.Step(Time.unscaledDeltaTime) + 0.001f);
                leaving = returning;
                return returning == 1;
            });
        }

        private static float CheckMapScale(FloatingLabel end)
        {
            var scale = end.style.scale.value.value;
            var opacity = end.style.opacity.value;
            Assert.AreEqual(scale.x, scale.y);
            Assert.AreEqual(UiMotion.Reduced ? 1 : opacity, scale.x, 0.001f);
            return opacity;
        }

        private static IEnumerator CheckSingleEnds(VisualElement panel, OrbitMap map, OrbitExposure exposure, ILocalizer text)
        {
            var shape = exposure.Path;
            var ship = new Orbiter(92);
            var trip = new TripPrediction();
            foreach (var (ends, pe) in new[]
                {
                    (new MapEnds(shape.Low, null), true),
                    (new MapEnds(null, shape.High), false),
                    (new MapEnds(shape.Low, double.PositiveInfinity), true)
                })
            {
                exposure.Begin(shape, default, 0, ends);
                map.Show(ship, default, trip, exposure, true);
                yield return null;
                yield return null;
                Assert.AreEqual(pe, panel.Q("pe").ClassListContains("shown"));
                Assert.AreEqual(!pe, panel.Q("ap").ClassListContains("shown"));
                Assert.IsTrue(Inside(panel.worldBound, panel.Q(pe ? "pe" : "ap").worldBound));
                Assert.AreEqual(pe ? text.Format("map.pe", "p", 92.0) : text.Format("map.ap", "a", 138.0), map.RadiiName);
            }
            // A hyperbola has a periapsis but no outer radius to fit to the map.
            exposure.Begin(new OrbitShape(-92, 2), default, 0);
            Assert.AreEqual(92, exposure.Path.Low);
            Assert.Less(exposure.Path.High, 0);
            map.Show(ship, default, trip, exposure, true);
            yield return LayoutSettles();
            Assert.IsTrue(panel.Q("pe").ClassListContains("shown"));
            Assert.IsFalse(panel.Q("ap").ClassListContains("shown"));
            Assert.Less(Vector2.Distance(panel.Q("tracks").worldBound.center, panel.Q("pe").worldBound.center), 1, "Alone in the middle");
            exposure.Begin(shape, default, 0, new MapEnds(92, null));
            map.Show(ship, default, trip, exposure, true);
            Assert.IsTrue(panel.Q("pe").ClassListContains("shown"));
        }

        // A bad fill can join either tip to the map's origin even when every layout rect is right.
        private void CheckMapMargin(VisualElement tracks)
        {
            var strip = tracks.worldBound;
            strip.x += strip.width * 0.02f;
            strip.width *= 0.05f;
            foreach (var pixel in Pixels(strip))
            {
                if (pixel.r > 160 && pixel.g > 160)
                {
                    Assert.Fail("A connector crosses the empty left margin of the map");
                }
            }
        }

        private static IEnumerator CheckReopening(VisualElement panel)
        {
            var tracks = panel.Q("tracks");
            var pe = panel.Q("pe");
            var ap = panel.Q("ap");
            yield return Within(5, () => pe.resolvedStyle.opacity == 1 && ap.resolvedStyle.opacity == 1);
            foreach (var fold in new[] { true, false })
            {
                if (fold)
                {
                    panel.RemoveFromClassList("open");
                }
                else
                {
                    panel.style.display = DisplayStyle.None;
                }
                yield return Within(5, () => tracks.contentRect.height == 0);
                Assert.IsTrue(pe.ClassListContains("shown") && ap.ClassListContains("shown"));
                float? first = null;
                tracks.generateVisualContent += FirstFrame;
                try
                {
                    panel.AddToClassList("open");
                    panel.style.display = DisplayStyle.Flex;
                    yield return Within(5, () => first.HasValue);
                    Assert.AreEqual(1, first.Value, fold ? "Unfolding the map" : "Returning to flight");
                }
                finally
                {
                    tracks.generateVisualContent -= FirstFrame;
                }

                void FirstFrame(MeshGenerationContext context)
                {
                    first ??= Mathf.Min(pe.resolvedStyle.opacity, ap.resolvedStyle.opacity);
                }
            }
        }

        private static IEnumerator CheckFirstFigures(VisualElement panel, OrbitMap map, OrbitExposure exposure)
        {
            var folded = panel.Q("folded-clock");
            var icon = panel.Q("orbit-toggle");
            foreach (var seconds in new[] { 60005, 88, 725, 450, 3599 })
            {
                panel.RemoveFromClassList("open");
                icon.Q(className: "open-face").style.display = DisplayStyle.None;
                var trip = MapTrip(seconds - 0.5);
                var prediction = new TripPrediction();
                prediction.Update(trip);
                map.Folded(prediction, true);
                yield return LayoutSettles();
                Assert.AreEqual($"{seconds / 60}:{seconds % 60:00}", Figures(folded));
                Assert.IsTrue(Inside(icon.worldBound, folded.worldBound));
                if (seconds < 6000)
                {
                    yield return CheckVisibleDigits(folded, icon);
                }
                else
                {
                    yield return CheckLongCarry(folded, trip, prediction, _ => map.Folded(prediction, false));
                }
                panel.AddToClassList("open");
                icon.Q(className: "open-face").style.display = DisplayStyle.Flex;
                map.Translate(LocalizerHost.Current);
                exposure.Begin(new OrbitShape(44), default, 0);
                prediction.Update(trip);
                map.Show(trip.Orbit, trip.Flight, prediction, exposure, true);
                yield return LayoutSettles();
                if (seconds < 6000)
                {
                    CheckSeparator(panel.Q("map-clock"));
                }
                else
                {
                    CheckMapTimes(panel);
                    Assert.IsTrue(Shown(panel.Q("map-clock").Q(className: "prefix")));
                    Assert.IsTrue(Shown(panel.Q("map-clock").Q(className: "numbered")));
                    yield return CheckLongCarry(panel.Q("map-clock"), trip, prediction,
                        step => map.Show(step.Orbit, step.Flight, prediction, exposure, true));
                    CheckMapTimes(panel);
                }
                yield return CheckGrowingRadius(panel.Q("pe"), map, exposure, trip, prediction);
            }
            map.Folded(new TripPrediction(), false);
        }

        private static IEnumerator CheckJoinedNote(VisualElement panel, ILocalizer text)
        {
            var ap = new LabelHit(panel.worldBound.center);
            ap.Offer(panel, panel.worldBound, LabelSign.Ap, LabelSign.Timer, false);
            var (heading, words) = ap.Explain(text, new MapEnds(26, 44), false);
            var note = new PopUp { InPlace = true };
            note.AddToClassList("note");
            panel.parent.Add(note);
            try
            {
                note.Show(MessageLevel.Info, words, heading: heading);
                yield return LayoutSettles();
                var body = note.Q<RoleText>(className: "words");
                var width = body.MeasureTextSize(words, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                Assert.LessOrEqual(width, note.contentRect.width + 1, "One line for each sign on the smallest phone");
            }
            finally
            {
                note.RemoveFromHierarchy();
            }
        }

        private static void CheckMapTimes(VisualElement panel)
        {
            var burn = panel.Q("map-burn").worldBound;
            var clock = panel.Q("map-clock").worldBound;
            Assert.IsTrue(Inside(panel.worldBound, burn));
            Assert.Less(burn.xMax, clock.xMin);
            Assert.IsTrue(Inside(panel.worldBound, clock));
            Assert.Greater(clock.yMin, panel.Q("orbit-toggle").worldBound.yMax, "Below the switch and the icon");
        }

        private static IEnumerator CheckLongCarry(VisualElement clock, TripSnapshot trip, TripPrediction prediction,
            System.Action<TripSnapshot> show)
        {
            var fields = new[] { "thousands", "whole", "separator", "fraction" };
            var leading = clock.Q<Label>(className: "thousands");
            TripPredictionTests.Step(ref trip, 5);
            prediction.Update(trip);
            Assert.IsFalse(prediction.Changed);
            show(trip);
            yield return Seconds(0.25f);
            Assert.AreEqual("1000:00", Figures(clock));
            var before = System.Array.ConvertAll(fields, key => clock.Q(className: key).worldBound);
            TripPredictionTests.Step(ref trip, 1);
            prediction.Update(trip);
            Assert.IsFalse(prediction.Changed);
            show(trip);
            Assert.AreEqual("999:59", Figures(clock));
            Assert.AreEqual("", leading.text, "The old one rolls out in its own empty column");
            Assert.IsTrue(clock.ClassListContains("long"));
            yield return LayoutSettles();
            Assert.IsTrue(Shown(leading));
            CollectionAssert.AreEqual(before, System.Array.ConvertAll(fields, key => clock.Q(className: key).worldBound));
            yield return Seconds(0.25f);
            CollectionAssert.AreEqual(before, System.Array.ConvertAll(fields, key => clock.Q(className: key).worldBound));
        }

        private static IEnumerator CheckGrowingRadius(VisualElement low, OrbitMap map, OrbitExposure exposure,
            TripSnapshot trip, TripPrediction prediction)
        {
            yield return CheckVisibleDigits(low, null);
            var whole = low.Q(className: "whole");
            var two = whole.layout.width;
            foreach (var (radius, extra) in new[] { (99.9, 0), (100.0, 1), (99.9, 1) })
            {
                exposure.Begin(new OrbitShape(radius), default, 0);
                prediction.Update(trip);
                map.Show(new Orbiter(radius), trip.Flight, prediction, exposure, true);
                yield return LayoutSettles();
                Assert.AreEqual(two + extra * 6.6f, whole.layout.width, 1);
            }
        }

        private static void CheckSeparator(VisualElement number)
        {
            var separator = number.Q(className: "separator").layout;
            var fraction = number.Q(className: "fraction");
            // Layout snaps both edges to panel pixels before the label scales with depth.
            var pixel = 1f / number.panel.scaledPixelsPerPoint;
            Assert.Greater(separator.width, 0, Figures(number));
            Assert.AreEqual(3, separator.width, pixel, Figures(number));
            Assert.AreEqual(separator.xMin, number.Q(className: "whole").layout.xMax, 0.1f);
            Assert.AreEqual(separator.xMax, fraction.layout.xMin, 0.1f);
            Assert.AreEqual(TextAnchor.MiddleLeft, fraction.resolvedStyle.unityTextAlign);
        }

        private static IEnumerator CheckVisibleDigits(VisualElement number, VisualElement icon)
        {
            CheckSeparator(number);
            var first = number.Q<Label>(className: "whole");
            var last = number.Q<Label>(className: "fraction");
            Assert.AreEqual(WhiteSpace.NoWrap, first.resolvedStyle.whiteSpace);
            Assert.AreEqual(WhiteSpace.NoWrap, last.resolvedStyle.whiteSpace);
            var left = float.NaN;
            var right = float.NaN;
            first.PostProcessTextVertices += ReadFirst;
            last.PostProcessTextVertices += ReadLast;
            try
            {
                first.MarkDirtyRepaint();
                last.MarkDirtyRepaint();
                yield return Within(2, () => !float.IsNaN(left + right));
                var start = first.LocalToWorld(new Vector2(left, 0)).x;
                var end = last.LocalToWorld(new Vector2(right, 0)).x;
                if (icon != null)
                {
                    Assert.AreEqual(icon.worldBound.center.x, (start + end) / 2, 0.51f, Figures(number));
                }
                else
                {
                    // Nunito's tabular digits advance by 0.6 em. Ignore the atlas padding around the ink.
                    var bead = number.Q(className: "numbered").worldBound;
                    var half = first.resolvedStyle.fontSize * 0.3f;
                    var gap = number.ClassListContains("leans-left") ? bead.xMin - end - half : start - half - bead.xMax;
                    Assert.AreEqual(5, gap, 1, Figures(number));
                }
            }
            finally
            {
                first.PostProcessTextVertices -= ReadFirst;
                last.PostProcessTextVertices -= ReadLast;
            }

            void ReadFirst(TextElement.GlyphsEnumerable glyphs)
            {
                foreach (var glyph in glyphs)
                {
                    left = (glyph.vertices[0].position.x + glyph.vertices[2].position.x) / 2;
                    break;
                }
            }

            void ReadLast(TextElement.GlyphsEnumerable glyphs)
            {
                foreach (var glyph in glyphs)
                {
                    right = (glyph.vertices[0].position.x + glyph.vertices[2].position.x) / 2;
                }
            }
        }

        private static TripSnapshot MapTrip(double remaining)
        {
            var trip = TripPredictionTests.Plan(26, 44, 1.48, 8, 61000);
            TripPredictionTests.Step(ref trip, trip.Flight.UntilArrival - remaining);
            return trip;
        }

        private static string Figures(VisualElement label)
        {
            var prefix = label.ClassListContains("extended") ? label.Q<Label>(className: "millions").text : "";
            if (label.ClassListContains("long"))
            {
                prefix += label.Q<Label>(className: "thousands").text;
            }
            return prefix + label.Q<Label>(className: "whole").text + label.Q<Label>(className: "separator").text +
                label.Q<Label>(className: "fraction").text;
        }

        private static IEnumerator CheckChangingMap(VisualElement panel, OrbitMap map, OrbitExposure exposure,
            TripPrediction prediction)
        {
            var pe = panel.Q("pe").Q<Label>(className: "bead");
            var ap = panel.Q("ap").Q<Label>(className: "bead");
            var colon = panel.Q("map-clock").Q(className: "separator").worldBound;
            var height = panel.layout.height;
            exposure.Begin(new OrbitShape(115, 0.2), default, 0);
            var shorter = MapTrip(59);
            prediction.Update(shorter);
            Assert.IsFalse(prediction.Changed);
            map.Show(shorter.Orbit, shorter.Flight, prediction, exposure, true);
            yield return null;
            yield return null;
            Assert.AreEqual(colon, panel.Q("map-clock").Q(className: "separator").worldBound);
            Assert.AreEqual(height, panel.layout.height);
            Assert.IsNotNull(panel.Q("pe").Q<Label>(className: "whole").PostProcessTextVertices);
            Assert.IsNull(pe.PostProcessTextVertices);
            Assert.IsTrue(panel.Q("pe").ClassListContains("shown"));
            Assert.IsTrue(panel.Q("ap").ClassListContains("shown"));
            Assert.IsFalse(panel.Q("pe").worldBound.Overlaps(panel.Q("ap").worldBound));
            var middle = panel.Q("tracks").worldBound.center.x;
            foreach (var bead in new[] { pe, ap })
            {
                var (at, whole, last) = (bead.worldBound, bead.parent.Q(className: "whole").worldBound, bead.parent.Q(className: "fraction").worldBound);
                Assert.AreEqual(5, at.center.x < middle ? at.xMin - last.xMax : whole.xMin - at.xMax, 0.6f, "The number is on the side away from the orbit");
                Assert.AreEqual(11, bead.resolvedStyle.fontSize);
                Assert.GreaterOrEqual(PaletteTests.Contrast(bead.resolvedStyle.color, PaletteTests.Face(bead)), 4.5f);
                Assert.IsTrue(Inside(panel.worldBound, bead.parent.worldBound));
                Assert.AreEqual(PickingMode.Ignore, bead.pickingMode);
            }
        }
    }
}
