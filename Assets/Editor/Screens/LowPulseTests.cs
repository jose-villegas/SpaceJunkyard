using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public sealed class LowPulseTests
    {
        [TestCase(0, true)]
        [TestCase(20, true)]
        [TestCase(21, false)]
        public void FuelIsShortFromAFifthDown(int percent, bool low)
        {
            Assert.AreEqual(low, RunningLow.Fuel(percent));
        }

        [TestCase(CollectionPhase.Searching, true)]
        [TestCase(CollectionPhase.Collecting, true)]
        [TestCase(CollectionPhase.WaitingForDebris, true)]
        [TestCase(CollectionPhase.PausedPickup, true)]
        [TestCase(CollectionPhase.Refueling, true)]
        [TestCase(CollectionPhase.PausedRefill, true)]
        [TestCase(CollectionPhase.FlyingToBuyer, true)]
        [TestCase(CollectionPhase.Idle, false)]
        [TestCase(CollectionPhase.WaitingForBurn, false)]
        [TestCase(CollectionPhase.Transferring, false)]
        [TestCase(CollectionPhase.FlyingToDepot, false)]
        public void EnergyIsShortOnlyWhereWorkWaitsForIt(object at, bool waits)
        {
            var phase = (CollectionPhase)at;
            Assert.AreEqual(waits, RunningLow.Energy(phase, false, 5, false, false));
            Assert.AreEqual(waits, RunningLow.Energy(phase, false, 20, false, false));
            Assert.IsFalse(RunningLow.Energy(phase, false, 21, false, false));
            Assert.AreEqual(waits, RunningLow.Energy(phase, false, 29, false, true), "It has to recover first");
            Assert.IsFalse(RunningLow.Energy(phase, false, 30, false, true));
        }

        [Test]
        public void EnergyForBrakingIsSetAsideOnTheWay()
        {
            Assert.IsFalse(RunningLow.Energy(CollectionPhase.FlyingToBuyer, true, 5, false, true));
            Assert.IsTrue(RunningLow.Energy(CollectionPhase.Searching, false, 80, true, false), "Too little for both burns");
        }

        [Test]
        public void ABeatStartsWithTheClockAndIsAlwaysFinished()
        {
            var beat = new LowBeat();
            var middle = LowBeat.Swing / 2;
            beat.Show(true, 10 * LowBeat.Round + middle);
            Assert.AreEqual(0, beat.Height(10 * LowBeat.Round + middle), "Not from the middle");
            Assert.AreEqual(1, beat.Height(11 * LowBeat.Round + middle), 1e-4f);
            Assert.IsTrue(beat.First, "The stronger one");
            Assert.AreEqual(0, beat.Height(12 * LowBeat.Round - 0.01), "Its rest");
            Assert.AreEqual(1, beat.Height(12 * LowBeat.Round + middle), 1e-4f);
            Assert.IsFalse(beat.First);
            beat.Show(false, 12 * LowBeat.Round + middle);
            Assert.AreEqual(0.5f, beat.Height(12 * LowBeat.Round + middle * 1.5), 1e-3f, "To its end");
            Assert.AreEqual(0, beat.Height(13 * LowBeat.Round + middle));
            Assert.IsFalse(beat.Beating);

            // Over before the next beat, so nobody hears of it.
            beat.Show(true, 14 * LowBeat.Round + 0.1);
            beat.Show(false, 14 * LowBeat.Round + 0.2);
            Assert.AreEqual(0, beat.Height(15 * LowBeat.Round + middle));
        }

        [Test]
        public void WhatAnotherShipLacksIsNoNews()
        {
            var beat = new LowBeat();
            beat.Meet(10 * LowBeat.Round);
            beat.Show(true, 10 * LowBeat.Round);
            Assert.AreEqual(1, beat.Height(11 * LowBeat.Round + LowBeat.Swing / 2), 1e-4f);
            Assert.IsFalse(beat.First);
        }

        [Test]
        public void AForcedAnswerContinuesFromItsSizeAndThenRejoinsTheSharedClock()
        {
            var beat = new LowBeat();
            beat.Show(true, 0);
            var middle = LowBeat.Round + LowBeat.Swing / 2;
            Assert.AreEqual(1, beat.Height(middle), 1e-4);
            beat.Answer(middle, 0.5f);
            Assert.AreEqual(0.5f, beat.Height(middle), 1e-4);
            Assert.IsTrue(beat.Forced && beat.RisingAnswer);
            Assert.AreEqual(1, beat.Height(middle + LowBeat.Swing / 4), 1e-4);
            Assert.AreEqual(0, beat.Height(2 * LowBeat.Round + 0.1), "Too soon for the next shared beat");
            Assert.AreEqual(1, beat.Height(3 * LowBeat.Round + LowBeat.Swing / 2), 1e-4);
            Assert.IsFalse(beat.First || beat.Forced);
        }

        [Test]
        public void AnAnswerFromRestBeatsOnceAndStops()
        {
            var beat = new LowBeat();
            var middle = LowBeat.Swing / 2;
            beat.Answer(2, 0);
            Assert.AreEqual(1, beat.Height(2 + middle), 1e-4);
            Assert.IsTrue(beat.First && !beat.Forced);
            Assert.AreEqual(0, beat.Height(2 + LowBeat.Swing + 0.1));
            Assert.IsFalse(beat.Answering);
            Assert.AreEqual(0, beat.Height(2 + LowBeat.Round + middle));
        }

        // All the way up, it stays nearest to its own colour, for every kind of eye.
        [TestCase("fuel", "fuel-beat", "cargo money sunlight warning")]
        [TestCase("fuel-bar", "fuel-beat", "cargo money sunlight warning")]
        [TestCase("energy", "energy-beat", "text text-quiet shadow")]
        [TestCase("shadow", "shadow-beat", "text text-quiet")]
        public void ABrighterColourIsStillItsOwn(string rest, string top, string others)
        {
            Color own = PaletteTests.Named(rest);
            Color peak = PaletteTests.Named(top);
            for (var eye = 0; eye < 4; eye++)
            {
                for (var step = 1; step <= 40; step++)
                {
                    var seen = Color.Lerp(own.linear, peak.linear, 0.8f * step / 40);
                    var away = Vector3.Distance(Lab(seen, eye), Lab(own.linear, eye));
                    foreach (var other in others.Split(' '))
                    {
                        Color colour = PaletteTests.Named(other);
                        Assert.Less(away, Vector3.Distance(Lab(seen, eye), Lab(colour.linear, eye)), $"{rest} looks like {other} to eye {eye}");
                    }
                }
            }
        }

        // CIE Lab of a linear colour, as seen with all cones, or without those for red, green or blue (Machado 2009).
        private static Vector3 Lab(Color colour, int eye)
        {
            var c = new Vector3(colour.r, colour.g, colour.b);
            c = eye switch
            {
                1 => Mix(c, new(0.152286f, 1.052583f, -0.204868f), new(0.114503f, 0.786281f, 0.099216f), new(-0.003882f, -0.048116f, 1.051998f)),
                2 => Mix(c, new(0.367322f, 0.860646f, -0.227968f), new(0.280085f, 0.672501f, 0.047413f), new(-0.011820f, 0.042940f, 0.968881f)),
                3 => Mix(c, new(1.255528f, -0.076749f, -0.178779f), new(-0.078411f, 0.930809f, 0.147602f), new(0.004733f, 0.691367f, 0.303900f)),
                _ => c
            };
            c = new Vector3(Mathf.Clamp01(c.x), Mathf.Clamp01(c.y), Mathf.Clamp01(c.z));
            var x = Root(Vector3.Dot(c, new(0.4124f, 0.3576f, 0.1805f)) / 0.9505f);
            var y = Root(Vector3.Dot(c, new(0.2126f, 0.7152f, 0.0722f)));
            var z = Root(Vector3.Dot(c, new(0.0193f, 0.1192f, 0.9505f)) / 1.089f);
            return new Vector3(116 * y - 16, 500 * (x - y), 200 * (y - z));
        }

        private static Vector3 Mix(Vector3 c, Vector3 r, Vector3 g, Vector3 b)
        {
            return new Vector3(Vector3.Dot(r, c), Vector3.Dot(g, c), Vector3.Dot(b, c));
        }

        private static float Root(float t)
        {
            return t > 0.008856f ? Mathf.Pow(t, 1 / 3f) : 7.787f * t + 16 / 116f;
        }
    }

    public partial class ShipyardTests
    {
        // The sign and the bar of what is short beat, all of them together, and nothing is laid out for it.
        [UnityTest]
        public IEnumerator Flight_WhatRunsLowBeats()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            var ship = Ship(World);
            HoldBattery(ship);
            _root = _flight;
            yield return Fold(null, "ship-toggle", PanelSize.Open);
            yield return ShowPage("details");
            var (tank, badge) = (_flight.Q(className: "reading-fuel"), _flight.Q("ship-state"));
            var (fuel, energy) = (_flight.Q("fuel-fill"), _flight.Q("energy-fill"));
            var (fuelCaption, energyCaption) = (_flight.Q("fuel").Q(className: "reading-caption"), _flight.Q("energy").Q(className: "reading-caption"));
            var mark = fuelCaption.Q(className: "reading-low");
            var (lowFuel, lowEnergy) = (Panel().Readings.Fuel.Beat, Panel().Readings.Energy.Beat);
            var closed = (PanelBadge)badge;
            try
            {
                yield return SetCharge(ship, 0.05);
                var highest = 0f;
                yield return Watch(1.6f, () => highest = Mathf.Max(highest, Size(energyCaption), Size(fuelCaption)));
                Assert.AreEqual(1, highest, "A ship at rest misses nothing");
                Assert.IsFalse(lowFuel.Moving || lowEnergy.Moving || closed.Moving, "No frame is spent on it");

                Work(ship);
                SetFuel(ship, 0.1);
                yield return Within(5, () => Size(fuelCaption) > 1.01f);
                // The numbers have rolled into place.
                yield return Watch(0.5f, () => { });
                var laid = 0;
                EventCallback<GeometryChangedEvent> count = _ => laid++;
                var watched = new[] { fuelCaption, energyCaption, fuel.parent, energy.parent, _flight.Q("fuel-value"), _flight.Q("energy-value") };
                foreach (var part in watched)
                {
                    part.RegisterCallback(count);
                }
                yield return Watch(3, () =>
                {
                    highest = Mathf.Max(highest, Size(fuelCaption));
                    Assert.AreEqual(Size(fuelCaption), Size(energyCaption), 0.001f, "Out of step");
                    Assert.That(Size(fuelCaption), NUnit.Framework.Is.InRange(1, 1.281f));
                    Assert.That(fuel.parent.resolvedStyle.scale.value.y, NUnit.Framework.Is.InRange(1, 1.261f));
                    Assert.AreEqual(1, fuel.parent.resolvedStyle.scale.value.x, "Its length is the value");
                    Assert.AreEqual(1, Size(_flight.Q("fuel-value")), "The number stands still");
                    Assert.LessOrEqual(fuelCaption.worldBound.xMax, fuel.parent.worldBound.xMin - 2.5f, "Room before the bar");
                    Assert.IsTrue(Shown(mark), "Never by colour and motion alone");
                    Assert.IsTrue(Size(fuelCaption) < 1.01f || Beat(tank).resolvedStyle.opacity > 0.01f, "Colour and size go together");
                });
                Assert.Greater(highest, 1.1f, "It beats");
                Assert.AreEqual(0, laid, "Laid out again");
                AssertColour(PaletteTests.Named("fuel-beat"), Beat(fuel).resolvedStyle.backgroundColor, "The bar at the top");
                AssertColour(PaletteTests.Named("energy-beat"), Beat(energy).resolvedStyle.backgroundColor, "The battery at the top");
                foreach (var part in watched)
                {
                    part.UnregisterCallback(count);
                }

                // Closed, the badge does it.
                yield return Fold(null, "ship-toggle", PanelSize.Icon);
                Assert.IsTrue(Says(badge, "warning", "energy"));
                Assert.IsTrue(!lowFuel.Moving && !lowEnergy.Moving && closed.Moving, "Only what can be seen");
                yield return Within(5, () => Size(badge) > 1.05f);
                yield return SetCharge(ship, 0.9);
                yield return Within(5, () => Says(badge, "warning", "fuel"));
                yield return Within(5, () => Size(badge) > 1.05f);
                Assert.AreEqual(1, Size(fuelCaption), "Nobody sees it");

                // Low all along, so it joins in as if it had never been closed.
                yield return Fold(null, "ship-toggle", PanelSize.Open);
                highest = 0;
                yield return Watch(3, () => highest = Mathf.Max(highest, Size(fuelCaption)));
                Assert.That(highest, NUnit.Framework.Is.InRange(1.1f, 1.181f), "No stronger beat");
                yield return Within(5, () => Size(fuelCaption) > 1.05f);
                SetFuel(ship, 1);
                yield return Within(5, () => !lowFuel.Moving && !lowEnergy.Moving && !closed.Moving);
                foreach (var part in new[] { fuelCaption, energyCaption, fuel.parent, energy.parent, badge })
                {
                    Assert.AreEqual(1, Size(part), $"{part.name} rests");
                    Assert.AreEqual(1, part.resolvedStyle.scale.value.y, $"{part.name} rests");
                }
                Assert.IsFalse(lowFuel.Moving || lowEnergy.Moving || closed.Moving, "All is well");
                Assert.AreEqual(0, Beat(tank).resolvedStyle.opacity + Beat(fuel).resolvedStyle.opacity + Beat(energy).resolvedStyle.opacity);

                // With less motion the sign beside the word says it alone.
                UiMotion.Reduced = true;
                SetFuel(ship, 0.1);
                yield return Within(5, () => Shown(mark));
                yield return LayoutSettles();
                Assert.LessOrEqual(mark.worldBound.xMax, fuel.parent.worldBound.xMin, "Clear of the bar");
                Assert.GreaterOrEqual(mark.worldBound.xMin, _flight.Q("fuel-label").worldBound.xMax, "Clear of the word");
                Assert.IsFalse(Shown(_flight.Q("energy").Q(className: "reading-low")), "There is enough of this");
                yield return Watch(1.6f, () => Assert.AreEqual((1f, 1f), (Size(fuelCaption), Size(badge)), "Nothing moves"));
                Assert.IsFalse(lowFuel.Moving || closed.Moving, "With less motion");

                // The commands have it on the one that helps, and the closed panel on its icon.
                var refuel = _flight.Q("refuel").Q(className: "command-low");
                foreach (var size in new[] { PanelSize.Open, PanelSize.Line })
                {
                    yield return ShowPage("commands");
                    yield return Fold(null, "ship-toggle", size);
                    Assert.IsTrue(Shown(refuel) && !badge.ClassListContains("fuel"), $"{size}: said once");
                }
                yield return Fold(null, "ship-toggle", PanelSize.Icon);
                Assert.IsTrue(Says(badge, "warning", "fuel", "low-still"));
                yield return Fold(null, "ship-toggle", PanelSize.Open);
                yield return ShowPage("details");
                SetFuel(ship, 1);
                yield return Within(5, () => !Shown(mark));
                yield return ShowPage("commands");
                Assert.IsFalse(Shown(refuel));
            }
            finally
            {
                UiMotion.Reduced = false;
            }
        }

        // A battery between low and safe is short only if it was low before, and that goes with its ship and its game.
        [UnityTest]
        public IEnumerator Flight_NobodyRemembersWhatWasShortOnceNoShipIsChosen()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            var ship = Ship(World);
            HoldBattery(ship);
            Work(ship);
            var flight = World.World.GetExistingSystemManaged<SalvageHudSystem>();
            yield return SetCharge(ship, 0.25);
            Assert.IsFalse(flight.ShortOfEnergy);
            yield return SetCharge(ship, 0.1);
            yield return SetCharge(ship, 0.25);
            Assert.IsTrue(flight.ShortOfEnergy, "Not safe yet");
            using var query = World.CreateEntityQuery(typeof(ShipSelection));
            query.SetSingleton(default(ShipSelection));
            yield return null;
            yield return null;
            query.SetSingleton(new ShipSelection { Ship = ship });
            yield return null;
            yield return null;
            Assert.IsFalse(flight.ShortOfEnergy);

            // As when a game is loaded: the flight starts anew, and its ships are others.
            yield return SetCharge(ship, 0.1);
            var remembered = (HashSet<Entity>)typeof(SalvageHudSystem).GetField("_short", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(flight);
            Assert.AreEqual(1, remembered.Count);
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return Within(30, () => !World.Exists(ship));
            yield return Within(5, () => remembered.Count == 0);
        }

        private static Pulse PulseOf(string name)
        {
            var field = typeof(SalvageHud).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, name);
            return (Pulse)field.GetValue(GameObject.Find("Commands").GetComponent<SalvageHud>());
        }

        private static ShipFrame Panel()
        {
            var field = typeof(SalvageHud).GetField("_frame", BindingFlags.Instance | BindingFlags.NonPublic);
            return (ShipFrame)field.GetValue(GameObject.Find("Commands").GetComponent<SalvageHud>());
        }

        private static float Size(VisualElement element)
        {
            return element.resolvedStyle.scale.value.x;
        }

        private static VisualElement Beat(VisualElement element)
        {
            return element.Children().Single(child => child.ClassListContains("beat"));
        }

        private static IEnumerator Watch(float seconds, Action look)
        {
            var end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                look();
                yield return null;
            }
        }
    }
}
