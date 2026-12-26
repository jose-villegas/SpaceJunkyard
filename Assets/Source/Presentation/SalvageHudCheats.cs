#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using Shared.Cheats;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;
#endif

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class SalvageHud
    {
        partial void EnterCheats();
        partial void LeaveCheats();

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
        private CheatScreen _cheats;

        private static EntityManager Manager => Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;

        partial void EnterCheats()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            _cheats = new CheatScreen(root, _resources.rootVisualElement)
            {
                LetGo = _flight.LetGo, Remember = _flight.Look.Remember, ChipArea = () => ChipArea(root)
            };
            GameCheats.Enter("Flight", _cheats,
                new CheatRow("flight.fuel", "Ship", "Fuel", "ship")
                    .Slider("Fuel", 0, 100, () => _bridge.FuelPercent, n => FlightCheats.SetFuel(Manager, _bridge.Selected, n / 100)),
                new CheatRow("flight.energy", "Ship", "Energy", "ship")
                    .Slider("Energy", 0, 100, () => _bridge.EnergyPercent, n => FlightCheats.SetEnergy(Manager, _bridge.Selected, n / 100)),
                new CheatRow("flight.cargo", "Ship", "Cargo", "ship", "cargo")
                    .Buttons(new[] { "Empty", "Full" }, n => FlightCheats.SetCargo(Manager, _bridge.Selected, n == 1)),
                new CheatRow("flight.pocket", "World", "Fill pockets", "cargo")
                    .Buttons(new[] { "Nearest", "All" }, n => FlightCheats.FillPockets(Manager, _bridge.Selected, n == 1)),
                new CheatRow("flight.buyer", "World", "Go to the buyer's berth", "ship")
                    .Button(() => FlightCheats.GoToBuyer(Manager, _bridge.Selected)),
                Effect("map", "Sharp coasts", effects => effects.Map, (ref PlanetEffects effects, bool on) => effects.Map = on),
                Effect("water", "Water", effects => effects.Water, (ref PlanetEffects effects, bool on) => effects.Water = on),
                Effect("air", "Air", effects => effects.Air, (ref PlanetEffects effects, bool on) => effects.Air = on),
                Effect("clouds", "Clouds", effects => effects.Clouds, (ref PlanetEffects effects, bool on) => effects.Clouds = on),
                Diagnostic.Reading("flight.phase", "Ship", "Doing", () => _bridge.Phase.ToString()),
                Diagnostic.Reading("flight.held", "Ship", "Cargo",
                    text => text.Append(_bridge.Cargo.Count).Append('/').Append(_bridge.Cargo.Capacity)));
        }

        private delegate void Change(ref PlanetEffects effects, bool on);

        // To measure what each one costs.
        private static CheatRow Effect(string id, string name, System.Func<PlanetEffects, bool> get, Change change)
        {
            return new CheatRow($"flight.planet.{id}", "Planet", name, "speed").Switch(() => get(PlanetEffects.Current), on =>
            {
                var effects = PlanetEffects.Current;
                change(ref effects, on);
                PlanetEffects.Current = effects;
            });
        }

        partial void LeaveCheats()
        {
            PlanetEffects.Current = PlanetEffects.All;
            _cheats?.Dispose();
        }

        // Right of the money and the ship, clear of the orbit map, below the time controls and above the fleet.
        private Rect ChipArea(VisualElement root)
        {
            var size = root.worldBound.size;
            var map = _shownShip == Entity.Null ? size.x : _orbitPanel.worldBound.xMin;
            var left = Mathf.Max(_resources.rootVisualElement.Q("resources-panel").worldBound.xMax,
                _shownShip == Entity.Null ? 0 : _selection.worldBound.xMax);
            var top = root.Q("simulation-panel").worldBound.yMax;
            var fleet = root.Q("fleet-panel");
            var bottom = fleet.resolvedStyle.display == DisplayStyle.None ? size.y : fleet.worldBound.yMin;
            return Rect.MinMaxRect(left / size.x, top / size.y, map / size.x, bottom / size.y);
        }
#endif
    }
}
