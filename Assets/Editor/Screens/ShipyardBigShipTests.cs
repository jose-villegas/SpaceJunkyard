using System.Collections;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        // Numbers follow the language of the game, not of the device. Too little to count still says that there is some.
        [UnityTest]
        public IEnumerator FlightsAndGainsReadRightInEveryLanguageAndForHeavyShips()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var text = (Localizer)LocalizerHost.Current;
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                LoadMochi();
                yield return null;
                Assert.AreEqual("+2.8", Gain());
                text.Use(text.Set.Find("de"));
                Assert.AreEqual("+2,8", Gain());
                text.Use(text.Source);
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Tap("hold.large");
                yield return null;
                StringAssert.DoesNotContain(",", Gain());
                System.Globalization.CultureInfo.CurrentCulture = culture;

                // Every part but the last, so that there is room for one more tank.
                OpenDesign(BigShipTests.Brimful(ShipBlueprintTests.Mochi(), ShipBlueprint.MaxParts - 1));
                yield return null;
                Assert.AreEqual("< 0.1", Gain());

                var heavy = ShipBlueprintTests.Mochi();
                for (var i = 0; i < 7; i++)
                {
                    heavy.Parts.Add(ShipLaunchTests.Part("hold.large", new Vector3(i % 5 - 2, 1.8f, i / 5 * 3 - 1.5f)));
                }
                OpenDesign(heavy);
                yield return Rolled();
                Assert.AreEqual(0, _yard.Draft.Specs.FlightsPerRefuel);
                Assert.IsTrue(FirstTrip.CanFinish(_yard.Draft.Specs), "It refuels before the sale");
                Assert.AreEqual("< 1", _root.Q<Label>("flights").text);
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = culture;
                text.Use(text.Source);
            }

            string Gain()
            {
                return _root.Q("tank.standard").Q<Label>("effect").text;
            }
        }

        private static readonly ManualResetEventSlim Gate = new(true);

        private PanelSettings _phone;

        [UnityTest]
        public IEnumerator FullShipIsBuiltSavedLaunchedAndRefitted()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            foreach (var id in Essentials)
            {
                Tap(id);
            }
            // Tanks land under the hull, so a few boosters down there keep the push in balance.
            for (var count = Count(); count < 16; count++)
            {
                Tap(count < 12 ? "tank.standard" : "drive.booster");
            }
            Assert.AreEqual(16, Count());
            Assert.AreEqual(0, CrowdedParts(), "Tapped parts must not land on top of each other");
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            // Then as many as a ship may hold.
            OpenDesign(BigShipTests.Brimful(JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_yard.Draft.Blueprint))));
            Assert.AreEqual(ShipBlueprint.MaxParts, Count());
            var before = JsonUtility.ToJson(_yard.Draft.Blueprint);
            Tap("tank.standard");
            Assert.AreEqual("No room for more parts", Status());
            // The same for a part pulled out of the tray.
            Touch(0, _root.Q("hold.large").worldBound.center, TouchPhase.Began);
            Touch(0, At(Vector3.zero), TouchPhase.Moved);
            Touch(0, At(Vector3.zero), TouchPhase.Ended);
            Assert.AreEqual("No room for more parts", Status());
            Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint));

            var design = BigShipTests.Full();
            design.Parts[3].Join = ClayJoin.Hard;
            OpenDesign(design);
            AssertSpecs("$2150", "$850", "64", "7");
            Assert.AreEqual("-", _root.Q<Label>("burn").text, "Not before its engines are balanced");
            Press("save");
            yield return StartOver();
            OpenSaved();
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));
            yield return Settle();
            _specs = _yard.Draft.Specs;
            Assert.AreEqual(16 / 5.83f, _specs.BurnSeconds, 0.02f, "The upper boosters throttle down a little");
            Assert.AreEqual(System.FormattableString.Invariant($"{Mathf.Round((float)_specs.FullBurnSeconds * 100) / 100} s"),
                _root.Q<Label>("burn").text);
            Press("launch");
            yield return EnterFlight();
            var ship = Ship(World);
            Assert.AreEqual(850, Cash(World));
            ShipBlueprintTests.AssertFliesLike(_specs, World, ship);
            CheckAssembly(World, ship, design, Clay());
            CheckClay(design);
            Assert.AreEqual(6, World.GetBuffer<EngineNozzle>(ship).Length);
            yield return CollectPocket();
            OrderFlight("sell");
            yield return AwaitBerth();
            Assert.Greater(Cash(World), 850);
            var cash = Cash(World);

            yield return OpenBay();
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));
            yield return RoomMade();

            // A tank swapped for a large hold costs more than the cash, and the habitat says no. Nothing may be lost.
            SelectPart("tank.standard");
            Press("remove");
            Tap("hold.large");
            Assert.AreEqual(17, Count());
            Assert.AreNotEqual("$0", _root.Q<Label>("cost").text);
            var refused = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var snapshot = Snapshot(ship);
            SetCash(1);
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            Press("launch");
            yield return Within(5, () => Status() == "The habitat could not refit this ship");
            Assert.AreEqual(("error", "ready"), (Levels(), Look()), "The ship itself is fine");
            Assert.IsTrue(_root.enabledInHierarchy);
            Assert.AreEqual(1, Cash(World));
            Assert.AreEqual(snapshot, Snapshot(ship));
            Assert.AreEqual(64, World.GetComponentData<ShipCargo>(ship).Capacity);
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(ShipDesign.Read(World, ship, design.Name)));
            Assert.AreEqual(refused, JsonUtility.ToJson(_yard.Draft.Blueprint));
            SetCash(cash);
            yield return StartOver();
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));
            yield return RoomMade();

            // One tank makes way for a second hold.
            SelectPart("tank.standard");
            Press("remove");
            Tap("hold.standard");
            Assert.AreEqual(17, Count());
            var place = Part(16).Position;
            Press("offset");
            yield return null;
            yield return null;
            var side = place.z < 0 ? -1 : 1;
            Drag(Arrow(2), Arrow(2) + (At(place + Vector3.forward) - At(place)) * (20 * side));
            Assert.AreEqual(side * ShipBlueprint.Reach.z, Part(16).Position.z, 1e-4f, "As far out as it goes");
            Press("undo");
            AssertSpecs("$0", $"${cash}", "88", "5");
            yield return Settle();
            design = JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_yard.Draft.Blueprint));
            Press("launch");
            yield return LeaveBay();
            Assert.AreEqual(cash, Cash(World));
            Assert.AreEqual(88, World.GetComponentData<ShipCargo>(ship).Capacity);
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(ShipDesign.Read(World, ship, design.Name)));
            CheckClay(design);
        }

        // The whole way with as many parts as a ship may have: launched, a delivery, and a refit that swaps a tank.
        [UnityTest]
        public IEnumerator AShipOfTheMostPartsDeliversAndIsRefitted()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(30000);
            var design = BigShipTests.Loaded();
            OpenDesign(design);
            yield return Settle();
            Assert.AreEqual(ShipBlueprint.MaxParts, Count());
            Assert.AreEqual("All systems fitted", Status());
            Press("launch");
            yield return EnterFlight();
            var ship = Ship(World);
            CheckClay(design);
            yield return CollectPocket();
            var cash = Cash(World);
            OrderFlight("sell");
            yield return AwaitBerth();
            Assert.Greater(Cash(World), cash);

            yield return OpenBay();
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));
            yield return RoomMade();
            // The tap picks whatever is in front, so make sure that it is a tank.
            SelectPart("tank.standard");
            Assert.AreEqual("tank.standard", Part(Hidden<int>("_selected")).Id, "Picked another part");
            Press("remove");
            Tap("hold.standard");
            Assert.AreEqual(ShipBlueprint.MaxParts, Count());
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            design = JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_yard.Draft.Blueprint));
            Press("launch");
            yield return LeaveBay();
            Assert.AreEqual(88, World.GetComponentData<ShipCargo>(ship).Capacity);
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(ShipDesign.Read(World, ship, design.Name)));
            CheckClay(design);
        }

        [UnityTest]
        public IEnumerator EveryPairOfWingsFollowsTheSunInOrbit()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(3000);
            var design = BigShipTests.ManyWings();
            // Its boosters sit low. Two above bring the push into balance.
            design.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(0.75f, 1.3f, 0.85f)));
            design.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(0.75f, 1.3f, -0.85f)));
            OpenDesign(design);
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            Press("launch");
            yield return EnterFlight();
            CheckAssembly(World, Ship(World), design, Clay());
        }

        [UnityTest]
        public IEnumerator PartsHighAndLowStayWithinReachOfTouchAndMouse()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            var screen = new RenderTexture(1600, 720, 24);
            try
            {
                yield return UsePhone(screen);
                var usual = _camera.orthographicSize;
                OpenDesign(ShipBlueprintTests.Mochi());
                yield return RoomMade();
                Assert.AreEqual(usual, _camera.orthographicSize, "Ships that fitted before keep their view");
            yield return StartOver();
                Tap("tank.standard");
                var home = Part(1).Position;
                Press("offset");
                yield return null;
                yield return null;
                Drag(Arrow(1), Arrow(1) + Vector2.down * 1000);
                Assert.AreEqual(ShipBlueprint.Reach.y, Part(1).Position.y);
                yield return RoomMade();
                Drag(Arrow(1), Arrow(1) + Vector2.up * 1000);
                Assert.AreEqual(-ShipBlueprint.Reach.y, Part(1).Position.y);
                Press("undo");
                Press("undo");
                AssertNear(home, Part(1).Position);

                // The wheel lifts whatever the mouse holds, also off the clay.
                yield return RoomMade();
                Press("place");
                // It is hidden under the hull, where a drag takes only the part chosen before.
                Choose(home);
                Mouse(EventType.MouseDown, At(home));
                for (var i = 0; i < 40; i++)
                {
                    Wheel(At(home), -1);
                }
                Mouse(EventType.MouseUp, At(home));
                Assert.Greater(Vector3.Distance(home, Part(1).Position), 0.04f);
                Assert.AreEqual(2, Count());
                yield return Settle();
                StringAssert.Contains("Not attached: Fuel tank", Status());

                // One part at each end of the workspace, all the way up and down.
                var corners = ShipBlueprintTests.Mochi();
                corners.Parts.RemoveRange(1, corners.Parts.Count - 1);
                var edge = 0.75f * ShipBlueprint.Reach;
                foreach (var x in new[] { -edge.x, 0, edge.x })
                {
                    foreach (var y in new[] { -ShipBlueprint.Reach.y, ShipBlueprint.Reach.y })
                    {
                        foreach (var z in new[] { -edge.z, edge.z })
                        {
                            corners.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(x, y, z)));
                        }
                    }
                }
                OpenDesign(corners);
                yield return RoomMade();
                Assert.Greater(_camera.orthographicSize, usual);
                var bench = Bench();
                var (left, right, top, bottom) = (bench.xMin, bench.xMax, bench.yMin, bench.yMax);
                for (var i = 1; i < Count(); i++)
                {
                    var spot = At(Part(i).Position);
                    Assert.IsTrue(spot.x > left && spot.x < right && spot.y > top && spot.y < bottom,
                        $"{Part(i).Position} is hidden at {spot}, outside {left}-{right}, {top}-{bottom}");
                }
                // The topmost and the lowest, with one finger each time.
                var followed = 0;
                foreach (var index in new[] { 4, 9 })
                {
                    var from = Part(index).Position;
                    Touch(0, At(from), TouchPhase.Began);
                    Touch(0, At(from), TouchPhase.Ended);
                    Assert.IsTrue(_root.Q("remove").enabledSelf);
                    followed += CarryAndPutBack(index, new Vector3(0.2f, 0, 0)) ? 1 : 0;
                }
                Assert.Greater(followed, 0, "Every part waited");

                // Looking around and zooming keep working, and a tall part still goes back on the tray.
                var empty = new Vector2((left + right) / 2, bottom - 4);
                var turn = Eye.rotation;
                // With a part chosen the finger would move that.
                Tap(empty);
                Drag(empty, empty + Vector2.right * 40);
                Assert.Greater(Quaternion.Angle(turn, Eye.rotation), 5);
                var size = _camera.orthographicSize;
                Wheel(empty, -1);
                yield return null;
                Assert.Less(_camera.orthographicSize, size);
                var count = Count();
                Drag(At(Part(4).Position), _root.Q("tank.standard").worldBound.center);
                Assert.AreEqual(count - 1, Count());
                yield return StartOver();
                yield return RoomMade();
                Wheel(empty, 1);
                yield return null;
                Assert.AreEqual(usual, _camera.orthographicSize, 0.05f, "The view comes back");
            }
            finally
            {
                PutPhoneAway(screen);
            }
        }

        [UnityTest]
        public IEnumerator AHeldPartNeverMovesTheView()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            OpenDesign(Boosters(1));
            var screen = new RenderTexture(1600, 720, 24);
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                // A bench with rows of buttons above and below it, so a part at the top of the area needs more room: the
                // largest size, with the design panel folded under its own buttons and Launch.
                UiSize.Choose(130);
                yield return UsePhone(screen);
                if (Shown(_root.Q("design")))
                {
                    Press("design-toggle");
                }
                yield return RoomMade();
                Assert.Less(Bench().height, 0.8f * _root.panel.visualTree.layout.height, $"bench {Bench()}");
                Hold(1);
                yield return RoomMade();
                var size = _camera.orthographicSize;
                var home = Part(1).Position;
                Press("offset");
                yield return null;
                yield return null;
                var grip = Arrow(1);
                Touch(0, grip, TouchPhase.Began);
                Touch(0, grip + Vector2.down * 1000, TouchPhase.Moved);
                Assert.AreEqual(ShipBlueprint.Reach.y, Part(1).Position.y);
                for (var i = 0; i < 5; i++)
                {
                    yield return null;
                    Assert.AreEqual(size, _camera.orthographicSize);
                }
                Touch(0, grip + Vector2.down * 1000, TouchPhase.Ended);
                Press("turn");
                yield return DragRing(1, 20, 60);
                yield return RoomMade();
                Assert.Greater(_camera.orthographicSize, size);
            }
            finally
            {
                UiSize.Choose(saved ?? 100);
                if (saved == null)
                {
                    Preferences.Store.Delete(SizePreference);
                    Preferences.Store.Save();
                }
                PutPhoneAway(screen);
            }
        }

        [UnityTest]
        public IEnumerator RapidEditsShareOneCheckAndOnlyTheNewestCounts()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            try
            {
                // The held-up check says that everything is fine. The ship on the bench by then is not.
                var slow = HoldCheck(true);
                SelectPart("hold.standard");
                for (var i = 0; i < 6; i++)
                {
                    Press("blend");
                    AssertSameCheck(slow);
                }
                var loose = ShipBlueprintTests.LooseTank();
                OpenDesign(loose);
                AssertSameCheck(slow);
                Press("launch");
                yield return null;
                yield return null;
                AssertSameCheck(slow);
                Assert.IsTrue(_yard.Checking);
                Assert.AreEqual("Checking", Status());
                Gate.Set();
                yield return Settle();
                yield return null;
                Assert.AreEqual(0, Launches(), "An old verdict let a loose ship go");
                Assert.AreEqual("Not attached: Fuel tank", Status());

                // The other way round: the old verdict is bad, and the launch waits for the good one.
                slow = HoldCheck(false);
                OpenDesign(ShipBlueprintTests.Mochi());
                // Back where it was, but an edit all the same.
                SelectPart("hold.standard");
                Press("blend");
                Press("blend");
                Press("launch");
                AssertSameCheck(slow);
                yield return null;
                Assert.AreEqual(0, Launches());
                Gate.Set();
                yield return Settle();
                Assert.AreEqual(1, Launches());
                yield return EnterOrbit();
                Assert.AreEqual(200, Cash(World));
            }
            finally
            {
                Gate.Set();
            }
        }

        [UnityTest]
        public IEnumerator LeavingTheYardDoesNotWaitForACheck()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            try
            {
                HoldCheck(true);
                OpenDesign(ShipBlueprintTests.Mochi("hold.large"));
                Press("launch");
                yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
                Assert.IsFalse(Gate.IsSet, "The old check still runs");
                Gate.Set();
                yield return null;
                yield return null;
                Assert.AreEqual(0, Launches());
                yield return SceneManager.LoadSceneAsync(SceneNames.Shipyard);
                yield return EnterYard();
                AssertSpecs("$0", "$1000", "0", "0");
                yield return Settle();
            }
            finally
            {
                Gate.Set();
            }
        }

        // Opens the yard with more money than a new game has.
        private IEnumerator OpenRichYard(int funds)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var budget = new YardBudget(funds);
            typeof(Shipyard).GetField("_budget", hidden).SetValue(_yard, budget);
            var hud = Hidden<ShipyardHud>("_hud");
            typeof(ShipyardHud).GetField("_budget", hidden).SetValue(hud, budget);
        }

        // Lays the yard out as on a landscape screen of this shape. Batch mode has a screen of its own shape.
        private IEnumerator UsePhone(RenderTexture screen)
        {
            _phone = _yard.GetComponent<UIDocument>().panelSettings;
            _phone.targetTexture = screen;
            _camera.targetTexture = screen;
            yield return Within(10, () =>
            {
                var size = _root.panel.visualTree.layout.size;
                return Mathf.Abs(size.x / size.y - (float)screen.width / screen.height) < 0.01f && _root.Q("modes").worldBound.yMax <= size.y;
            });
            yield return RoomMade();
        }

        private void PutPhoneAway(RenderTexture screen)
        {
            if (_phone != null)
            {
                _phone.targetTexture = null;
            }
            if (_camera != null)
            {
                _camera.targetTexture = null;
            }
            screen.Release();
        }

        // Replaces whatever runs with a check of the design on the bench that ends when the gate opens.
        private object HoldCheck(bool good)
        {
            Gate.Reset();
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            object boxed = new ShipCheck(good ? ShipBlueprintTests.Mochi() : new ShipBlueprint
            {
                Version = ShipBlueprint.CurrentVersion, Name = "Loose",
                Parts = { ShipLaunchTests.Part("tank.standard", new Vector3(-2.6f, 2, 2.7f)) }
            }, ShipBlueprintTests.Catalog());
            var job = typeof(ShipCheck).GetField("_job", hidden);
            job.SetValue(boxed, new GateJob().Schedule((JobHandle)job.GetValue(boxed)));
            JobHandle.ScheduleBatchedJobs();
            var yard = typeof(Shipyard).GetField("_check", hidden);
            ((ShipCheck)yard.GetValue(_yard)).Dispose();
            yard.SetValue(_yard, boxed);
            return Job(boxed);
        }

        private void AssertSameCheck(object expected)
        {
            Assert.IsTrue(expected.Equals(Job(Hidden<ShipCheck>("_check"))), "Another check started next to the running one");
        }

        private static object Job(object check)
        {
            return typeof(ShipCheck).GetField("_job", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(check);
        }

        // Waits until the camera has finished drawing back or coming closer.
        private IEnumerator RoomMade()
        {
            // The zoom, and where the camera stands, which follows the bench aside in the compact layout.
            var last = (-1f, Vector3.positiveInfinity);
            yield return Within(10, () =>
            {
                var now = (_camera.orthographicSize, _camera.transform.position);
                var still = last == now;
                last = now;
                return still;
            });
        }

        // Pairs of parts that share a spot.
        private int CrowdedParts()
        {
            var crowded = 0;
            for (var i = 1; i < Count(); i++)
            {
                for (var j = i + 1; j < Count(); j++)
                {
                    crowded += Vector3.Distance(Part(i).Position, Part(j).Position) < 0.5f ? 1 : 0;
                }
            }
            return crowded;
        }

        private void Mouse(EventType type, Vector2 position)
        {
            var mouse = new Event { type = type, mousePosition = position, clickCount = 1 };
            using EventBase pointer = type == EventType.MouseDown ? PointerDownEvent.GetPooled(mouse) : PointerUpEvent.GetPooled(mouse);
            _root.panel.visualTree.SendEvent(pointer);
        }

        private void Wheel(Vector2 position, float notches)
        {
            using var wheel = WheelEvent.GetPooled(new Event
            {
                type = EventType.ScrollWheel, mousePosition = position, delta = new Vector2(0, notches)
            });
            wheel.target = _root.Q("space");
            _root.Q("space").SendEvent(wheel);
        }

        // Not compiled by Burst, so it may wait for the test.
        private struct GateJob : IJob
        {
            public void Execute()
            {
                Gate.Wait(20000);
            }
        }
    }
}
