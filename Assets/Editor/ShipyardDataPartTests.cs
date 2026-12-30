using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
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
            yield return TestClock.Trip(60, () => Stretch(ship) > 4.99f);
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

        // How long the first flame is, 1 as it is modelled.
        private static float Stretch(Entity ship)
        {
            return World.GetComponentData<PostTransformMatrix>(World.GetBuffer<ExhaustPlume>(ship)[0].Flame).Value.c0.x;
        }

        // The place where the plume is modelled to leave a nozzle is at the part's own, however long the flame is.
        private static void CheckFlames(Entity ship, ShipPart[] engines)
        {
            var plumes = World.GetBuffer<ExhaustPlume>(ship);
            Assert.AreEqual((2, 2), (engines.Length, plumes.Length));
            for (var i = 0; i < engines.Length; i++)
            {
                var (engine, flame) = (engines[i], plumes[i].Flame);
                var pose = math.mul(World.GetComponentData<LocalTransform>(flame).ToMatrix(),
                    World.GetComponentData<PostTransformMatrix>(flame).Value);
                AssertNear(engine.Position + engine.Rotation * Vector3.right * DataParts.Nozzle, math.transform(pose, new float3(1.05f, 0, 0)));
            }
        }
    }
}
