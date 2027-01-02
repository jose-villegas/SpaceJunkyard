using System;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpaceJunkyard.Presentation.Models
{
    // Puts a stored game into the flight once its scene is there, before anything in it moves.
    // Not in App beside AutoSaveSystem: it dresses the ships in their clay, which App does not know.
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(GameInitializer))]
    [UpdateAfter(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(LedgerSystem))]
    internal partial class GameLoadSystem : SystemBase
    {
        private FleetClay _coming;
        private ShipCatalog _catalog;

        // The stored state that did not make it into the flight. Until the next one is on its way.
        internal string Refused { get; private set; }
        internal bool Awaiting => _coming != null;

        protected override void OnCreate()
        {
            RequireForUpdate<ComingGame>();
        }

        protected override void OnUpdate()
        {
            if (_coming == null || !GameRestore.IsReady(EntityManager))
            {
                return;
            }
            var coming = _coming;
            _coming = null;
            try
            {
                GameRestore.Apply(EntityManager, coming.Save, _catalog,
                    design => ShipClay.FlightReach(ShipClay.Build(design)), number => coming.Drive(number).Balance);
                World.GetExistingSystemManaged<ClayShipSystem>().ForgetPictures();
                Dress(coming);
                Cancel();
            }
            catch (Exception problem)
            {
                // Still on its way as far as the others know: no ship comes in its place, and nothing is saved over it.
                Debug.LogException(problem);
                Refused = coming.Revision;
                SceneManager.LoadSceneAsync(SceneNames.Launcher);
            }
            finally
            {
                coming.Dispose();
            }
        }

        protected override void OnDestroy()
        {
            _coming?.Dispose();
        }

        // Only once the clay is ready. It belongs to this system from here on. Open the flight right after.
        internal void Await(FleetClay coming, ShipCatalog catalog)
        {
            Cancel();
            _coming = coming;
            _catalog = catalog;
            EntityManager.CreateSingleton<ComingGame>();
        }

        // A new game takes the place of one that is still on its way.
        internal void Cancel()
        {
            Refused = null;
            _coming?.Dispose();
            _coming = null;
            using var waiting = EntityManager.CreateEntityQuery(typeof(ComingGame));
            EntityManager.DestroyEntity(waiting);
        }

        private void Dress(FleetClay clay)
        {
            using var query = EntityManager.CreateEntityQuery(typeof(ShipNumber), typeof(ShipDesign));
            using var ships = query.ToEntityArray(Allocator.Temp);
            foreach (var ship in ships)
            {
                var design = EntityManager.GetComponentData<ShipDesign>(ship).Number;
                var drive = clay.Drive(design);
                // During a borrowed burn, show the existing engines evenly until the design is refitted.
                for (var i = 0; !drive.Balance.Flies && i < drive.Engines.Length; i++)
                {
                    drive.Engines[i].Throttle = 1;
                }
                ClayShipSystem.Fit(EntityManager, ship, clay.Copy(design), clay.TakePicture(design), drive);
                if (EntityManager.HasComponent<EngineExhaust>(ship))
                {
                    var exhaust = EntityManager.GetComponentData<EngineExhaust>(ship);
                    exhaust.Relight(ShipFlight.Of(EntityManager.GetComponentData<OrbitTransfer>(ship), default));
                    EntityManager.SetComponentData(ship, exhaust);
                }
            }
        }
    }
}
