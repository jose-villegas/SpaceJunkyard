using System.Text;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;

namespace SpaceJunkyard.World.Ships
{
    // The player's ships in the order they were bought. A number is never used again within a game, even after its ship is gone.
    internal struct ShipNumber : IComponentData
    {
        public int Value;
    }

    // What ships are made from, and where the first one starts.
    internal struct ShipSlip : IComponentData
    {
        public Entity Prefab;
        public Entity Body;
        public Orbiter Start;
        public int MostShips;
        // The scene has had its first ship.
        public bool Used;

        internal readonly Entity Build(EntityManager manager, Orbiter start, int number)
        {
            var ship = manager.Instantiate(Prefab);
            manager.AddComponentData(ship, start);
            manager.AddComponentData(ship, new OrbiterPoint(Body));
            manager.AddComponentData(ship, new ShipNumber { Value = number });
            return ship;
        }
    }

    // A stored game is on its way into the flight that opens, and brings all of its ships.
    internal struct ComingGame : IComponentData
    {
    }

    // A new ship. It waits in the ECS world, which outlives the scene change.
    internal struct ShipLaunch : IComponentData
    {
        public Deal Deal;
        public ShipName Name;
        public ShipSpecs Specs;
        // Asked to build it. The first ship of a game has none, as its flight has yet to load.
        public StationId Station;
        // The first ship of a game brings the money to start with. Later ones are paid from what is there.
        public bool NewGame;
        public long Funds;
        // What the player said yes to for a later one, with the fee of the berth. It is built for that or not at all.
        public int Agreed;
        // Set once the ship is in orbit.
        public Entity Ship;

        internal readonly bool Due => Deal.Accepted && !Deal.Repeated && Ship == Entity.Null;

        // Starts a new game. Only the latest one counts.
        internal static Entity Request(EntityManager manager, ShipLaunch launch)
        {
            using var waiting = manager.CreateEntityQuery(typeof(ShipLaunch));
            manager.DestroyEntity(waiting);
            // A refit that was still open belongs to the game being left.
            RefitBay.Close(manager);
            using var refits = manager.CreateEntityQuery(typeof(ShipRefit));
            manager.DestroyEntity(refits);
            launch.NewGame = true;
            return Add(manager, launch);
        }

        // Asks a station for one more ship like this one. It gets a number of its own once it is built.
        internal static Entity RequestTwin(EntityManager manager, Entity model, StationId station, int agreed)
        {
            var request = Add(manager, new ShipLaunch
            {
                Name = ShipName.From(ModelName(manager, model)), Station = station, Agreed = agreed,
                // A design that no longer flies is refused.
                Specs = manager.HasComponent<Grounded>(model) ? default : ShipSpecs.Of(manager, model)
            });
            ShipDesign.Copy(manager, model, request);
            return request;
        }

        // Mochi, Mochi 2, Mochi 3. Long names give way so that the number always shows.
        internal static string Number(string name, int number)
        {
            var suffix = $" {number}";
            while (Encoding.UTF8.GetByteCount(name + suffix) > FixedString64Bytes.UTF8MaxLengthInBytes)
            {
                name = name[..^(name.Length > 1 && char.IsLowSurrogate(name[^1]) ? 2 : 1)];
            }
            return name + suffix;
        }

        // What a ship and its twins are called without their numbers.
        internal static string ModelName(EntityManager manager, Entity ship)
        {
            var name = manager.GetComponentData<ShipName>(ship).Value.ToString();
            return manager.HasComponent<ShipNumber>(ship) ? Unnumbered(name, manager.GetComponentData<ShipNumber>(ship).Value) : name;
        }

        // Takes off only what Number put there. The first ship of a game gets none, and any other is part of what the player wrote.
        internal static string Unnumbered(string name, int number)
        {
            var suffix = $" {number}";
            return number > 1 && name.Length > suffix.Length && name.EndsWith(suffix, System.StringComparison.Ordinal)
                ? name[..^suffix.Length] : name;
        }

        private static Entity Add(EntityManager manager, ShipLaunch launch)
        {
            launch.Deal = Ledger.Ask(manager);
            var request = manager.CreateEntity();
            manager.AddComponentData(request, launch);
            return request;
        }
    }

    // Delivers paid ships once the flight has loaded, and shows the player the latest.
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(LedgerSystem))]
    internal partial struct ShipLaunchSystem : ISystem
    {
        private EntityQuery _launches;
        private BerthSearch _berths;

        public void OnCreate(ref SystemState state)
        {
            _launches = SystemAPI.QueryBuilder().WithAll<ShipLaunch>().Build();
            _berths = new BerthSearch(state.EntityManager);
            // WorldSubScene can finish loading several frames after SampleScene opens.
            state.RequireForUpdate<ShipSlip>();
            state.RequireForUpdate<ShipSelection>();
            state.RequireForUpdate<Ledger>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var manager = state.EntityManager;
            using var requests = _launches.ToEntityArray(Allocator.Temp);
            foreach (var request in requests)
            {
                var launch = manager.GetComponentData<ShipLaunch>(request);
                if (!launch.Due)
                {
                    continue;
                }
                var slip = SystemAPI.GetSingleton<ShipSlip>();
                var built = _berths.TryFind(manager, request, slip.Body, out var berth);
                launch.Ship = Build(ref state, built ? berth.Orbit : slip.Start);
                manager.SetComponentData(request, launch);
                var name = launch.Name.Value.ToString();
                launch.Specs.Outfit(manager, launch.Ship,
                    launch.NewGame ? name : ShipLaunch.Number(name, manager.GetComponentData<ShipNumber>(launch.Ship).Value));
                if (manager.HasComponent<ShipDesign>(request))
                {
                    ShipDesign.Copy(manager, request, launch.Ship);
                }
            }
            // The flight opened without a launch, as from the editor. It comes with the ship as authored.
            if (requests.Length == 0 && !SystemAPI.GetSingleton<ShipSlip>().Used && !SystemAPI.HasSingleton<ComingGame>())
            {
                Build(ref state, SystemAPI.GetSingleton<ShipSlip>().Start);
            }
        }

        private Entity Build(ref SystemState state, Orbiter start)
        {
            var slip = SystemAPI.GetSingleton<ShipSlip>();
            slip.Used = true;
            SystemAPI.SetSingleton(slip);
            var number = ++SystemAPI.GetSingletonRW<Ledger>().ValueRW.LastShip;
            var ship = slip.Build(state.EntityManager, start, number);
            SystemAPI.SetSingleton(new ShipSelection { Ship = ship });
            return ship;
        }
    }
}
