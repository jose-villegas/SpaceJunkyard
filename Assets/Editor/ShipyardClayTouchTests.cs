using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shared.Haptics;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The press on what the flight and the yard have of their own: rolling pictures, speeds and the list of ships.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator Flight_NothingCoversTheHollow_AndSpeedsComeBackWhileStopped()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            SetSale(Ship(World));
            yield return Within(5, () => Shown(_root.Q("fleet-toggle")));
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            foreach (var name in FlightIcons)
            {
                var button = Icon(resources, name);
                var faces = button.Query(className: "face").ToList();
                Assert.AreEqual(2, faces.Count, name);
                Touch(0, button.worldBound.center, TouchPhase.Began);
                yield return Pass(0.2f);
                Assert.AreNotEqual(StyleKeyword.Null, button.style.scale.keyword, $"{name} gives way");
                Assert.IsTrue(faces.All(face => face.resolvedStyle.backgroundColor.a < 0.01f), $"{name}: a picture covers the hollow");
                Touch(0, button.worldBound.center, TouchPhase.Canceled);
                yield return Pass(0.6f);
            }

            yield return OpenTime();
            var speed = _root.Q("speed-1");
            // The face of the chosen speed.
            var lump = _root.Q("speeds").Q(className: "choice-lump");
            Tap("speed-1");
            yield return null;
            yield return null;
            Assert.AreNotEqual(StyleKeyword.Null, lump.style.scale.keyword, "Still coming back");
            Tap("pause");
            yield return Within(5, () => speed.ClassListContains("next"));
            yield return null;
            yield return null;
            yield return Pass(0.6f);
            foreach (var button in new[] { speed, _root.Q("pause"), lump })
            {
                Assert.AreEqual(StyleKeyword.Null, button.style.scale.keyword, $"{button.name} comes back while the time is stopped");
            }
        }

        [UnityTest]
        public IEnumerator Flight_ARefusalIsFelt_OnlyWhenItAnswersAFinger()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return EnterFlight();
            _root = _flight;
            var motor = new ClayTouchTests.Motor();
            GameHaptics.Use(new Haptics(motor, () => Time.realtimeSinceStartupAsDouble));
            var ship = Ship(World);
            HoldBattery(ship);
            SetFuel(ship, 0);
            yield return Within(5, () => _root.Q("collect").enabledInHierarchy);
            // The press may be over when the answer comes. ClayTouchTests covers an answer during it.
            Tap("collect");
            Assert.AreEqual(HapticPrimitive.LowTick, motor.Pulses.First().Item1, "The press");
            yield return Within(5, () => Count("Refuse") == 1);
            yield return null;
            Assert.AreEqual(1, motor.Pulses.Count(pulse => pulse.Item1 == HapticPrimitive.Thud), "Collect without fuel");

            motor.Pulses.Clear();
            SetPhase(ship, CollectionPhase.Idle);
            yield return Pass(0.3f);
            _heard.Clear();
            SetPhase(ship, CollectionPhase.NoFuelRoute);
            yield return Within(5, () => Count("Refuse") == 1);
            yield return null;
            Assert.IsEmpty(motor.Pulses, "The ship got stuck by itself");
        }

        [UnityTest]
        public IEnumerator Yard_AQuickTapOnACard_IsRefusedInTheHand_WhenTheShipIsFull()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Listen();
            yield return FillYard(ShipBlueprint.MaxParts);
            var motor = new ClayTouchTests.Motor();
            GameHaptics.Use(new Haptics(motor, () => Time.realtimeSinceStartupAsDouble));
            Tap("hold.large");
            yield return Within(5, () => Count("Refuse") == 1);
            yield return Pass(0.2f);
            Assert.AreEqual(ShipBlueprint.MaxParts, Count());
            Assert.AreEqual((HapticPrimitive.Thud, 0.8f), motor.Pulses.Last(), "Felt last, and nothing cuts it short");
            Assert.AreEqual(1, motor.Pulses.Count(pulse => pulse.Item1 == HapticPrimitive.Thud));
        }

        [UnityTest]
        public IEnumerator ShipsInTheList_GiveWay_AndLetGoWhenItSlides()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            // Only a mouse points at a tool before it takes it.
            var tool = _root.Q("offset");
            Touch(0, tool.worldBound.center, TouchPhase.Began);
            yield return Pass(0.2f);
            Assert.AreNotEqual(StyleKeyword.Null, tool.style.scale.keyword, "The tool gives way");
            Assert.AreEqual(0, tool.resolvedStyle.backgroundColor.a, "Nothing lies behind it");
            Touch(0, tool.worldBound.center, TouchPhase.Canceled);
            yield return Pass(0.6f);
            var motor = new ClayTouchTests.Motor();
            GameHaptics.Use(new Haptics(motor, () => Time.realtimeSinceStartupAsDouble));
            var list = _root.Q<ScrollView>("choices");
            var bench = JsonUtility.ToJson(_yard.Draft.Blueprint);
            foreach (var name in new[] { "design-saved-delete", "design-saved" })
            {
                if (name == "design-saved")
                {
                    WriteDesign("Pebble");
                }
                else
                {
                    WriteBrokenShip("damaged");
                }
                Press("open");
                LengthenList();
                yield return null;
                yield return null;
                list.scrollOffset = Vector2.zero;
                yield return Pass(0.1f);
                var button = _root.Q(name);
                Assert.IsTrue(Shown(button), name);
                var at = button.worldBound.center;
                motor.Pulses.Clear();
                Touch(0, at, TouchPhase.Began);
                yield return Pass(0.2f);
                Assert.AreNotEqual(StyleKeyword.Null, button.style.scale.keyword, $"{name} gives way");
                Assert.AreEqual(1, motor.Pulses.Count, $"{name} is felt once");
                for (var step = 1; step <= 6; step++)
                {
                    Touch(0, at + 10 * step * Vector2.down, TouchPhase.Moved);
                    yield return null;
                }
                Assert.Greater(list.scrollOffset.y, 0, $"{name}: the list slides");
                yield return Pass(0.6f);
                Assert.AreEqual(StyleKeyword.Null, button.style.scale.keyword, $"{name} lets go though the finger is still down");
                Touch(0, at + 60 * Vector2.down, TouchPhase.Ended);
                yield return null;
                yield return null;
                Assert.IsTrue(_root.Q("design").ClassListContains("choosing"), $"{name}: sliding opens nothing");
                Assert.IsFalse(Shown(_root.Q("ask")), $"{name}: sliding asks nothing");
                Assert.AreEqual(bench, JsonUtility.ToJson(_yard.Draft.Blueprint), name);
            }

            list.scrollOffset = Vector2.zero;
            yield return Pass(0.1f);
            var start = _root.Q("design-saved").worldBound.center;
            motor.Pulses.Clear();
            Touch(0, start, TouchPhase.Began);
            Touch(0, start + 30 * Vector2.down, TouchPhase.Moved);
            yield return null;
            Touch(0, start + 60 * Vector2.down, TouchPhase.Moved);
            yield return Pass(0.2f);
            Assert.Greater(list.scrollOffset.y, 0, "The list slides");
            Touch(0, start + 60 * Vector2.down, TouchPhase.Ended);
            yield return Pass(0.1f);
            Assert.IsEmpty(motor.Pulses, "A quick slide is not felt");
        }

        // Unity's list keeps its speed then, and would take the tap itself.
        [UnityTest]
        public IEnumerator ATapRightAfterAListWasSlid_ReachesItsButton([Values] bool toTheEnd)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShip("damaged");
            var motor = new ClayTouchTests.Motor();
            GameHaptics.Use(new Haptics(motor, () => Time.realtimeSinceStartupAsDouble));
            Press("open");
            var list = _root.Q<ScrollView>("choices");
            Assert.Greater(list.scrollDecelerationRate, 0, "It runs out");
            // The bin has to be in sight where the list comes to rest, and its end near enough to run there.
            var filler = LengthenList(toTheEnd);
            yield return null;
            yield return null;
            if (toTheEnd)
            {
                filler.style.height = filler.layout.height - list.verticalScroller.highValue + 300;
                yield return null;
                yield return null;
                Assert.AreEqual(300, list.verticalScroller.highValue, 1);
            }
            var at = (toTheEnd ? list.contentViewport : _root.Q("design-saved")).worldBound.center;
            var reach = toTheEnd ? 40 : 10;
            Touch(0, at, TouchPhase.Began);
            for (var step = 1; step <= 5; step++)
            {
                yield return null;
                Touch(0, at + reach * step * Vector2.down, TouchPhase.Moved);
            }
            if (!toTheEnd)
            {
                yield return Pass(0.5f);
            }
            var lifted = list.scrollOffset.y;
            Touch(0, at + 5 * reach * Vector2.down, TouchPhase.Ended);
            if (toTheEnd)
            {
                yield return Within(3, () => list.scrollOffset.y >= list.verticalScroller.highValue - 0.01f);
                Assert.Greater(list.scrollOffset.y, lifted + 5, "It ran out to its end");
            }
            yield return Pass(0.15f);
            var bin = _root.Q("design-saved-delete");
            Assert.IsTrue(list.contentViewport.worldBound.Contains(bin.worldBound.center), "The bin is in sight");
            motor.Pulses.Clear();
            Touch(0, bin.worldBound.center, TouchPhase.Began);
            yield return Pass(0.15f);
            Touch(0, bin.worldBound.center, TouchPhase.Ended);
            yield return null;
            yield return null;
            Assert.AreEqual(1, motor.Pulses.Count, "It is felt");
            Assert.IsTrue(Shown(_root.Q("ask")), "The bin asks");
        }

        // The press runs on this time, also while the game is stopped.
        private static IEnumerator Pass(float seconds)
        {
            var until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until)
            {
                yield return null;
            }
        }
    }
}
