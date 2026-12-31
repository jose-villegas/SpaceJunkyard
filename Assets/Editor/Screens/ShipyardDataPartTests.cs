using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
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
        // The whole way of a part: tray, bench, join, check, launch, flight and refit. LeaveYard takes the parts out again.
        [UnityTest]
        public IEnumerator PartsMadeOnlyOfDataGoAllTheWay()
        {
            yield return new EnterPlayMode();
            DataParts.PutIn();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            foreach (var id in DataParts.Ids)
            {
                var card = _root.Q(id);
                Assert.IsNotNull(card, id);
                Assert.IsNotNull(card.Q("thumb").style.backgroundImage.value.sprite, id);
                Assert.AreEqual(id, card.tooltip, "Without a translation its ID stands for it");
            }

            // By key, as the last cards lie below the edge of the tray.
            Hands("Count", 2);
            Press(DataParts.Engine);
            Hands("Count", 1);
            _yard.FinishTaps();
            AssertJoin(true);
            Press("blend");
            AssertJoin(false);
            Assert.AreEqual(ClayJoin.Hard, Part(1).Join);
            Press("blend");
            foreach (var id in new[] { DataParts.Tank, "solar.wing", "solar.wing", "collector.scoop", DataParts.Hold })
            {
                Press(id);
            }
            yield return Settle();
            AssertSpecs("$800", "$200", "24", "3");
            Assert.AreEqual("All systems fitted", Status());

            var loose = JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_yard.Draft.Blueprint));
            loose.Parts[3].Position = new Vector3(-0.2f, -2, 0);
            var inspection = ShipLaunchTests.Inspect(loose);
            Assert.AreEqual(1, inspection.Loose.Count);
            Assert.IsTrue(inspection.Loose.Contains(3), "The check knows how far the tank reaches");

            var engines = new[] { Part(1), Part(2) };
            Press("launch");
            yield return EnterFlight();
            var ship = Ship(World);
            PressFlight("speed-120");
            yield return TestClock.Trip(60, () => _flight.Q("collect").enabledSelf);
            OrderFlight("collect");
            yield return TestClock.Trip(60, () => World.GetComponentData<EngineExhaust>(ship).Visible);
            CheckFlames(ship, engines);
            yield return TestClock.Trip(120, () => World.GetComponentData<ShipCargo>(ship).Count > 0 &&
                World.GetComponentData<Collector>(ship).Phase == CollectionPhase.Idle);

            yield return Sell(ship, 24);
            yield return OpenBay();
            Press(DataParts.Tank);
            yield return Settle();
            Assert.IsTrue(_yard.Draft.Specs.Flightworthy);
            Press("launch");
            yield return LeaveBay();
            yield return null;
            var refitted = ShipDesign.Read(World, ship, "Test");
            Assert.AreEqual(2, refitted.Parts.Count(part => part.Id == DataParts.Tank));
            CheckFlames(ship, refitted.Parts.Where(part => part.Id == DataParts.Engine).ToArray());
        }

        // The flame starts at the part's own nozzle, however long it is.
        private static void CheckFlames(Entity ship, ShipPart[] engines)
        {
            var plumes = World.GetBuffer<EngineNozzle>(ship);
            var drive = World.GetBuffer<ShipEngine>(ship);
            Assert.AreEqual((2, 2), (engines.Length, plumes.Length));
            for (var i = 0; i < engines.Length; i++)
            {
                var (engine, nozzle) = (engines[i], plumes[i]);
                AssertNear(engine.Position + engine.Rotation * Vector3.right * DataParts.Nozzle, nozzle.Root);
                Assert.Greater(EngineNozzle.Length(drive[nozzle.Engine].Throttle), 0);
            }
        }
    }
}
