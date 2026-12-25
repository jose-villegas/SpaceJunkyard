using System.Collections;
using System.IO;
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
        public IEnumerator Flight_NothingCoversTheHollow_AndSpeedsKeepTheirColoursWhileStopped()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            SetSale(Ship(World));
            yield return Within(5, () => Shown(_root.Q("fleet-toggle")));
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            ClayTouchTests.AssertCorners(_root);
            ClayTouchTests.AssertCorners(resources);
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
                Assert.IsTrue(faces.All(face => face.resolvedStyle.backgroundColor.a > 0.99f), $"{name}: a picture rolls on its colour");
            }

            yield return OpenTime();
            var speed = _root.Q("speed-1");
            Tap("speed-1");
            yield return null;
            yield return null;
            Assert.AreNotEqual(StyleKeyword.Null, speed.style.borderBottomColor.keyword, "Still coming back");
            Tap("pause");
            yield return Within(5, () => speed.ClassListContains("next"));
            yield return null;
            yield return null;
            Assert.AreEqual(StyleKeyword.Null, speed.style.borderBottomColor.keyword, "Only an outline now, in its own colour");
            Assert.AreEqual(StyleKeyword.Null, speed.style.borderLeftColor.keyword);
            yield return Pass(0.6f);
            foreach (var button in new[] { speed, _root.Q("pause") })
            {
                Assert.AreEqual(StyleKeyword.Null, button.style.scale.keyword, $"{button.name} comes back while the time is stopped");
                Assert.AreEqual(StyleKeyword.Null, button.style.borderBottomColor.keyword, button.name);
            }
        }

        [UnityTest]
        public IEnumerator Launch_KeepsItsEdgeInTheFace_WhenItsColourChangesDuringThePress()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var launch = _root.Q("launch");
            var own = (Vector4)launch.resolvedStyle.borderBottomColor;
            Touch(0, launch.worldBound.center, TouchPhase.Began);
            yield return Pass(0.2f);
            launch.style.backgroundColor = Color.grey;
            for (var frame = 0; frame < 5; frame++)
            {
                yield return null;
                var style = launch.resolvedStyle;
                Assert.Greater(((Vector4)style.borderBottomColor - own).magnitude, 0.3f * ((Vector4)style.backgroundColor - own).magnitude,
                    $"Frame {frame}: the dark edge is back");
            }
            launch.style.backgroundColor = StyleKeyword.Null;
            Touch(0, launch.worldBound.center, TouchPhase.Ended);
            for (var frame = 0; launch.style.scale.keyword != StyleKeyword.Null; frame++)
            {
                Assert.AreNotEqual(StyleKeyword.Null, launch.style.borderBottomColor.keyword, $"Frame {frame} after the finger");
                yield return null;
            }
            Assert.AreEqual(StyleKeyword.Null, launch.style.borderBottomColor.keyword);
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
            // So quick that the stronger press still runs when the answer comes.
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
            WriteBrokenShips();
            for (var number = 4; number <= 9; number++)
            {
                File.WriteAllText(CopyPath(number), "damaged");
            }
            Press("open");
            yield return null;
            yield return null;
            var list = _root.Q<ScrollView>("choices");
            var bench = JsonUtility.ToJson(_yard.Draft.Blueprint);
            foreach (var name in new[] { "design-kept-1", "design-kept-2-delete" })
            {
                list.scrollOffset = Vector2.zero;
                yield return Pass(0.1f);
                var button = _root.Q(name);
                Assert.IsTrue(Shown(button), name);
                var at = button.worldBound.center;
                Touch(0, at, TouchPhase.Began);
                yield return Pass(0.2f);
                Assert.AreNotEqual(StyleKeyword.Null, button.style.scale.keyword, $"{name} gives way");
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
