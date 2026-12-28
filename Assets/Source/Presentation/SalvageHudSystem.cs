using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // The order there always was. Without it the names of the types decide.
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(AutoSaveSystem))]
    [UpdateBefore(typeof(ClayDeliverySystem))]
    internal partial class SalvageHudSystem : SystemBase
    {
        internal event System.Action<long> CashChanged;
        internal event System.Action SelectionChanged;
        internal event System.Action YardClosed;
        internal event System.Action<int> FuelChanged;
        internal event System.Action EnergyChanged;
        // How fast the time runs, or whether it does.
        internal event System.Action TimeChanged;
        internal event System.Action<Vector3, Orbiter, OrbitTransfer> OrbitChanged;
        // Every frame of the flight, once everything here is up to date.
        internal event System.Action Updated;
        internal event System.Action<float> ViewScaled;
        internal event Action<float> RingSized;
        // After the camera has had a chance to change the ring on this same trip sample.
        internal event Action ViewReady;
        internal event Action FleetChanged;
        // Why there is no new ship, or None if there is.
        internal event Action<Refusal> Bought;
        // Unless something changes, how often to look for an empty berth.
        private const float PriceSeconds = 0.25f;
        // Every ship that was short of energy when last looked at.
        private readonly HashSet<Entity> _short = new();
        private ShipName _name;
        private bool _designed;
        private bool _yardOpen;
        private float _viewScale = 1;
        private Entity _purchase;
        private BerthSearch _berths;
        private (Entity Ship, long Cash, int Ships) _priced;
        private float _nextPrice;
        private LastRefit _refit;
        private ClayShipSystem _clay;
        private List<FleetShip> _fleet = new();
        private List<FleetShip> _counted = new();
        private Entity _inView;
        private (OrderBlock Collect, OrderBlock Sell, OrderBlock Refit) _orders;

        internal OrbitExposure Exposure { get; } = new();
        internal List<float4> Stations { get; } = new(12);
        // From the screen, for what is drawn in space.
        internal OrbitColors Colors { get; set; }
        internal int Speed { get; private set; } = GameDynamics.Speeds[0];
        internal bool Paused { get; private set; }
        internal long Cash { get; private set; }
        internal int FuelPercent { get; private set; }
        internal int EnergyPercent { get; private set; }
        // The ship has an order but not the energy for its burns.
        internal bool LowBattery { get; private set; }
        // Its work waits for energy, for this reason or because the battery runs out.
        internal bool ShortOfEnergy { get; private set; }
        internal bool Sunlit { get; private set; }
        // The clock moves. Otherwise the engines are silent. The battery does not matter: braking may take the last of it.
        internal bool Running { get; private set; }
        // The engines show a flame. A fast-forwarded burn shows one for longer than it lasts.
        internal bool Burning { get; private set; }
        // The change of speed that the last step began, even if the burn was over within it.
        internal double Ignition { get; private set; }
        internal ShipCargo Cargo { get; private set; }
        internal bool CanCollect => Selected != Entity.Null && _orders.Collect == OrderBlock.None;
        internal bool CanSell => Selected != Entity.Null && _orders.Sell == OrderBlock.None;
        internal bool CanRefit => AtYard && _orders.Refit == OrderBlock.None;
        internal bool Busy => _orders.Collect == OrderBlock.Busy;
        // Waiting in a habitat's berth with a design it can change.
        internal bool AtYard => Berthed && _designed;
        internal bool Berthed { get; private set; }
        internal CargoSale Sale { get; private set; }
        // A refit is done with the sale that came before it.
        internal bool Paid => Sale.Number > _refit.Sale;
        internal TripPrediction Trip { get; } = new();
        // How far the selected ship's parts reach from its centre, or 0 before they are measured.
        internal float ShipRadius { get; private set; }
        // How far from the selected ship the farthest view must see, in world units. See FlightView.Reach.
        internal float Reach { get; private set; }
        // The planet that the selected ship goes round, seen from the ship. Without a planet its radius is 0.
        internal Vector3 PlanetFromShip { get; private set; }
        internal float PlanetRadius { get; private set; }
        // How much further the flight camera is than in the usual view. Guides keep their size on screen with it, from
        // the moment the camera moves.
        internal float ViewScale
        {
            get => _viewScale;
            set
            {
                if (_viewScale != value)
                {
                    _viewScale = value;
                    ViewScaled?.Invoke(value);
                }
            }
        }
        internal CollectionPhase Phase { get; private set; }
        internal Entity Selected { get; private set; }
        internal string SelectedName { get; private set; }
        // The player's ships in the order they were bought.
        internal IReadOnlyList<FleetShip> Fleet => _fleet;
        // From the first sale on, which pays for more ships.
        internal bool FleetKnown { get; private set; }
        // The charge of the player's other ships in percent, and whether their work waits for more.
        internal List<(Entity Ship, int Charge, bool Short)> Others { get; } = new();
        // For one more ship like the one in view, or 0 without a design to build from. A full fleet has one too.
        internal int AgainPrice { get; private set; }
        // There is the money and a free berth for it.
        internal bool CanBuyAgain => AgainBlock == Refusal.None;
        internal bool AgainTooDear => AgainBlock == Refusal.Money;
        // What is in the way of it, or nothing at all without a design.
        internal Refusal? AgainBlock { get; private set; }
        internal bool Buying => _purchase != Entity.Null;

        protected override void OnCreate()
        {
            _berths = new BerthSearch(EntityManager);
        }

        protected override void OnUpdate()
        {
            UpdateGlobals();
            if (_yardOpen)
            {
                // Nothing moves and the yard covers it all. The first frame after it closes catches up.
                return;
            }
            SystemAPI.TryGetSingleton<ShipSelection>(out var selection);
            var entity = selection.Resolve(EntityManager);
            if (entity != Selected && (entity == Entity.Null || !EntityManager.Exists(Selected)))
            {
                // No ship any more, or those of another game.
                _short.Clear();
            }
            if (entity == Entity.Null)
            {
                if (Selected != Entity.Null)
                {
                    Selected = Entity.Null;
                    SelectedName = null;
                    _name = default;
                    Cargo = default;
                    ReadBusiness(entity, default);
                    Trip.Update(default);
                    Phase = default;
                    ShipRadius = 0;
                    Reach = 0;
                    SelectionChanged?.Invoke();
                    OrbitChanged?.Invoke(default, default, default);
                }
                Running = Burning = false;
                Ignition = 0;
                UpdateFleet(entity);
                Updated?.Invoke();
                return;
            }
            UpdateSelection(entity);
            UpdateBurn(entity);
            ShipRadius = SystemAPI.TryGetSingleton<ShipExtent>(out var extent) && extent.Ship == entity ? extent.Radius : 0;
            UpdatePlanet(entity);
            UpdateReach(entity);
            UpdateFleet(entity);
            Updated?.Invoke();
            ViewReady?.Invoke();
        }

        internal void RequestSpeed(int rate)
        {
            ref var clock = ref SystemAPI.GetSingletonRW<GameDynamics>().ValueRW;
            clock.RequestedSpeed = rate;
            clock.Paused = false;
        }

        internal void SizeRing(float radius)
        {
            RingSized?.Invoke(radius);
        }

        internal void RequestPause(bool paused)
        {
            SystemAPI.GetSingletonRW<GameDynamics>().ValueRW.Paused = paused;
        }

        internal bool RequestCollection()
        {
            return Request(OrderAction.Collect);
        }

        internal bool RequestSale()
        {
            return Request(OrderAction.Sell);
        }

        // The simulation has not looked at this ship's order yet.
        internal bool HasOrder(Entity ship)
        {
            return EntityManager.HasComponent<CollectRequest>(ship) &&
                EntityManager.GetComponentData<CollectRequest>(ship).Pending;
        }

        internal bool OpenYard()
        {
            return TryOrderBlock(OrderAction.Refit, out var block) && block == OrderBlock.None &&
                RefitBay.TryOpen(EntityManager, Selected);
        }

        internal bool TryOrderBlock(OrderAction action, out OrderBlock block)
        {
            block = OrderBlock.None;
            if (!SystemAPI.TryGetSingleton<ShipSelection>(out var selection) ||
                selection.Resolve(EntityManager) != Selected || !SystemAPI.HasComponent<CollectRequest>(Selected))
            {
                return false;
            }
            var ship = SystemAPI.GetComponent<Collector>(Selected);
            var cargo = SystemAPI.GetComponent<ShipCargo>(Selected);
            if (action == OrderAction.Refit && (cargo.Count != 0 || !ship.Berthed || !SystemAPI.HasComponent<ShipDesign>(Selected)))
            {
                return false;
            }
            var battery = SystemAPI.GetComponent<ShipEnergy>(Selected);
            var request = SystemAPI.GetComponent<CollectRequest>(Selected);
            SystemAPI.TryGetComponent<OrbitTransfer>(Selected, out var flight);
            block = CollectRequest.Check(action, ship.Takes(action, Entity.Null), battery.Powered, cargo, SystemAPI.GetComponent<ShipFuel>(Selected),
                request.Pending, FleetShip.Empty(battery.Powered, flight));
            return true;
        }

        private bool Request(OrderAction action)
        {
            if (!TryOrderBlock(action, out var block) || block != OrderBlock.None)
            {
                return false;
            }
            SystemAPI.SetComponent(Selected, new CollectRequest { Pending = true, Action = action });
            return true;
        }

        private (OrderBlock Collect, OrderBlock Sell, OrderBlock Refit) ReadOrders(Entity entity, in Collector ship, ShipCargo cargo,
            bool powered, in OrbitTransfer flight)
        {
            var pending = SystemAPI.TryGetComponent<CollectRequest>(entity, out var request) && request.Pending;
            var empty = FleetShip.Empty(powered, flight);
            var fuel = SystemAPI.GetComponent<ShipFuel>(entity);
            var (more, other) = (ship.Takes(OrderAction.Collect, Entity.Null), ship.Takes(OrderAction.Sell, Entity.Null));
            return (
                CollectRequest.Check(OrderAction.Collect, more, powered, cargo, fuel, pending, empty),
                CollectRequest.Check(OrderAction.Sell, other, powered, cargo, fuel, pending, empty),
                CollectRequest.Check(OrderAction.Refit, other, powered, cargo, fuel, pending, empty));
        }

        private void UpdateGlobals()
        {
            var cash = SystemAPI.GetSingleton<GameResources>().Cash;
            if (Cash != cash)
            {
                Cash = cash;
                CashChanged?.Invoke(cash);
            }
            var clock = SystemAPI.GetSingleton<GameDynamics>();
            if (Speed != clock.Speed || Paused != clock.Paused)
            {
                Speed = clock.Speed;
                Paused = clock.Paused;
                TimeChanged?.Invoke();
            }
            var open = SystemAPI.HasSingleton<RefitBay>();
            if (_yardOpen && !open)
            {
                // A refit may change anything about the ship.
                _short.Remove(Selected);
                YardClosed?.Invoke();
            }
            _yardOpen = open;
        }

        private void UpdateSelection(Entity entity)
        {
            var source = default(Orbitable);
            var available = SystemAPI.TryGetSingletonEntity<Sunlight>(out var sun) &&
                SystemAPI.TryGetComponent(sun, out source) && source.Available;
            var range = available ? SystemAPI.GetComponent<Sunlight>(sun).Range : 0;
            var ship = SystemAPI.GetComponent<Collector>(entity);
            var battery = SystemAPI.GetComponent<ShipEnergy>(entity);
            SystemAPI.TryGetComponent<OrbitTransfer>(entity, out var flight);
            UpdateMeters(entity, range > 0, ship.Phase, battery, flight);
            var cargo = SystemAPI.GetComponent<ShipCargo>(entity);
            var orders = ReadOrders(entity, ship, cargo, battery.Powered, flight);
            SystemAPI.TryGetComponent<ShipName>(entity, out var name);
            if (entity != Selected || ship.Phase != Phase || cargo.Count != Cargo.Count ||
                cargo.Capacity != Cargo.Capacity || _orders != orders || ReadBusiness(entity, ship) || name.Value != _name.Value)
            {
                _name = name;
                SelectedName = name.Value.ToString();
                ReadBusiness(entity, ship);
                Selected = entity;
                Cargo = cargo;
                Phase = ship.Phase;
                _orders = orders;
                SelectionChanged?.Invoke();
            }
            if (OrbitChanged != null)
            {
                var orbit = SystemAPI.GetComponent<Orbiter>(entity);
                var position = SystemAPI.GetComponent<LocalToWorld>(entity).Position;
                var center = position - orbit.CalculateCurrentEllipticalPosition(default);
                ReadTrip(ship, entity, orbit, flight);
                Exposure.Begin(flight.Remaining > 0 ? flight.Shape : new OrbitShape(orbit.Radius),
                    source.Center - center, range);
                UpdateExposure(center);
                OrbitChanged(center, orbit, flight);
            }
        }

        private void UpdatePlanet(Entity entity)
        {
            SystemAPI.TryGetComponent<OrbiterPoint>(entity, out var home);
            PlanetFromShip = -SystemAPI.GetComponent<Orbiter>(entity).CalculateCurrentEllipticalPosition(default);
            PlanetRadius = SystemAPI.TryGetComponent<ShadowCaster>(home.Body, out var body) ? body.Radius : 0;
        }

        private void UpdateReach(Entity entity)
        {
            var orbit = SystemAPI.GetComponent<Orbiter>(entity);
            var flight = SystemAPI.GetComponent<OrbitTransfer>(entity);
            var moving = flight.Remaining > 0;
            SystemAPI.TryGetComponent<OrbiterPoint>(entity, out var home);
            var center = SystemAPI.GetComponent<LocalToWorld>(entity).Position + (float3)PlanetFromShip;
            Stations.Clear();
            var ring = 0.0;
            foreach (var (pocket, source, pocketEntity) in SystemAPI.Query<RefRO<Orbiter>, RefRO<GarbageSpawnControl>>()
                .WithEntityAccess())
            {
                if (!SystemAPI.TryGetComponent<OrbiterPoint>(pocketEntity, out var point) || point.Body == home.Body)
                {
                    ring = System.Math.Max(ring, pocket.ValueRO.Radius);
                    if (Trip.Approaching)
                    {
                        IncludeStation(source.ValueRO.Station, center);
                    }
                }
            }
            Reach = FlightView.Reach(moving ? flight.Shape : new OrbitShape(orbit.Radius),
                moving ? System.Math.Max(flight.Arrival.Radius, Trip.PlannedReach) : 0, ring);
        }

        private void IncludeStation(Entity station, float3 center)
        {
            if (!SystemAPI.HasComponent<Disabled>(station) &&
                SystemAPI.TryGetComponent<RenderBounds>(station, out var bounds) &&
                SystemAPI.TryGetComponent<LocalToWorld>(station, out var world))
            {
                var radius = math.length(bounds.Value.Extents) * math.length(world.Value.c0.xyz);
                Stations.Add(new float4(math.transform(world.Value, bounds.Value.Center) - center, radius));
            }
        }

        private void UpdateBurn(Entity entity)
        {
            SystemAPI.TryGetComponent<EngineExhaust>(entity, out var exhaust);
            var flight = SystemAPI.GetComponent<OrbitTransfer>(entity);
            Running = SystemAPI.GetSingleton<GameDynamics>().DeltaTime > 0;
            Burning = Running && (flight.Burning || exhaust.Remaining > 0);
            Ignition = flight.BurnDeltaV;
        }

        // Sales and refits. Returns true if either is news.
        private bool ReadBusiness(Entity entity, in Collector ship)
        {
            SystemAPI.TryGetComponent<LastRefit>(entity, out var refit);
            var designed = SystemAPI.HasComponent<ShipDesign>(entity);
            var changed = ship.LastSale.Number != Sale.Number || ship.Berthed != Berthed || designed != _designed ||
                refit.Sale != _refit.Sale;
            Sale = ship.LastSale;
            Berthed = ship.Berthed;
            _refit = refit;
            _designed = designed;
            return changed;
        }

        private void UpdateExposure(Unity.Mathematics.float3 center)
        {
            // Even in darkness these bodies can come between the eye and the destination.
            foreach (var (body, shadow) in SystemAPI.Query<RefRO<Orbitable>, RefRO<ShadowCaster>>())
            {
                if (body.ValueRO.Available)
                {
                    Exposure.Include(body.ValueRO.Center - center, shadow.ValueRO.Radius);
                }
            }
            Exposure.Sample(Trip);
        }

        private void UpdateMeters(Entity entity, bool hasSun, CollectionPhase phase, in ShipEnergy battery, in OrbitTransfer flight)
        {
            var percent = Percent(SystemAPI.GetComponent<ShipFuel>(entity));
            if (percent != FuelPercent)
            {
                FuelPercent = percent;
                FuelChanged?.Invoke(percent);
            }
            var charge = Percent(battery);
            // Suspended orbital ancestry freezes the last battery reading.
            var sunlit = hasSun && battery.Sunlit;
            var low = LowFor(phase, battery);
            var wanting = IsShort(entity, phase, battery, flight);
            if (charge != EnergyPercent || sunlit != Sunlit || low != LowBattery || wanting != ShortOfEnergy)
            {
                LowBattery = low;
                ShortOfEnergy = wanting;
                EnergyPercent = charge;
                Sunlit = sunlit;
                EnergyChanged?.Invoke();
            }
        }

        private void ReadTrip(Collector order, Entity entity, Orbiter orbit, OrbitTransfer flight)
        {
            SystemAPI.TryGetComponent<OrbiterPoint>(entity, out var point);
            var home = point.Body;
            SystemAPI.TryGetComponent<Orbitable>(home, out var body);
            var trip = new TripSnapshot
            {
                Ship = entity, Orbit = orbit, Body = home, Mass = body.Mass, Flight = flight,
                Anchor = order.Target, Goal = order.VisitingDepot ? TripGoal.Depot :
                    order.Phase == CollectionPhase.FlyingToBuyer ? TripGoal.Buyer : TripGoal.Pocket
            };
            if (order.Target != Entity.Null && order.Phase != CollectionPhase.Searching && StationBerth.InOrbit(EntityManager, entity) &&
                SystemAPI.TryGetComponent<OrbiterPoint>(order.Target, out var target) &&
                SystemAPI.TryGetComponent<GarbagePatch>(order.Target, out var patch) && patch.Body == target.Body)
            {
                trip.TargetBody = target.Body;
                trip.Destination = ReadDestination(trip.Goal, order.Target, entity);
            }
            Trip.Update(trip, Speed);
        }

        private Orbiter ReadDestination(TripGoal goal, Entity target, Entity entity)
        {
            if (goal == TripGoal.Pocket)
            {
                if (!StationBerth.Online(EntityManager, target, out _) ||
                    !SystemAPI.GetBufferLookup<GarbageInstanceEntry>(true).TryGetBuffer(target, out var cells) || cells.IsEmpty)
                {
                    return default;
                }
                return SystemAPI.GetComponent<GarbagePatch>(target).PocketOrbit(SystemAPI.GetComponent<Orbiter>(target));
            }
            var reach = StationBerth.Reach(EntityManager, entity);
            var open = goal == TripGoal.Depot
                ? StationBerth.TryDepot(EntityManager, target, reach, out var berth, out _)
                : StationBerth.TryBuyer(EntityManager, target, reach, out berth, out _);
            return open ? berth : default;
        }

        // Looks at this ship. The orders of all go on as they are.
        internal void ShowShip(Entity ship)
        {
            if (EntityManager.HasComponent<ShipNumber>(ship))
            {
                SystemAPI.SetSingleton(new ShipSelection { Ship = ship });
            }
        }

        internal string NameOf(Entity ship)
        {
            return EntityManager.HasComponent<ShipName>(ship)
                ? EntityManager.GetComponentData<ShipName>(ship).Value.ToString()
                : "";
        }

        // Without the number the game gave it.
        internal string ModelNameOf(Entity ship)
        {
            return EntityManager.HasComponent<ShipName>(ship) ? ShipLaunch.ModelName(EntityManager, ship) : "";
        }

        // For the price that the player said yes to.
        internal void BuyAgain(int agreed)
        {
            if (!CanBuyAgain || Buying || !ClayShipSystem.TryGetClay(EntityManager, Selected, out _))
            {
                return;
            }
            // The last berth may have been taken since the price was worked out.
            if (!_berths.TryNearest(EntityManager, Selected, out var berth))
            {
                Bought?.Invoke(Refusal.NoYard);
                return;
            }
            _purchase = ClayShipSystem.SendTwin(EntityManager, Selected, berth.Station, agreed);
            FleetChanged?.Invoke();
        }

        private void UpdateFleet(Entity selected)
        {
            FollowPurchase();
            var known = CountFleet(selected);
            var ships = _counted.Count;
            var offer = (Price: AgainPrice, Block: AgainBlock);
            if (!Buying && (_priced != (selected, Cash, ships) || UnityEngine.Time.unscaledTime >= _nextPrice))
            {
                _priced = (selected, Cash, ships);
                _nextPrice = UnityEngine.Time.unscaledTime + PriceSeconds;
                offer = PriceAgain(selected, ships);
            }
            if (known != FleetKnown || selected != _inView || offer != (AgainPrice, AgainBlock) || !SameFleet())
            {
                FleetKnown = known;
                _inView = selected;
                (AgainPrice, AgainBlock) = offer;
                (_fleet, _counted) = (_counted, _fleet);
                FleetChanged?.Invoke();
            }
        }

        // Returns whether the player knows of the fleet.
        private bool CountFleet(Entity selected)
        {
            _clay ??= World.GetExistingSystemManaged<ClayShipSystem>();
            Others.Clear();
            _counted.Clear();
            var sold = false;
            foreach (var (order, energy, number, ship) in
                     SystemAPI.Query<RefRO<Collector>, RefRO<ShipEnergy>, RefRO<ShipNumber>>().WithEntityAccess())
            {
                SystemAPI.TryGetComponent<OrbitTransfer>(ship, out var flight);
                var wanting = IsShort(ship, order.ValueRO.Phase, energy.ValueRO, flight);
                if (ship != selected)
                {
                    Others.Add((ship, Percent(energy.ValueRO), wanting));
                }
                sold |= order.ValueRO.LastSale.Number > 0;
                var thirsty = SystemAPI.TryGetComponent<ShipFuel>(ship, out var fuel) && RunningLow.Fuel(Percent(fuel));
                var picture = SystemAPI.TryGetComponent<ShipDesign>(ship, out var design) ? _clay?.Picture(design.Number) : null;
                var phase = order.ValueRO.Phase;
                var place = _counted.Count;
                while (place > 0 && _counted[place - 1].Number > number.ValueRO.Value)
                {
                    place--;
                }
                _counted.Insert(place, new FleetShip(ship, number.ValueRO.Value, picture,
                    FleetShip.State(phase, wanting, thirsty, flight.Remaining > 0,
                        FleetShip.Empty(energy.ValueRO.Powered, flight))));
            }
            return sold || _counted.Count > 1;
        }

        private bool SameFleet()
        {
            if (_fleet.Count != _counted.Count)
            {
                return false;
            }
            for (var i = 0; i < _fleet.Count; i++)
            {
                if (!_fleet[i].Same(_counted[i]))
                {
                    return false;
                }
            }
            return true;
        }

        private (int Price, Refusal? Block) PriceAgain(Entity selected, int ships)
        {
            if (!SystemAPI.HasComponent<ShipDesign>(selected) || !SystemAPI.TryGetSingleton<ShipSlip>(out var slip) ||
                !ClayShipSystem.TryGetClay(EntityManager, selected, out _))
            {
                return default;
            }
            var price = SystemAPI.GetComponent<ShipDesign>(selected).Price;
            var free = _berths.TryNearest(EntityManager, selected, out var berth);
            price += free ? berth.Fee : 0;
            // No money would help a full fleet.
            return (price, ships >= slip.MostShips ? Refusal.FleetFull : Cash < price ? Refusal.Money : free ? Refusal.None : Refusal.NoYard);
        }

        // The answer may take a while. A ship that arrived has used up its request.
        private void FollowPurchase()
        {
            if (!Buying)
            {
                return;
            }
            var reason = Refusal.None;
            if (EntityManager.Exists(_purchase))
            {
                var launch = EntityManager.GetComponentData<ShipLaunch>(_purchase);
                if (launch.Ship == Entity.Null && !launch.Deal.Refused)
                {
                    return;
                }
                reason = launch.Deal.Reason;
            }
            if (reason != Refusal.None)
            {
                ClayShipSystem.Drop(EntityManager, _purchase);
            }
            _purchase = Entity.Null;
            _nextPrice = 0;
            Bought?.Invoke(reason);
        }

        // It has an order, but not the energy for the burns.
        private static bool LowFor(CollectionPhase phase, in ShipEnergy battery)
        {
            return !battery.CanDepart && phase == CollectionPhase.Searching;
        }

        // Remembers the answer, as a battery has to recover a little before it is no longer short.
        private bool IsShort(Entity ship, CollectionPhase phase, in ShipEnergy battery, in OrbitTransfer flight)
        {
            var wanting = RunningLow.Energy(phase, flight.Remaining > 0, Percent(battery), LowFor(phase, battery), _short.Contains(ship));
            if (wanting)
            {
                _short.Add(ship);
            }
            else
            {
                _short.Remove(ship);
            }
            return wanting;
        }

        private static int Percent(in ShipFuel fuel)
        {
            return fuel.Capacity > 0 ? (int)(100 * fuel.Remaining / fuel.Capacity + 1e-8) : 0;
        }

        // Reserve 0% for the exact point where the command receiver shuts down.
        private static int Percent(in ShipEnergy battery)
        {
            return battery.Powered ? Math.Max(1, (int)(100 * battery.Remaining / battery.Capacity)) : 0;
        }
    }
}
